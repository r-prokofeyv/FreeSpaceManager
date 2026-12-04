# Cloud files (FR-SCAN-07) — manual check

The scanner is checked via ScanBench on the owner's existing OneDrive folder. The scanner and the scripts below **only read**: attributes come from the directory entry, cloud files are not opened. Registering a sync root is forbidden — the installed OneDrive client is used.

On the agent's test bench (2026-11-21) `%OneDrive%` holds one file and no placeholders, so the check was not run automatically. **Awaiting owner.**

## Preparation (owner)
1. In File Explorer, in the OneDrive folder, pick a folder with several files totalling ≥ 50 MB → "Free up space" (the files become "online-only", cloud icon). For step 4 — "Free up space" on one more whole folder and make sure its contents were not opened.
2. Build: `dotnet build FreeSpaceManager.slnx -c Release`.
3. Capture attributes **before** the scan (PowerShell; `Get-ChildItem` reads the directory entry, no hydration):

```powershell
$root = "$env:OneDrive\<folder>"
Get-ChildItem $root -Recurse -Force -File | ForEach-Object { '{0:X8} {1,12} {2}' -f [int]$_.Attributes, $_.Length, $_.FullName } | Set-Content "$env:TEMP\cloud-before.txt"
(Get-Content "$env:TEMP\cloud-before.txt" | Where-Object { ([Convert]::ToInt32($_.Substring(0,8),16) -band 0x400000) -ne 0 }).Count
```

## Checks

| # | Action | Expected | Result |
|---|---|---|---|
| 1 | `tools\ScanBench\bin\Release\net10.0-windows10.0.26100.0\ScanBench.exe scan "$env:OneDrive" --runs 1`, then capture attributes again into `cloud-after.txt` and run `Compare-Object (Get-Content $env:TEMP\cloud-before.txt) (Get-Content $env:TEMP\cloud-after.txt)` | No differences: placeholders keep attribute `0x400000` (`RECALL_ON_DATA_ACCESS`); OneDrive shows no file downloads (tray icon, "Downloading…" in File Explorer) | ☐ |
| 2 | In the ScanBench output | `cloud` > 0 (number of cloud files); no errors related to the OneDrive folder | ☐ |
| 3 | Sizes: `scan "$env:OneDrive\<folder>" --runs 1` | "logical" ≈ sum of file sizes (as in folder Properties), "on disk" ≈ 0 for placeholders | ☐ |
| 4 | `scan "$env:OneDrive" --runs 1 --no-expand-cloud` on the fully freed folder (the directory has `RECALL_ON_DATA_ACCESS`) | `dirs`/`files` lower than in step 1 (not-downloaded directories are "not downloaded" leaves); no hydration (repeat the attribute comparison) | ☐ |
| 5 | Process Monitor (optional): filter `Process Name is ScanBench.exe`, `Path begins with %OneDrive%` | No `CreateFile` on placeholder files (only on directories — `FILE_LIST_DIRECTORY`) | ☐ |

## Result
Date, build (commit), result per step, notes — here.

After the check, the files may be set back to "Always keep on this device" if the owner wishes; the agent does not do this.
