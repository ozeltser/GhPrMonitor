using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using GhPrMonitor.Models;
using GhPrMonitor.Services;

namespace GhPrMonitor;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private AppSettings _settings;
    private DispatcherTimer? _timer;
    private DispatcherTimer? _countdownTimer;
    private DateTimeOffset _nextRefreshAt;
    private CancellationTokenSource? _refreshCts;

    // Until the user drags the top or bottom edge, the window fits its content up to this share of the screen.
    private const double AutoHeightShare = 0.75;
    private bool _userHeight;
    private bool _draggingHeight;

    private DateTimeOffset _quotaPausedUntil = DateTimeOffset.MinValue;
    private DateTimeOffset _billingFetchedAt = DateTimeOffset.MinValue;
    private static readonly TimeSpan BillingMinInterval = TimeSpan.FromMinutes(15);

    public MainWindow()
    {
        InitializeComponent();
        _settings = _settingsService.Load();
        Topmost = _settings.AlwaysOnTop;
        PinToggle.IsChecked = _settings.AlwaysOnTop;

        MaxHeight = SystemParameters.VirtualScreenHeight;
        PrScroller.MaxHeight = Math.Max(150, AutoMaxHeight - 320);
        ApplyBillingCollapsed();

        HeaderBorder.SizeChanged += OnChromeChanged;
        WorkflowsBorder.SizeChanged += OnChromeChanged;
        BillingCard.SizeChanged += OnChromeChanged;
        BillingCard.IsVisibleChanged += (_, _) => UpdatePrScrollerMaxHeight();
        StatusBorder.SizeChanged += OnChromeChanged;

        RestoreWindowPlacement();
        SyncIntervalSelection();
        StateChanged += OnStateChanged;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private static double AutoMaxHeight => SystemParameters.WorkArea.Height * AutoHeightShare;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCLBUTTONDBLCLK = 0x00A3, WM_SIZING = 0x0214, WM_EXITSIZEMOVE = 0x0232;
        const int WMSZ_LEFT = 1, WMSZ_RIGHT = 2, HTTOP = 12, HTBOTTOM = 15;

        switch (msg)
        {
            case WM_SIZING when (int)wParam is not (WMSZ_LEFT or WMSZ_RIGHT):
                if (!_draggingHeight)
                {
                    _draggingHeight = true;
                    UpdatePrScrollerMaxHeight();
                }
                break;
            // Double-clicking the top or bottom edge makes Windows stretch the window to full height.
            case WM_NCLBUTTONDBLCLK when (int)wParam is HTTOP or HTBOTTOM:
                UseUserHeight();
                break;
            case WM_EXITSIZEMOVE:
                if (_draggingHeight)
                {
                    _draggingHeight = false;
                    UseUserHeight();
                }
                else if (!_userHeight && WindowState == WindowState.Normal)
                {
                    // WPF stops fitting the content after any resize, including a width-only one.
                    SizeToContent = SizeToContent.Height;
                }
                break;
        }
        return IntPtr.Zero;
    }

    private void UseUserHeight()
    {
        _userHeight = true;
        SizeToContent = SizeToContent.Manual;
        UpdatePrScrollerMaxHeight();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        UpdatePrScrollerMaxHeight();
        if (WindowState == WindowState.Maximized)
            SizeToContent = SizeToContent.Manual;
        else if (WindowState == WindowState.Normal && !_userHeight)
            SizeToContent = SizeToContent.Height;
    }

    private void OnChromeChanged(object? sender, EventArgs e) => UpdatePrScrollerMaxHeight();

    private void UpdatePrScrollerMaxHeight()
    {
        if (_userHeight || _draggingHeight || WindowState == WindowState.Maximized)
        {
            PrScroller.MaxHeight = double.PositiveInfinity;
            return;
        }
        if (!IsLoaded) return;

        var billingVisible = BillingCard.Visibility == Visibility.Visible;
        var chrome = HeaderBorder.ActualHeight
                     + WorkflowsBorder.ActualHeight
                     + (billingVisible ? BillingCard.ActualHeight : 0)
                     + StatusBorder.ActualHeight;

        // Margins between rows: workflows has Margin="10,10,10,4", billing has Margin="10,0,10,4".
        var margins = 14 + (billingVisible ? 4 : 0);

        // Window non-client area (title bar + borders).
        var content = (FrameworkElement)Content;
        var frame = ActualHeight - content.ActualHeight;
        if (frame <= 0 || frame > 80 || double.IsNaN(frame)) frame = 32;

        var newMax = Math.Max(150, AutoMaxHeight - chrome - margins - frame - 4);
        if (Math.Abs(PrScroller.MaxHeight - newMax) > 1)
            PrScroller.MaxHeight = newMax;
    }

    private void RestoreWindowPlacement()
    {
        if (_settings.WindowWidth is double w && w >= MinWidth) Width = w;
        if (_settings.WindowHeight is double h && h >= 150)
        {
            Height = Math.Min(h, SystemParameters.VirtualScreenHeight);
            UseUserHeight();
        }

        if (_settings.WindowLeft is double left && _settings.WindowTop is double top)
        {
            var virt = new System.Windows.Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
            // Require at least 80px of the title bar to be visible on some monitor.
            var visiblePortion = new System.Windows.Rect(left, top, Math.Max(80, Width), 32);
            if (virt.IntersectsWith(visiblePortion))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = left;
                Top = top;
            }
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        var bounds = WindowState == WindowState.Normal
            ? new System.Windows.Rect(Left, Top, ActualWidth, ActualHeight)
            : RestoreBounds;
        if (!double.IsNaN(bounds.Left) && !double.IsInfinity(bounds.Left))
        {
            _settings.WindowLeft = bounds.Left;
            _settings.WindowTop = bounds.Top;
            _settings.WindowWidth = bounds.Width;
            _settings.WindowHeight = _userHeight ? bounds.Height : null;
            try { _settingsService.Save(_settings); } catch { /* ignore */ }
        }
    }

    private void SyncIntervalSelection()
    {
        IntervalBox.SelectionChanged -= IntervalBox_SelectionChanged;
        ComboBoxItem? match = null;
        foreach (var obj in IntervalBox.Items)
        {
            if (obj is ComboBoxItem item
                && int.TryParse(item.Tag?.ToString(), out var sec)
                && sec == _settings.PollingSeconds)
            {
                match = item;
                break;
            }
        }
        IntervalBox.SelectedItem = match ?? IntervalBox.Items
            .OfType<ComboBoxItem>()
            .OrderBy(i => Math.Abs(int.Parse(i.Tag!.ToString()!) - _settings.PollingSeconds))
            .First();
        IntervalBox.SelectionChanged += IntervalBox_SelectionChanged;
    }

    private void IntervalBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IntervalBox.SelectedItem is not ComboBoxItem item) return;
        if (!int.TryParse(item.Tag?.ToString(), out var sec)) return;
        _settings.PollingSeconds = sec;
        _settingsService.Save(_settings);
        StartTimer();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_settings.IsConfigured)
        {
            ShowEmpty("Configure repo and token in Settings to begin.");
            return;
        }
        await RefreshAsync();
        StartTimer();
    }

    private void StartTimer()
    {
        _timer?.Stop();
        var interval = TimeSpan.FromSeconds(Math.Max(15, _settings.PollingSeconds));
        _timer = new DispatcherTimer { Interval = interval };
        _timer.Tick += async (_, _) =>
        {
            _nextRefreshAt = DateTimeOffset.Now + interval;
            await RefreshAsync();
        };
        _timer.Start();
        _nextRefreshAt = DateTimeOffset.Now + interval;
        StartCountdown();
    }

    private void StartCountdown()
    {
        if (_countdownTimer is null)
        {
            _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _countdownTimer.Tick += (_, _) => UpdateCountdown();
        }
        _countdownTimer.Start();
        UpdateCountdown();
    }

    private void UpdateCountdown()
    {
        var remaining = _nextRefreshAt - DateTimeOffset.Now;
        var secs = (int)Math.Ceiling(remaining.TotalSeconds);
        if (secs < 0) secs = 0;
        CountdownText.Text = $"{secs}s";
    }

    private async Task RefreshAsync()
    {
        if (!_settings.IsConfigured) return;
        if (_quotaPausedUntil > DateTimeOffset.Now)
        {
            SetStatus(QuotaPausedText());
            return;
        }

        _refreshCts?.Cancel();
        _refreshCts = new CancellationTokenSource();
        var ct = _refreshCts.Token;

        SetStatus("refreshing…");
        RefreshButton.IsEnabled = false;

        try
        {
            var token = _settingsService.DecryptToken(_settings.EncryptedTokenBase64);
            if (string.IsNullOrEmpty(token))
            {
                ShowEmpty("Token could not be decrypted. Re-enter it in Settings.");
                SetStatus("auth error");
                return;
            }

            using var gh = new GitHubService(token, _settings.Owner, _settings.Repo, _settings.MainBranch);

            var prsTask = gh.GetOpenPullRequestsAsync();
            var workflowsTask = gh.GetMainBranchWorkflowStatusesAsync();
            var attemptedBilling = ShouldFetchBilling();
            var billingTask = attemptedBilling
                ? gh.GetBillingAsync(_settings.OwnerIsOrg)
                : Task.FromResult<(BillingInfo? Data, string? Diagnostic)>((null, null));
            await Task.WhenAll(prsTask, workflowsTask, billingTask);
            if (ct.IsCancellationRequested) return;

            var prs = await prsTask;
            var workflows = await workflowsTask;
            var (billing, billingDiag) = await billingTask;

            ApplyPrs(prs);
            ApplyWorkflows(workflows);
            if (billing is not null)
            {
                _billingFetchedAt = billing.FetchedAt;
                ApplyBilling(billing);
            }
            else if (!_settings.ShowBilling)
            {
                BillingCard.Visibility = Visibility.Collapsed;
            }

            var status = $"updated {DateTime.Now:HH:mm:ss}  ·  {_settings.Owner}/{_settings.Repo}";
            if (attemptedBilling && billing is null)
            {
                var detail = billingDiag is null ? "" : $" — {billingDiag}";
                status += $"  ·  billing unavailable{detail} (OwnerIsOrg={_settings.OwnerIsOrg})";
            }
            if (gh.QuotaResetAt is DateTimeOffset resetAt)
            {
                _quotaPausedUntil = resetAt;
                status = QuotaPausedText();
            }
            SetStatus(status);
        }
        catch (Octokit.RateLimitExceededException ex)
        {
            _quotaPausedUntil = ex.Reset;
            SetStatus(QuotaPausedText());
        }
        catch (Exception ex)
        {
            SetStatus($"error: {ex.Message}");
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private string QuotaPausedText() =>
        $"API quota low — paused until {_quotaPausedUntil.ToLocalTime():HH:mm}";

    private void ApplyPrs(IReadOnlyList<PullRequestInfo> prs)
    {
        if (prs.Count == 0)
        {
            ShowEmpty("No open pull requests.");
        }
        else
        {
            EmptyMessage.Visibility = Visibility.Collapsed;
            PrList.ItemsSource = prs;
        }
    }

    private bool ShouldFetchBilling()
    {
        if (!_settings.ShowBilling) return false;
        return DateTimeOffset.Now - _billingFetchedAt >= BillingMinInterval;
    }

    private void ApplyBilling(BillingInfo billing)
    {
        if (!_settings.ShowBilling)
        {
            BillingCard.Visibility = Visibility.Collapsed;
            return;
        }
        BillingCard.Visibility = Visibility.Visible;
        BillingDollars.Text = billing.DollarsHeadline;
        BillingFetchedAt.Text = billing.FetchedAt.ToLocalTime().ToString("HH:mm");

        if (billing.HasMinutes)
        {
            BillingMinutesRow.Visibility = Visibility.Visible;
            var frac = billing.UsedFraction;
            BillingMinutesUsedCol.Width = new GridLength(frac, GridUnitType.Star);
            BillingMinutesFreeCol.Width = new GridLength(Math.Max(0.0001, 1 - frac), GridUnitType.Star);
            BillingMinutesBar.Background = frac >= 1.0
                ? CiState.Failure.Brush()
                : frac >= 0.8 ? CiState.Pending.Brush() : CiState.Success.Brush();
            BillingMinutesText.Text = billing.MinutesHeadline;
        }
        else
        {
            BillingMinutesRow.Visibility = Visibility.Collapsed;
        }

        BillingRepos.ItemsSource = billing.TopRepos;
    }

    private void ApplyWorkflows(IReadOnlyList<WorkflowStatusInfo> workflows)
    {
        if (workflows.Count == 0)
        {
            WorkflowsList.ItemsSource = null;
            WorkflowsEmpty.Visibility = Visibility.Visible;
        }
        else
        {
            WorkflowsEmpty.Visibility = Visibility.Collapsed;
            WorkflowsList.ItemsSource = workflows;
        }
    }

    private void ShowEmpty(string msg)
    {
        PrList.ItemsSource = null;
        EmptyMessage.Text = msg;
        EmptyMessage.Visibility = Visibility.Visible;
    }

    private void SetStatus(string text) => StatusBar.Text = text;

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        => await RefreshAsync();

    private void PinToggle_Changed(object sender, RoutedEventArgs e)
    {
        var on = PinToggle.IsChecked == true;
        Topmost = on;
        _settings.AlwaysOnTop = on;
        _settingsService.Save(_settings);
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow(_settings, _settingsService) { Owner = this };
        if (win.ShowDialog() == true)
        {
            _settings = _settingsService.Load();
            _billingFetchedAt = DateTimeOffset.MinValue;
            _quotaPausedUntil = DateTimeOffset.MinValue;
            if (!_settings.ShowBilling) BillingCard.Visibility = Visibility.Collapsed;
            SyncIntervalSelection();
            _ = RefreshAsync();
            StartTimer();
        }
    }

    private void PrCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string url && !string.IsNullOrEmpty(url))
            OpenUrl(url);
    }

    private void WorkflowCell_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string url && !string.IsNullOrEmpty(url))
            OpenUrl(url);
    }

    private void BillingCard_Click(object sender, MouseButtonEventArgs e)
    {
        var url = _settings.OwnerIsOrg
            ? $"https://github.com/organizations/{_settings.Owner}/billing"
            : "https://github.com/settings/billing/summary";
        OpenUrl(url);
    }

    private void BillingToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.BillingCollapsed = !_settings.BillingCollapsed;
        ApplyBillingCollapsed();
        _settingsService.Save(_settings);
    }

    private void ApplyBillingCollapsed()
    {
        var collapsed = _settings.BillingCollapsed;
        BillingDetails.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        BillingToggle.Content = collapsed ? "▸ actions usage this month" : "▾ actions usage this month";
        BillingToggle.ToolTip = collapsed ? "Show details" : "Hide details";
    }

    private static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme != Uri.UriSchemeHttps) return;
        if (!IsGitHubHost(uri.Host)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private static bool IsGitHubHost(string host) =>
        host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase);
}
