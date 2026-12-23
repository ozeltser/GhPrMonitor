using System.Windows;
using GhPrMonitor.Models;
using GhPrMonitor.Services;

namespace GhPrMonitor;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly SettingsService _service;

    public SettingsWindow(AppSettings settings, SettingsService service)
    {
        InitializeComponent();
        _settings = settings;
        _service = service;

        OwnerBox.Text = settings.Owner;
        OwnerIsOrgBox.IsChecked = settings.OwnerIsOrg;
        RepoBox.Text = settings.Repo;
        MainBranchBox.Text = string.IsNullOrEmpty(settings.MainBranch) ? "main" : settings.MainBranch;
        ShowBillingBox.IsChecked = settings.ShowBilling;
        PollingBox.Text = settings.PollingSeconds.ToString();
        TokenHint.Text = string.IsNullOrEmpty(settings.EncryptedTokenBase64)
            ? "Required for first setup."
            : "Leave blank to keep existing token.";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var owner = OwnerBox.Text.Trim();
        var repo = RepoBox.Text.Trim();
        var main = string.IsNullOrWhiteSpace(MainBranchBox.Text) ? "main" : MainBranchBox.Text.Trim();
        var newToken = TokenBox.Password;

        if (string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(repo))
        {
            MessageBox.Show(this, "Owner and repository are required.", "Settings",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!AppSettings.IsValidOwner(owner) || !AppSettings.IsValidRepo(repo))
        {
            MessageBox.Show(this, "Enter the owner and repository names only, not a URL or owner/repo.", "Settings",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(PollingBox.Text, out var poll) || poll < 15) poll = 60;

        _settings.Owner = owner;
        _settings.OwnerIsOrg = OwnerIsOrgBox.IsChecked == true;
        _settings.Repo = repo;
        _settings.MainBranch = main;
        _settings.ShowBilling = ShowBillingBox.IsChecked == true;
        _settings.PollingSeconds = poll;
        if (!string.IsNullOrEmpty(newToken))
            _settings.EncryptedTokenBase64 = _service.EncryptToken(newToken);

        if (string.IsNullOrEmpty(_settings.EncryptedTokenBase64))
        {
            MessageBox.Show(this, "A Personal Access Token is required.", "Settings",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _service.Save(_settings);
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
