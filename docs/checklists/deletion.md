# Delete to Recycle Bin as in File Explorer (FR-ACT-06, FR-ACT-09, ADR-017) — stage I3.2, I3.5

All objects live in the temp folder `%TEMP%\FsmCheck-<GUID>`; only `Fsm*-<GUID>` objects may reach the Recycle Bin — tell the owner which. Do not empty the Recycle Bin and do not restore from it.

| # | Scenario | Expected | Result |
|---|---|---|---|
| 1 | A file and a folder → "Delete" / Del | Both in the Recycle Bin; the numbers decreased without a rescan; message "Moved X to the Recycle Bin…" with "Open Recycle Bin" | ☐ |
| 2 | Windows confirmation turned on (Recycle Bin → Properties → "Display delete confirmation dialog") / turned off | On: Windows asks; "No" → nothing deleted, no message. Off: deleted at once, as in File Explorer | ☐ |
| 3 | File locked by another process + another file | Windows "File In Use" window; "Skip" → the other one deleted, the locked one stays in the list, numbers correct | ☐ |
| 4 | Object without a Recycle Bin (`\\localhost\C$\…\FsmCheck-<GUID>` scanned via UNC) | Windows asks "Delete permanently?"; "No" → the file stays | ☐ |
| 5 | The current folder deleted (tree pane active) | Focus moves to the nearest existing ancestor | ☐ |
| 6 | "Cancel" in the Windows progress window (several hundred files) | The numbers match what actually went | ☐ |
| 7 | Scan root selected | "Delete" disabled with the hint "analyze its parent folder" | ☐ |
| 8 | *Optional:* owner's USB drive without a Recycle Bin | Windows asks "Delete permanently?" | ☐ non-blocking |
| 9 | Volume ejected after the scan (I3.5) | Actions disabled, InfoBar "Volume unavailable" (NFR-REL-03) | ☐ |
