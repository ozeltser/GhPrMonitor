# GhPrMonitor

A small Windows desktop app that watches a single GitHub repository and surfaces, at a glance, the CI state of its open pull requests and its main-branch workflows.

Built with WPF on .NET 9, dark GitHub-inspired palette, no server component, no telemetry.

## Features

- Colored status dot per PR (passing / failing / running / cancelled / no-checks).
- Draft PRs render as a hollow ring in the CI color.
- Merge-conflict PRs blink.
- Main-branch workflows grid showing latest run per workflow.
- Optional Actions billing card (minutes used vs. included, top repos by spend).
- Refresh interval picker (15s – 15m), pin-on-top, manual refresh.
- Remembers window position, size, and pin state across sessions.

## Build and run

Requires the .NET 9 SDK on Windows.

```powershell
dotnet build GhPrMonitor.slnx -c Debug
dotnet run --project GhPrMonitor/GhPrMonitor.csproj
```

## First-run setup

1. Open **Settings**.
2. Enter `Owner`, `Repository`, optional `Main branch` (defaults to `main`).
3. Paste a GitHub Personal Access Token. A `repo`-scoped classic PAT works; a fine-grained PAT with read access to the repo + Actions is also fine.
4. Save. The first refresh runs immediately and the timer takes over.

## Where things are stored

| What | Where |
|---|---|
| Settings (owner, repo, window position, encrypted token) | `%AppData%\GhPrMonitor\settings.json` |
| Per-install encryption entropy for the PAT | `%AppData%\GhPrMonitor\entropy.bin` (ACL'd to current user) |

The PAT is encrypted at rest with Windows DPAPI (`CurrentUser` scope) combined with a per-install entropy file. The token is never written to disk in plaintext, never logged, and only lives in memory for the duration of an API call.

## Security

See [SECURITY.md](SECURITY.md) for how to report vulnerabilities.

## License

[MIT](LICENSE)
