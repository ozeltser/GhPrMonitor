# GhPrMonitor

A small Windows desktop app that watches a single GitHub repository and surfaces, at a glance, the CI state of its open pull requests and its main-branch workflows.

Built with WPF on .NET 10, dark GitHub-inspired palette, no server component, no telemetry.

## Features

- Colored status dot per PR (passing / failing / running / cancelled / no-checks / unknown). Purple means the CI state could not be loaded.
- Draft PRs render as a hollow ring in the CI color.
- Merge-conflict PRs blink.
- Main-branch workflows grid showing latest run per workflow.
- Optional, collapsible Actions billing card for the current month (minutes used vs. included, top repos by spend).
- Refresh interval picker (15s – 15m), pin-on-top, manual refresh.
- Fits its height to the PR list until you drag the top or bottom edge, then keeps your height.
- Remembers window position, size, and pin state across sessions.

## Install

Download from the [latest release](https://github.com/ozeltser/GhPrMonitor/releases/latest) (64-bit Windows; .NET is included):

- **`-setup.exe`** installs for your user account, with a Start menu entry and uninstaller. No admin rights needed.
- **`-portable.zip`** contains the app as a single `.exe` to run from anywhere.

The files are not code-signed, so Windows SmartScreen may warn on first run. `SHA256SUMS.txt` in each release lets you check a download with `Get-FileHash`. The app does not update itself.

Uninstalling leaves your settings and encrypted token in `%AppData%\GhPrMonitor`; delete that folder to remove them.

## Build and run

Requires the .NET 10 SDK on Windows.

```powershell
dotnet build GhPrMonitor.slnx -c Debug
dotnet run --project GhPrMonitor/GhPrMonitor.csproj
```

To publish a release, push a version tag. The [release workflow](.github/workflows/release.yml) builds, tests and uploads the files:

```powershell
git tag v1.2.3
git push origin v1.2.3
```

## First-run setup

1. Open **Settings**.
2. Enter `Owner`, `Repository`, optional `Main branch` (defaults to `main`).
3. Paste a GitHub Personal Access Token. The app only reads, so give it as little access as you can:
   - **Public repo:** a fine-grained PAT with public read-only access.
   - **Private repo:** a classic PAT with `repo` scope. GitHub does not offer check-run access to fine-grained PATs, so with one, private PRs show as unknown. `repo` also grants write access to every repo you can write to, so set an expiry.
4. Save. The first refresh runs immediately and the timer takes over.

## Where things are stored

| What | Where |
|---|---|
| Settings (owner, repo, window position, encrypted token) | `%AppData%\GhPrMonitor\settings.json` |
| Per-install encryption entropy for the PAT | `%AppData%\GhPrMonitor\entropy.bin` (ACL'd to current user) |

The PAT is encrypted at rest with Windows DPAPI (`CurrentUser` scope) combined with a per-install entropy file. The token is never written to disk in plaintext and never logged. It is decrypted for each refresh, and copies can stay in process memory until .NET reclaims them.

## Security

DPAPI protects the token from other Windows accounts and from someone who copies the files. It does not protect it from malware running as you.

See [SECURITY.md](SECURITY.md) for how to report vulnerabilities.

## License

[MIT](LICENSE)
