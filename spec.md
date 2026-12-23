# GhPrMonitor — Specification

A small Windows desktop app that watches a single GitHub repository and surfaces, at a glance, the CI state of its open pull requests and its main branch. This document describes the application **as currently implemented**. Planned or hypothetical features are not included; current limitations are listed in [Non-goals and known limitations](#non-goals-and-known-limitations).

---

## 1. Overview

GhPrMonitor is a WPF application that polls the GitHub REST API on a configurable interval and renders:

- A header bar with refresh-interval picker, pin-on-top toggle, manual refresh, and settings.
- A "main branch" status card showing the latest push-triggered workflow run.
- A scrollable list of all open pull requests, each annotated with a CI state dot.
- A status bar showing the last refresh time and the configured `owner/repo`.

Clicking any PR card or the main-branch card opens the corresponding GitHub URL in the user's default browser.

The app uses a dark, GitHub-inspired colour palette (`#0D1117` background, `#E6EDF3` foreground, `#1F6FEB` accent).

## 2. Goals

- Give a developer a persistent, always-visible, low-friction view of CI health on one repository.
- Auto-refresh on a short cadence without the user having to look at it.
- Stay out of the way: small window, optional always-on-top, remembers its position.
- Single-binary install: no server component, no database, configuration is local.

## 3. Non-goals and known limitations

These are explicitly not implemented today. Some are candidate future features; this section serves as the roadmap surface.

- **Single repository only.** `AppSettings` holds exactly one `Owner` / `Repo` / `MainBranch`. Watching multiple repositories at once is a known limitation and a candidate future feature.
- **Cross-platform support is a non-goal.** The app targets `net10.0-windows`, uses WPF, and stores its token via Windows DPAPI. macOS/Linux ports are out of scope.
- **No notifications, no sounds, no tray icon.** The app is purely visual and only updates when in the foreground polling cycle (the timer fires regardless of focus, but there is no OS-level alert).
- **No filtering or search** within the PR list (e.g. by author, label, draft state). All open PRs are shown, ordered by last update.
- **No required-checks awareness.** The PR CI signal is computed from the union of check-runs and combined commit status on the head SHA, with no filter by workflow name or by the repository's branch protection "required" set. **TODO**: respect required checks so that a failing-but-not-required check does not turn a PR red.
- **Authentication is limited to PATs**, stored encrypted at rest. Fine-grained PATs work for public repositories; private ones need a classic PAT with `repo` scope, because GitHub does not offer check-run access to fine-grained PATs. GitHub App / OAuth device flow are **not** supported.
- **No telemetry, analytics, or crash reporting.** The app makes no outbound network calls other than to `api.github.com` via Octokit.
- **No accessibility customizations** beyond what WPF provides by default.
- **No retry or backoff** beyond the API quota pause described in [§7.4](#74-client-configuration).
- **No offline mode.** When the network is unreachable the refresh fails and the status bar shows the error; the previously displayed data remains on screen until the next successful refresh.

## 4. Platform and build

- **Framework:** .NET 10, `net10.0-windows`, `UseWPF=true`, nullable enabled, implicit usings enabled.
- **Output:** `WinExe`.
- **Dependencies (NuGet):**
  - `Octokit` 14.0.0 — GitHub REST client.
  - DPAPI token encryption uses `ProtectedData`, which ships with .NET 10.
- **Solution layout:** `GhPrMonitor.slnx` at the repo root, single project under `GhPrMonitor/`.

## 5. User experience

### 5.1 Main window

Fixed width 400 px (resizable, `MinWidth=320`), `SizeToContent=Height` so the window grows/shrinks with the PR count, up to 75% of the work area; the PR list scrolls if longer. Dragging or double-clicking the top or bottom edge switches to a user-chosen height, up to the full screen, which the PR list fills. Window starts in `Manual` placement and restores its last `Left`/`Top`/`Width`/`Height` if those are still on a visible monitor (at least 80 px of title bar must intersect the virtual screen).

Layout, top to bottom:

1. **Header bar** (`#161B22`, 1 px bottom border)
   - Title `PRs`.
   - Interval combo box: `15s`, `30s`, `1m`, `2m`, `5m`, `15m` (values are seconds in the `Tag`). Selecting a value persists it and restarts the timer.
   - **Pin** toggle: binds to `Window.Topmost`. Persisted.
   - **Refresh** button: triggers an immediate refresh. Disabled while a refresh is in flight.
   - **Settings** button: opens the settings dialog.
2. **Main-branch CI card** (rounded, clickable)
   - Coloured status dot.
   - Headline: `"{WorkflowName} — {state label}"` or `"no recent runs"` when there is no push run.
   - Sub-line: `"{shortSha} by {actor}  ·  {relative time}"`.
   - Click opens the workflow run on github.com.
3. **PR list** (scrollable, `ItemsControl`)
   - Empty placeholder text when there are no PRs or when the app is not yet configured.
   - Each card: coloured status dot, `"#{number} {title}"` (prefixed `"[draft] "` if the PR is a draft), sub-line `"by {author}  ·  {branch}"`. Click opens the PR.
4. **Status bar** (`#161B22`, 1 px top border)
   - Idle text format: `"updated HH:mm:ss  ·  owner/repo"`.
   - During refresh: `"refreshing…"`.
   - On error: `"error: {message}"` or `"auth error"` if the token cannot be decrypted.

### 5.2 Settings window

Modal, owned by main window, fixed 420 × 360, non-resizable. Fields:

- **Owner** (text) — required.
- **Repository name** (text) — required.
- **Main branch** (text) — defaults to `main` when blank.
- **Personal Access Token** (password) — required on first setup; the hint switches to "Leave blank to keep existing token." once one is stored. Only re-encrypted and saved when a non-empty value is entered.
- **Polling interval** (text, seconds, min 15) — invalid input or `< 15` falls back to `60`.

Buttons: **Cancel** (`DialogResult=false`) and **Save** (`DialogResult=true`). On save, validation enforces non-empty owner/repo and that an encrypted token exists; otherwise a `MessageBox` warns and the dialog stays open.

When settings are saved the main window reloads `AppSettings`, re-syncs the interval combo, restarts the timer, and triggers an immediate refresh.

### 5.3 CI state colours and labels

Defined on `CiState` (`Models/CiState.cs`). The same enum is rendered for both PRs and the main branch.

| State       | Label       | Colour      |
| ----------- | ----------- | ----------- |
| `Success`   | `passing`   | `#2EA043`   |
| `Failure`   | `failing`   | `#CF222E`   |
| `Pending`   | `running`   | `#BF8700`   |
| `Cancelled` | `cancelled` | `#6E7681`   |
| `NoChecks`  | `no checks` | `#6E7681`   |
| `Unknown`   | `unknown`   | `#A371F7`   |

Brushes are produced by `CiStateExtensions.Brush()`; PR-card dots bind via `CiStateBrushConverter`.

## 6. Polling and refresh

- A `DispatcherTimer` is started in `OnLoaded` (only if configured) and on every settings save / interval change.
- Interval is `max(15, settings.PollingSeconds)` seconds; the floor is enforced both in the dialog and at timer start, so a hand-edited settings file cannot poll faster than 15 s.
- Each tick calls `RefreshAsync`. A `CancellationTokenSource` cancels any in-flight refresh when a new one starts (e.g. user clicks Refresh during a slow tick).
- One refresh issues two parallel API calls (`GetOpenPullRequestsAsync`, `GetMainBranchStatusAsync`) via `Task.WhenAll`, then renders both.
- The token is decrypted once per refresh from `EncryptedTokenBase64`; if decryption fails the empty PR placeholder is shown with `"Token could not be decrypted. Re-enter it in Settings."` and status bar reads `auth error`.
- Errors from the GitHub API are caught at the refresh level and surfaced as `error: {ex.Message}` in the status bar. The timer is **not** stopped on error; the next tick will retry.

## 7. GitHub API usage

Implemented in `Services/GitHubService.cs` using Octokit 14.

### 7.1 Open pull requests

```
GET /repos/{owner}/{repo}/pulls?state=open
```

For each PR, the head SHA is read (`pr.Head.Sha`) and resolved to a `CiState` via `GetStateForShaAsync`. PRs are returned sorted by `UpdatedAt` descending.

### 7.2 PR CI state per head SHA

`GetStateForShaAsync` runs the following two calls in parallel and unions their results:

- `GET /repos/{owner}/{repo}/commits/{sha}/check-runs`
- `GET /repos/{owner}/{repo}/commits/{sha}/status` (combined status)

Aggregation rules, in order:

1. Any `Failure` / `TimedOut` / `ActionRequired` check-run, or any `Failure` / `Error` combined-status entry → `Failure`.
2. Either API call failed → `Unknown`, because the missing data may include a failure.
3. Any non-`Completed` check-run, or any `Pending` combined-status entry → `Pending`.
4. Any `Cancelled` check-run → `Cancelled`.
5. Otherwise, if the union has zero entries → `NoChecks`.
6. Otherwise → `Success`.

> **TODO**: filter by the repo's required-check set so non-required failing checks do not turn a PR red.

### 7.3 Main branch status

```
GET /repos/{owner}/{repo}/actions/runs?branch={mainBranch}&event=push
```

Takes the latest run by `CreatedAt` and maps:

| `WorkflowRunConclusion`             | `CiState`   |
| ----------------------------------- | ----------- |
| not completed (any status)          | `Pending`   |
| `Success`, `Neutral`, `Skipped`     | `Success`   |
| `Failure`, `TimedOut`, `ActionRequired` | `Failure` |
| `Cancelled`                         | `Cancelled` |
| anything else                       | `Unknown`   |

When `WorkflowRuns` is empty, the result is `CiState.NoChecks` and the headline reads `"no recent runs"`.

### 7.4 Client configuration

`new GitHubClient(new ProductHeaderValue("GhPrMonitor"))` with `Credentials = new Credentials(token)`. At most 8 Octokit lookups run at once. When less than 10% of the hourly API quota is left, the remaining lookups are skipped and refreshes pause until the quota resets. There is no retry or backoff.

## 8. Data model

All in `GhPrMonitor.Models`.

### 8.1 `AppSettings`

| Field                   | Type      | Default | Notes                                                  |
| ----------------------- | --------- | ------- | ------------------------------------------------------ |
| `Owner`                 | `string`  | `""`    | GitHub user or org login.                              |
| `Repo`                  | `string`  | `""`    | Repository name.                                       |
| `EncryptedTokenBase64`  | `string`  | `""`    | DPAPI-protected PAT, base64-encoded.                   |
| `PollingSeconds`        | `int`     | `60`    | Floor of 15 enforced at runtime.                       |
| `AlwaysOnTop`           | `bool`    | `true`  | Bound to `Window.Topmost`.                             |
| `MainBranch`            | `string`  | `"main"`| Used when querying workflow runs.                      |
| `WindowLeft/Top/Width`  | `double?` | `null`  | Persisted on close, restored if still on-screen.       |
| `WindowHeight`          | `double?` | `null`  | Set only once the user has chosen a height.            |
| `BillingCollapsed`      | `bool`    | `false` | Billing card shows only its header.                    |

`IsConfigured` is true iff `Owner`, `Repo`, and `EncryptedTokenBase64` are all set and the owner and repo contain only characters GitHub allows in names.

### 8.2 `PullRequestInfo`

`Number`, `Title`, `Author`, `Branch`, `HtmlUrl`, `UpdatedAt`, `IsDraft`, `Status` (`CiState`).
Display helpers: `DisplayTitle` (prefixes `[draft] ` when draft), `NumberDisplay` (`"#{Number}"`), `SubLine` (`"by {Author}  ·  {Branch}"`).

### 8.3 `MainBranchStatus`

`Status`, `WorkflowName`, `CommitMessage`, `CommitShortSha` (first 7 of `HeadSha`), `Actor`, `RunAt`, `HtmlUrl`.
Display helpers: `Headline`, `SubLine`. `FormatRelative` produces `"just now"` / `"{m}m ago"` / `"{h}h ago"` / `"{d}d ago"`.

### 8.4 `CiState`

Enum: `Unknown`, `NoChecks`, `Pending`, `Success`, `Failure`, `Cancelled`. Extensions provide `Label()` and `Brush()` (see [§5.3](#53-ci-state-colours-and-labels)).

## 9. Settings persistence and security

Implemented in `Services/SettingsService.cs`.

- **Location:** `%AppData%\GhPrMonitor\settings.json` (i.e. `Environment.SpecialFolder.ApplicationData`). Directory is created on save if missing.
- **Format:** JSON, indented (`WriteIndented = true`), serialized via `System.Text.Json`.
- **Load failures** (missing file, invalid JSON) silently produce a default `AppSettings`.
- **Token at rest:** `EncryptToken` calls `ProtectedData.Protect(..., DataProtectionScope.CurrentUser)`, base64-encodes, and stores. `DecryptToken` reverses it; on failure (e.g. settings copied to another user account or machine) it returns `""`, which the UI surfaces as `"Token could not be decrypted. Re-enter it in Settings."`.
- **Token at runtime:** the plaintext PAT exists only inside `RefreshAsync`'s local variable and inside the `GitHubClient.Credentials` and the billing `HttpClient` header. It is never logged or written to disk, but .NET strings cannot be wiped, so copies can remain in process memory until garbage collection.

> **Auth direction (call-out, not implemented):** the current model is a **Personal Access Token** protected by Windows DPAPI scoped to the current user. Future directions worth considering: GitHub App installation tokens or OAuth device flow.

## 10. Project layout

```
GhPrMonitor.slnx
GhPrMonitor/
├── App.xaml, App.xaml.cs               # Application bootstrap, registers CiStateBrushConverter
├── MainWindow.xaml, .xaml.cs           # Header, main-branch card, PR list, status bar; timer + refresh
├── SettingsWindow.xaml, .xaml.cs       # Modal config dialog
├── Converters/
│   └── CiStateBrushConverter.cs        # CiState → SolidColorBrush for XAML bindings
├── Models/
│   ├── AppSettings.cs                  # Persisted user config
│   ├── CiState.cs                      # Enum + Label/Brush extensions
│   ├── MainBranchStatus.cs             # View model for the main-branch card
│   └── PullRequestInfo.cs              # View model for a PR card
├── Services/
│   ├── GitHubService.cs                # Octokit calls + CI-state aggregation
│   └── SettingsService.cs              # JSON load/save + DPAPI token encryption
└── GhPrMonitor.csproj
```

## 11. Build and run

```
dotnet build GhPrMonitor.slnx -c Debug
dotnet run --project GhPrMonitor/GhPrMonitor.csproj
```

First-run flow:

1. Window opens with the placeholder `"Configure repo and token in Settings to begin."`.
2. User opens **Settings**, enters `Owner`, `Repo`, optionally `Main branch`, and a PAT (see README for the access it needs).
3. On Save, the token is encrypted to `%AppData%\GhPrMonitor\settings.json`, the timer starts, and the first refresh runs.
