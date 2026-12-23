using System.Text.RegularExpressions;

namespace GhPrMonitor.Models;

public sealed class AppSettings
{
    public string Owner { get; set; } = "";
    public string Repo { get; set; } = "";
    public string EncryptedTokenBase64 { get; set; } = "";
    public int PollingSeconds { get; set; } = 60;
    public bool AlwaysOnTop { get; set; } = true;
    public string MainBranch { get; set; } = "main";
    public bool OwnerIsOrg { get; set; }
    public bool ShowBilling { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    /// <summary>Null until the user picks a height; the window then sizes itself to its content.</summary>
    public double? WindowHeight { get; set; }
    public bool BillingCollapsed { get; set; }

    public bool IsConfigured =>
        IsValidOwner(Owner)
        && IsValidRepo(Repo)
        && !string.IsNullOrWhiteSpace(EncryptedTokenBase64);

    // Both names go into API paths. Underscore occurs in enterprise-managed user names.
    public static bool IsValidOwner(string? owner) =>
        owner is not null && Regex.IsMatch(owner, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,38}\z");

    public static bool IsValidRepo(string? repo) =>
        repo is not null and not "." and not ".." && Regex.IsMatch(repo, @"\A[A-Za-z0-9._-]{1,100}\z");
}
