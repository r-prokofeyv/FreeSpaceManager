# Delete to Recycle Bin (FR-ACT-06, FR-ACT-08, ADR-013, ADR-017) — stage I3.2–I3.5

All objects live in the temp folder `%TEMP%\FsmCheck-<GUID>`. Do not empty the Recycle Bin; tell the owner about files placed there.

| # | Scenario | Expected | Result |
|---|---|---|---|
| 1 | To Recycle Bin, a regular file and a folder | Moved, `psiNewlyCreated != null`, no shell dialogs; figures decreased without rescanning | ☐ |
| 2 | Cancel in the confirmation dialog | Nothing deleted | ☐ |
| 3 | File locked by another process | "Could not delete" with the reason, other objects deleted, no shell dialog | ☐ |
| 4 | Path ≥ 260 characters | "Delete" button disabled, tooltip with the reason | ☐ |
| 5 | Volume without a Recycle Bin / network path | Button disabled, tooltip "this drive has no Recycle Bin" | ☐ |
| 6 | Protected path (`C:\Windows`, drive root, Documents) | Button disabled, tooltip with the reason | ☐ |
| 7 | Path of category Warn (`AppData\…`) | Deletion possible, yellow warning in the dialog | ☐ |
| 8 | File changed after the scan | Not deleted, reason "changed after scanning" | ☐ |
| 9 | Current folder deleted | Focus moved to the nearest existing ancestor | ☐ |
| 10 | `SetOwnerWindow(hwnd)` of the app window | No shell dialogs at all (repeat of S2 with a real window) | ☐ |
| 11 | Volume ejected after the scan | Actions disabled, InfoBar "Volume unavailable" (NFR-REL-03) | ☐ |
| 12 | *Optional:* `PreDeleteItem` on a volume without a Recycle Bin (owner's USB stick/VHD) | Called without `TSF_DELETE_RECYCLE_IF_POSSIBLE` before deletion; a veto cancels deletion | ☐ non-blocking |
