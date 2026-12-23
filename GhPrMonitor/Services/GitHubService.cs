using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using GhPrMonitor.Models;
using Octokit;

namespace GhPrMonitor.Services;

public sealed class GitHubService : IDisposable
{
    private readonly GitHubClient _client;
    private readonly HttpClient _http;
    private readonly string _owner;
    private readonly string _repo;
    private readonly string _mainBranch;
    private readonly SemaphoreSlim _gate = new(MaxConcurrentCalls);

    private const int MaxConcurrentCalls = 8;

    /// <summary>
    /// Set once less than 10% of the hourly API quota is left. Remaining lookups are then
    /// skipped, and the caller should not refresh again until this time.
    /// </summary>
    public DateTimeOffset? QuotaResetAt { get; private set; }

    public GitHubService(string token, string owner, string repo, string mainBranch)
    {
        _client = new GitHubClient(new Octokit.ProductHeaderValue("GhPrMonitor"))
        {
            Credentials = new Credentials(token)
        };
        _http = new HttpClient
        {
            BaseAddress = new Uri("https://api.github.com/")
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GhPrMonitor");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        _owner = owner;
        _repo = repo;
        _mainBranch = mainBranch;
    }

    public void Dispose() => _http.Dispose();

    private async Task<T> CallAsync<T>(Func<Task<T>> call)
    {
        await _gate.WaitAsync();
        try
        {
            if (QuotaResetAt is not null)
                throw new InvalidOperationException("GitHub API quota is nearly used up.");
            return await call();
        }
        finally
        {
            var limit = _client.GetLastApiInfo()?.RateLimit;
            if (limit is { Limit: > 0 } && limit.Remaining < limit.Limit / 10 && limit.Reset > DateTimeOffset.UtcNow)
                QuotaResetAt = limit.Reset;
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<PullRequestInfo>> GetOpenPullRequestsAsync()
    {
        var prs = await _client.PullRequest.GetAllForRepository(_owner, _repo,
            new PullRequestRequest { State = ItemStateFilter.Open });

        var infos = await Task.WhenAll(prs.Select(async pr =>
        {
            var sha = pr.Head?.Sha ?? "";
            var statusTask = GetStateForShaAsync(sha);
            var detailTask = TryGetPullRequestAsync(pr.Number);
            await Task.WhenAll(statusTask, detailTask);
            var status = await statusTask;
            var detail = await detailTask;

            var hasConflict = detail?.MergeableState?.Value == MergeableState.Dirty;

            return new PullRequestInfo
            {
                Number = pr.Number,
                Title = pr.Title ?? "",
                Author = pr.User?.Login ?? "",
                Branch = pr.Head?.Ref ?? "",
                HtmlUrl = pr.HtmlUrl ?? "",
                UpdatedAt = pr.UpdatedAt,
                IsDraft = pr.Draft,
                Status = status,
                HasMergeConflict = hasConflict
            };
        }));

        return infos
            .OrderByDescending(p => p.UpdatedAt)
            .ToList();
    }

    public async Task<IReadOnlyList<WorkflowStatusInfo>> GetMainBranchWorkflowStatusesAsync()
    {
        var workflows = await _client.Actions.Workflows.List(_owner, _repo);
        var defs = workflows.Workflows ?? Array.Empty<Workflow>();

        var statuses = await Task.WhenAll(defs.Select(async wf =>
        {
            try
            {
                var runs = await CallAsync(() => _client.Actions.Workflows.Runs.ListByWorkflow(
                    _owner, _repo, wf.Id,
                    new WorkflowRunsRequest { Branch = _mainBranch },
                    new ApiOptions { PageSize = 1, PageCount = 1 }));

                var latest = runs.WorkflowRuns?.OrderByDescending(r => r.CreatedAt).FirstOrDefault();
                if (latest == null)
                {
                    return new WorkflowStatusInfo
                    {
                        WorkflowId = wf.Id,
                        WorkflowName = wf.Name ?? "",
                        Status = CiState.NoChecks
                    };
                }

                var sha = latest.HeadSha ?? "";
                var shortSha = sha.Length >= 7 ? sha[..7] : sha;

                return new WorkflowStatusInfo
                {
                    WorkflowId = wf.Id,
                    WorkflowName = wf.Name ?? "",
                    Status = MapWorkflowRun(latest),
                    CommitShortSha = shortSha,
                    RunAt = latest.UpdatedAt != default ? latest.UpdatedAt : latest.CreatedAt,
                    HtmlUrl = latest.HtmlUrl ?? ""
                };
            }
            catch
            {
                return new WorkflowStatusInfo
                {
                    WorkflowId = wf.Id,
                    WorkflowName = wf.Name ?? "",
                    Status = CiState.Unknown
                };
            }
        }));

        return statuses
            .OrderBy(s => s.WorkflowName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<(BillingInfo? Data, string? Diagnostic)> GetBillingAsync(bool isOrg)
    {
        var actionsPath = isOrg
            ? $"orgs/{_owner}/settings/billing/actions"
            : $"users/{_owner}/settings/billing/actions";
        var usagePath = isOrg
            ? $"organizations/{_owner}/settings/billing/usage"
            : $"users/{_owner}/settings/billing/usage";
        // Without a month the API returns the whole year; budgets and invoices are monthly.
        var now = DateTime.UtcNow;
        usagePath += $"?year={now.Year}&month={now.Month}";

        var actionsTask = TryGetJsonAsync<ActionsBillingDto>(actionsPath);
        var usageTask = TryGetJsonAsync<EnhancedUsageDto>(usagePath);
        await Task.WhenAll(actionsTask, usageTask);
        var (actions, actionsStatus) = await actionsTask;
        var (usage, usageStatus) = await usageTask;

        if (actions is null && usage is null)
            return (null, $"actions={FormatStatus(actionsStatus)}, usage={FormatStatus(usageStatus)}");

        int? included = actions?.IncludedMinutes;
        int? used = actions?.TotalMinutesUsed;

        decimal? gross = null, discount = null, net = null;
        IReadOnlyList<RepoSpend> repos = Array.Empty<RepoSpend>();

        if (usage?.UsageItems is { Count: > 0 } items)
        {
            var actionsItems = items
                .Where(i => string.Equals(i.Product, "Actions", StringComparison.OrdinalIgnoreCase))
                .ToList();

            gross = actionsItems.Sum(i => i.GrossAmount);
            discount = actionsItems.Sum(i => i.DiscountAmount);
            net = actionsItems.Sum(i => i.NetAmount);

            repos = actionsItems
                .Where(i => !string.IsNullOrEmpty(i.RepositoryName))
                .GroupBy(i => i.RepositoryName!)
                .Select(g => new RepoSpend(ShortRepoName(g.Key), g.Sum(i => i.GrossAmount)))
                .OrderByDescending(r => r.GrossUsd)
                .Take(5)
                .ToList();
        }

        var data = new BillingInfo
        {
            IncludedMinutes = included,
            UsedMinutes = used,
            GrossUsd = gross,
            DiscountsUsd = discount,
            NetUsd = net,
            TopRepos = repos,
            FetchedAt = DateTimeOffset.Now
        };
        return (data, null);
    }

    private static string FormatStatus(HttpStatusCode? code) =>
        code is null ? "error" : ((int)code).ToString();

    private async Task<(T? Body, HttpStatusCode? Status)> TryGetJsonAsync<T>(string relativePath) where T : class
    {
        try
        {
            using var resp = await _http.GetAsync(relativePath);
            if (resp.StatusCode is HttpStatusCode.Forbidden
                or HttpStatusCode.NotFound
                or HttpStatusCode.Unauthorized)
                return (null, resp.StatusCode);
            resp.EnsureSuccessStatusCode();
            return (await resp.Content.ReadFromJsonAsync<T>(), resp.StatusCode);
        }
        catch
        {
            return (null, null);
        }
    }

    private static string ShortRepoName(string full)
    {
        var slash = full.IndexOf('/');
        return slash >= 0 && slash < full.Length - 1 ? full[(slash + 1)..] : full;
    }

    private async Task<PullRequest?> TryGetPullRequestAsync(int number)
    {
        try { return await CallAsync(() => _client.PullRequest.Get(_owner, _repo, number)); }
        catch { return null; }
    }

    private async Task<CiState> GetStateForShaAsync(string sha)
    {
        if (string.IsNullOrEmpty(sha)) return CiState.Unknown;

        var checksTask = TryGetCheckRunsAsync(sha);
        var combinedTask = TryGetCombinedStatusAsync(sha);
        await Task.WhenAll(checksTask, combinedTask);
        var (checkPending, checkFailure, checkCancelled, checkCount, checksLoaded) = await checksTask;
        var (statusPending, statusFailure, statusCount, statusesLoaded) = await combinedTask;

        var hasFailure = checkFailure || statusFailure;
        var hasPending = checkPending || statusPending;
        var hasCancelled = checkCancelled;
        var total = checkCount + statusCount;

        if (hasFailure) return CiState.Failure;
        // A lookup that failed may be hiding a failing check, so never report green from partial data.
        if (!checksLoaded || !statusesLoaded) return CiState.Unknown;
        if (hasPending) return CiState.Pending;
        if (hasCancelled) return CiState.Cancelled;
        if (total == 0) return CiState.NoChecks;
        return CiState.Success;
    }

    private async Task<(bool pending, bool failure, bool cancelled, int count, bool loaded)> TryGetCheckRunsAsync(string sha)
    {
        bool pending = false, failure = false, cancelled = false, loaded = false;
        int count = 0;
        try
        {
            var checks = await CallAsync(() => _client.Check.Run.GetAllForReference(_owner, _repo, sha));
            foreach (var c in checks.CheckRuns)
            {
                count++;
                if (c.Status.Value != CheckStatus.Completed) { pending = true; continue; }
                if (c.Conclusion?.Value == CheckConclusion.Failure
                    || c.Conclusion?.Value == CheckConclusion.TimedOut
                    || c.Conclusion?.Value == CheckConclusion.ActionRequired)
                    failure = true;
                else if (c.Conclusion?.Value == CheckConclusion.Cancelled)
                    cancelled = true;
            }
            loaded = true;
        }
        catch { /* reported as not loaded */ }
        return (pending, failure, cancelled, count, loaded);
    }

    private async Task<(bool pending, bool failure, int count, bool loaded)> TryGetCombinedStatusAsync(string sha)
    {
        bool pending = false, failure = false, loaded = false;
        int count = 0;
        try
        {
            var combined = await CallAsync(() => _client.Repository.Status.GetCombined(_owner, _repo, sha));
            foreach (var s in combined.Statuses)
            {
                count++;
                var state = s.State.Value;
                if (state == CommitState.Pending) pending = true;
                else if (state == CommitState.Failure || state == CommitState.Error) failure = true;
            }
            loaded = true;
        }
        catch { /* reported as not loaded */ }
        return (pending, failure, count, loaded);
    }

    private static CiState MapWorkflowRun(WorkflowRun run)
    {
        if (run.Status.Value != WorkflowRunStatus.Completed) return CiState.Pending;
        return run.Conclusion?.Value switch
        {
            WorkflowRunConclusion.Success => CiState.Success,
            WorkflowRunConclusion.Failure => CiState.Failure,
            WorkflowRunConclusion.TimedOut => CiState.Failure,
            WorkflowRunConclusion.ActionRequired => CiState.Failure,
            WorkflowRunConclusion.Cancelled => CiState.Cancelled,
            WorkflowRunConclusion.Neutral => CiState.Success,
            WorkflowRunConclusion.Skipped => CiState.Success,
            _ => CiState.Unknown
        };
    }

    private sealed class ActionsBillingDto
    {
        [JsonPropertyName("total_minutes_used")] public int TotalMinutesUsed { get; set; }
        [JsonPropertyName("total_paid_minutes_used")] public int TotalPaidMinutesUsed { get; set; }
        [JsonPropertyName("included_minutes")] public int IncludedMinutes { get; set; }
    }

    private sealed class EnhancedUsageDto
    {
        [JsonPropertyName("usageItems")] public List<UsageItemDto>? UsageItems { get; set; }
    }

    private sealed class UsageItemDto
    {
        [JsonPropertyName("product")] public string? Product { get; set; }
        [JsonPropertyName("sku")] public string? Sku { get; set; }
        [JsonPropertyName("quantity")] public decimal Quantity { get; set; }
        [JsonPropertyName("unitType")] public string? UnitType { get; set; }
        [JsonPropertyName("grossAmount")] public decimal GrossAmount { get; set; }
        [JsonPropertyName("discountAmount")] public decimal DiscountAmount { get; set; }
        [JsonPropertyName("netAmount")] public decimal NetAmount { get; set; }
        [JsonPropertyName("repositoryName")] public string? RepositoryName { get; set; }
    }
}
