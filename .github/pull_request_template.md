## What and why

<!-- Plan item (e.g. I3.2) and the requirement keys (FR-…, NFR-…) this change covers. -->

## Checks

<!-- 1. Commit and push the branch.
     2. Run `powershell -File tools/pre-pr-check.ps1`: it scans the commit and publishes the
        commit status "sonar/local" (shown below on this page, in the checks list).
     3. Paste the line from artifacts/sonar/pre-pr.md here. -->

Result of `tools/pre-pr-check.ps1`:

> 

- [ ] Pre-PR check passed on the last commit: build without warnings, tests green, SonarQube Quality Gate OK, no new Sonar issues (status `sonar/local` is green)
- [ ] New or changed behavior is covered by tests
- [ ] Documents updated where the meaning changed (`docs/`)
