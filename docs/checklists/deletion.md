# Delete to Recycle Bin as in File Explorer (FR-ACT-06, FR-ACT-09, ADR-017) — stage I3.2, I3.5

All objects live in the temp folder `%TEMP%\FsmCheck-<GUID>`; only `Fsm*-<GUID>` objects may reach the Recycle Bin — tell the owner which. Do not empty the Recycle Bin and do not restore from it.

| # | Scenario | Expected | Result |
|---|---|---|---|
| 1 | A file and a folder → "Delete" / Del | Both in the Recycle Bin; the numbers decreased without a rescan; message "Moved X to the Recycle Bin…" with "Open Recycle Bin" | ☐ |
| 2 | Windows confirmation turned on (Recycle Bin → Properties → "Display delete confirmation dialog") / turned off | On: only Windows asks (no app dialog); "No" → nothing deleted, no message. Off: only the app asks (ADR-019); "Cancel" / Enter → nothing deleted; "Delete" → deleted | ✅ (off, "Cancel" — UI test; on — owner, 2026-12-05) |
| 3 | File locked by another process + another file | Windows "File In Use" window; "Skip" → the other one deleted, the locked one stays in the list, numbers correct | ☐ |
| 4 | Object without a Recycle Bin (`\\localhost\C$\…\FsmCheck-<GUID>` scanned via UNC) | Windows asks "Delete permanently?"; "No" → the file stays | ☐ |
| 5 | The current folder deleted (tree pane active) | Focus moves to the nearest existing ancestor | ☐ |
| 6 | "Cancel" in the Windows progress window (several hundred files) | The numbers match what actually went | ☐ |
| 7 | Scan root selected | "Delete" disabled with the hint "analyze its parent folder" | ☐ |
| 8 | *Optional:* owner's USB drive without a Recycle Bin | Windows asks "Delete permanently?" | ☐ non-blocking |
| 9a | USB drive scanned, then "Safely remove", window active (I3.5) | Within 5 s InfoBar "Volume unavailable"; all 5 card buttons and menu items disabled; Del/Enter/double-click do nothing; tree and lists can be browsed (NFR-REL-03) | ☐ |
| 9b | Drive removed while the window is minimized/inactive, then return to it | InfoBar at once | ☐ |
| 9c | Drive removed and Del pressed at once (< 5 s) | Nothing deleted, numbers unchanged, InfoBar shown | ☐ |
| 9d | Drive inserted back | InfoBar stays, actions disabled; F5 — a normal rescan, after it everything works | ☐ |
| 9e | F5 with the drive removed | Start screen with the error "device not ready" | ☐ |
| 9f | *Optional:* network share, network disconnected | As 9a | ☐ non-blocking |
