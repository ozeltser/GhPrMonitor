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

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Owner)
        && !string.IsNullOrWhiteSpace(Repo)
        && !string.IsNullOrWhiteSpace(EncryptedTokenBase64);
}
