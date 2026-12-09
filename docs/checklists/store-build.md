# Store build and the File Explorer item (FR-INT-02, ADR-020) — manual check

Checks the packaged (MSIX) build and its "Analyze disk usage" item in the Windows 11 top-level menu. The folder build must add nothing to File Explorer. The agent only reads and registers the package for the current user; nothing is written to the registry by the app.

On 2026-12-09 (spike 2, loose package) the owner passed 2, 3, 4, 5, 6 and 7 (spaces and non-Latin letters) in File Explorer, and 10 (folder build, no item). Not done: 1, 8, 9 (optional) and 11, which needs a package that the Store signed.

## Preparation
1. Windows 11 with Developer Mode on (for a loose package). The git-ignored `tools/local/store-identity.props` holds the Store identity.
2. Build: `dotnet build src/FreeSpaceManager.App -c Debug -p:Platform=x64 -p:FsmStoreBuild=true`.
3. Register: `Add-AppxPackage -Register <output>\AppxManifest.xml` (output is under `bin\store`). If the item does not show, restart `explorer.exe`.
4. A test folder with a few files, for example `%TEMP%\FsmCheck-<GUID>`.

## Checks

| # | Action | Expected | Result |
|---|---|---|---|
| 1 | Start the packaged app from the Start menu | It starts, the window and icon are the same as in the folder build | ☐ |
| 2 | Right-click the test folder | "Analyze disk usage" with the app icon is in the short menu (not under "Show more options"); text in the UI language | ☐ |
| 3 | Click it | The app opens and scans exactly that folder | ☐ |
| 4 | Right-click the empty space inside an open folder | The item is there and scans that folder | ☐ |
| 5 | Select two folders, right-click | The item is not shown | ☐ |
| 6 | Right-click a drive in "This PC" | No item (known limit, FR-INT-02) | ☐ |
| 7 | A folder whose path has spaces and non-Latin letters; the app's own path field with a drive root (`D:\`) | Scanned correctly, no quote errors | ☐ |
| 8 | Close the app, wait two minutes, check Task Manager | No stray `FreeSpaceManager.exe` left from the menu server | ☐ |
| 9 | `Remove-AppxPackage` | The item disappears from the menu after Explorer restarts; settings and logs stay in `%LOCALAPPDATA%\FreeSpaceManager` | ☐ |
| 10 | Run the folder build (no package installed) and right-click a folder | No item; `reg` shows no new keys from the app (compare `HKCU\Software\Classes` before and after) | ☐ |
| 11 | Store-signed package (after submission): repeat 1–5; settings and logs location; UI language; the Store accepts `runFullTrust` | Same as above | ☐ |

## Result
Date, build (commit), result per step, notes — here.
