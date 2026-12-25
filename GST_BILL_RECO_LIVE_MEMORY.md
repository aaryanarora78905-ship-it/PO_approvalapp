# GST Bill Reco live memory

Live `PO_approvalapp_sg` is on Render Free, **512MB**. On 25 Dec 2026 a stored Plastene full-year reco (`1 Apr 2025` to `31 Mar 2026`) ran out of memory on a process that had been up since 10:34 AM. The same stored reco finished after Render restarted the instance.

The plan upgrade is separate. Until that happens, live uses the low-memory path below. After the upgrade, turn the two parallel flags back on.

## Current live settings

In `POApprovalAPI/appsettings.json`:

```json
"GstBillReco": {
  "AllowedUsers": [ "prakash", "gstho" ],
  "ParallelMonthLoad": false,
  "ParallelMatchLoad": false
}
```

| Flag | Now | After Render upgrade |
|---|---|---|
| `GstBillReco:ParallelMonthLoad` | `false` — load one 2B month at a time | `true` — query months side by side |
| `GstBillReco:ParallelMatchLoad` | `false` — load earlier 2B, later 2B, then ERP one after another | `true` — load those three together |

These flags can also be set as Render environment variables:

- `GstBillReco__ParallelMonthLoad=true`
- `GstBillReco__ParallelMatchLoad=true`

## What changed for 512MB

1. **Sequential 2B month load**  
   `Gst2BSnapshotService.GetMatchingDocumentsAsync` used `Task.WhenAll` so every month in the match window was queried at once. With `ParallelMonthLoad` false, it queries one month, appends the rows, then queries the next month.

2. **Sequential match inputs**  
   `GstBillRecoService.LoadMatchInputsAsync` used to start earlier 2B, later 2B, and ERP together. With `ParallelMatchLoad` false, it loads earlier 2B, then later 2B, then ERP. Inside earlier/later load, documents and amendments are also read one after the other.

3. **Drop raw 2B documents after parse**  
   `ReconcileStoredCoreAsync` keeps the raw document list only while it builds `TwoBParse` rows, then leaves that block so the raw list can be collected before ERP and matching.

4. **One reco at a time**  
   `ReconcileAsync` and `ReconcileStoredAsync` take a process lock. A second reco while one is running returns `GST bill reconciliation is already running.`

5. **Close Chrome when no GST login is open**  
   `GstPortalBrowserService.RemoveSessionAsync` now calls `ResetBrowserAsync` when `_sessions` is empty. Chrome stays up only while a captcha/OTP/download session is open. After Fetch completes, times out, or the session is closed, Chrome is shut so the next stored reco does not share the 512MB box with it.

6. **Leave room for Chrome**  
   On the Render 512MB host, startup cache warmup is skipped for BOM, sales dashboard, GST liability, export bill overdue, and HR master. Those pages still load on first request. Before GST Chrome starts, `LiveHostMemory.PrepareForChrome` clears `IMemoryCache`, collects memory, and refuses the login if the host is still using more than the limit minus 280MB.

## After the Render upgrade

1. Upgrade `PO_approvalapp_sg` off Free 512MB.
2. Set both flags to `true` in `appsettings.json`, or set the two Render environment variables above.
3. Redeploy so the API reads the new settings.
4. Leave the reco lock and Chrome close in place unless you later decide to reuse one Chrome across Fetch calls. Those two are safe on a larger instance; the flags are the parallel switch.

## Files

- `POApprovalAPI/appsettings.json`
- `POApprovalAPI/Services/Gst2BSnapshotService.cs` — `GetMatchingDocumentsAsync`
- `POApprovalAPI/Services/GstBillRecoService.cs` — reco lock, `LoadMatchInputsAsync`, stored parse scope
- `POApprovalAPI/Services/GstPortalBrowserService.cs` — `RemoveSessionAsync`
- `POApprovalAPI/Services/LiveHostMemory.cs` — skip warmup, free caches, refuse Chrome when memory is tight
- `POApprovalAPI/Services/BomCacheWarmupService.cs`
- `POApprovalAPI/Services/SalesDashboardCacheWarmupService.cs`
- `POApprovalAPI/Services/GstLiabilityCacheWarmupService.cs`
- `POApprovalAPI/Services/ExportBillOverdueCacheWarmupService.cs`
- `POApprovalAPI/Services/HrMasterCacheWarmupService.cs`

## Check after deploy

Stored reco, no GST login: Plastene India Limited, `2025-04-01` to `2026-03-31`, user `prakash`, `POST /api/gst-bill-reco/run-stored`.

Expect the same match counts as the last successful live run: **14048** matched. Sequential load will take longer than the old parallel load.
