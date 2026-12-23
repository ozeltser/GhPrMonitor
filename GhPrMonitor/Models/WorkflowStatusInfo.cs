using System;

namespace GhPrMonitor.Models;

public sealed class WorkflowStatusInfo
{
    public long WorkflowId { get; init; }
    public string WorkflowName { get; init; } = "";
    public CiState Status { get; init; } = CiState.NoChecks;
    public string CommitShortSha { get; init; } = "";
    public DateTimeOffset? RunAt { get; init; }
    public string HtmlUrl { get; init; } = "";

    public string Headline => WorkflowName;

    public string SubLine
    {
        get
        {
            if (string.IsNullOrEmpty(CommitShortSha) && !RunAt.HasValue)
                return Status == CiState.Unknown ? "status unavailable" : "no runs";
            var when = RunAt.HasValue ? FormatRelative(RunAt.Value) : "";
            if (string.IsNullOrEmpty(CommitShortSha)) return when;
            if (string.IsNullOrEmpty(when)) return CommitShortSha;
            return $"{CommitShortSha}  ·  {when}";
        }
    }

    private static string FormatRelative(DateTimeOffset t)
    {
        var span = DateTimeOffset.UtcNow - t;
        if (span.TotalSeconds < 60) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
        return $"{(int)span.TotalDays}d ago";
    }
}
