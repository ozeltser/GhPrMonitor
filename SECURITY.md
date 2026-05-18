# Security Policy

## Reporting a vulnerability

Please **do not** open a public GitHub issue for security problems.

Preferred channel: [GitHub Security Advisories](https://github.com/ozeltser/GhPrMonitor/security/advisories/new) — private and creates a tracked thread.

Alternative: email `oleg@zeltsergroup.com`. Please include reproduction steps and an assessment of impact. Expect an acknowledgment within a few business days.

## Scope

In scope:

- The desktop application itself (`GhPrMonitor/**`).
- Handling of the GitHub Personal Access Token at rest, in memory, and in transit.
- URL launching, input validation, deserialization, file I/O.

Out of scope:

- Vulnerabilities in `Octokit` or other upstream NuGet packages (report those to their maintainers; we will track them via Dependabot).
- Findings that require an attacker who already has interactive Administrator access on the user's Windows account.
- Social-engineering attacks against the user that do not involve a bug in this app.

## Disclosure

Once a fix is available, the advisory is published with credit to the reporter (unless they prefer to remain anonymous). For high-severity issues a patched release is cut before public disclosure.
