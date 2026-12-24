using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public class MrnRollMaterialService
{
    private const string RollGodown = "Roll Material Godown";
    private static readonly string[] LoomFabricCodes = { "WIP00023", "WIP00024", "WIP00025", "WIP00026", "WIPTEST01" };
    private static readonly string[] NeedleFabricCodes = { "WIP00032", "WIP00033", "WIP00034", "SMFOO161", "WIPTEST02" };
    private readonly DatabaseService _database;

    public MrnRollMaterialService(DatabaseService database) => _database = database;

    public async Task<MrnRollMaterialSummary?> GetSummaryAsync(string srNo, CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        if (sr.Length == 0)
            throw new ArgumentException("MRN number is required.");

        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(ct);

        string company = "", party = "", bill = "";
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT TOP 1 CompanyName, PartyName, BillNo FROM Vw_StoreInwards WITH (NOLOCK) WHERE SrNo = @sr";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return null;
            company = r.GetString(0).Trim();
            party = r.GetString(1).Trim();
            bill = r.IsDBNull(2) ? "" : r.GetString(2).Trim();
        }

        var internalVendor = await IsInternalVendorAsync(connection, party, ct);
        var summary = new MrnRollMaterialSummary
        {
            SrNo = sr,
            PartyName = party,
            BillNo = bill,
            IsInternalVendor = internalVendor,
        };

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT v.ItemCode, SUM(ISNULL(v.AcceptedQty, 0)) AS Acc,
       ISNULL(MAX(l.GodownName), ISNULL(MAX(p.GodownName), @def)) AS Godown
FROM Vw_StoreInwards v WITH (NOLOCK)
LEFT JOIN MRNLineGodown l WITH (NOLOCK) ON l.SrNo = v.SrNo AND l.ItemCode = v.ItemCode AND l.IndentSubCode = v.IndentSubCode
LEFT JOIN StoreInwardsPayment p WITH (NOLOCK) ON p.SrNo = v.SrNo
WHERE v.SrNo = @sr
GROUP BY v.ItemCode";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            cmd.Parameters.Add("@def", SqlDbType.VarChar, 100).Value = MrnGodownStock.StoreBook;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var code = r.GetString(0).Trim();
                var godown = r.GetString(2).Trim();
                if (!godown.Equals(RollGodown, StringComparison.OrdinalIgnoreCase))
                    continue;
                var loomType = LoomTypeForItem(code);
                if (loomType.Length == 0)
                    continue;
                var acc = Convert.ToDecimal(r.GetValue(1));
                var saved = await RollKgSavedAsync(connection, sr, code, loomType, ct);
                summary.Lines.Add(new MrnRollMaterialLineStatus
                {
                    ItemCode = code,
                    LoomType = loomType,
                    AcceptedKg = acc,
                    RollKgSaved = saved,
                    IsInternalVendor = internalVendor,
                });
            }
        }

        return summary;
    }

    public async Task<IReadOnlyList<MrnInternalRollRow>> ListInternalDespatchRollsAsync(
        string companyName,
        string billNo,
        string itemCode,
        string loomType,
        CancellationToken ct = default)
    {
        var co = (companyName ?? "").Trim();
        var inv = (billNo ?? "").Trim();
        var code = (itemCode ?? "").Trim();
        var lt = NormalizeLoomType(loomType);
        if (co.Length == 0 || inv.Length == 0 || code.Length == 0)
            throw new ArgumentException("Company, bill number, and item code are required.");

        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT transid, RollNO, NetWt, Quality, Invno
FROM vw_Prod_OutsideRollInternal WITH (NOLOCK)
WHERE RTRIM(ReceivingCompany) = RTRIM(@co) AND RTRIM(Invno) = RTRIM(@inv)
  AND FGItemCode = @ic AND LoomType = @lt";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = co;
        cmd.Parameters.Add("@inv", SqlDbType.VarChar, 80).Value = inv;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
        cmd.Parameters.Add("@lt", SqlDbType.VarChar, 20).Value = lt;

        var rows = new List<MrnInternalRollRow>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(new MrnInternalRollRow
            {
                TransId = r.GetInt32(0),
                RollNo = r.GetString(1).Trim(),
                NetWt = r.IsDBNull(2) ? 0 : Convert.ToDecimal(r.GetValue(2)),
                Quality = r.IsDBNull(3) ? "" : r.GetString(3).Trim(),
                InvNo = r.IsDBNull(4) ? "" : r.GetString(4).Trim(),
            });
        }
        return rows;
    }

    public async Task<(bool Ok, string Message)> SaveInternalDespatchRollsAsync(
        string srNo,
        MrnRollMaterialDespatchSaveRequest request,
        CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        var code = (request.ItemCode ?? "").Trim();
        var lt = NormalizeLoomType(request.LoomType);
        if (!request.ConfirmWrite)
            return (false, "Set confirmWrite to post roll cards.");
        if (sr.Length == 0 || code.Length == 0 || request.TransIds.Count == 0)
            return (false, "MRN, item code, and at least one roll are required.");

        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(ct);

        var summary = await GetSummaryAsync(sr, ct);
        if (summary == null)
            return (false, "MRN not found.");
        var line = summary.Lines.FirstOrDefault(l => l.ItemCode.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (line == null)
            return (false, "This MRN has no Roll Material line for that item.");
        if (!summary.IsInternalVendor)
            return (false, "Internal despatch rolls apply only to internal vendors. Use ERP for outside roll entry.");

        string company = "", party = "";
        var billDate = DateTime.Today;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"SELECT TOP 1 CompanyName, PartyName, sysdate FROM Vw_StoreInwards WHERE SrNo = @sr";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                company = r.GetString(0).Trim();
                party = r.GetString(1).Trim();
                if (!r.IsDBNull(2))
                    billDate = Convert.ToDateTime(r.GetValue(2)).Date;
            }
        }
        var rolls = (await ListInternalDespatchRollsAsync(company, summary.BillNo, code, lt, ct)).ToList();
        var selected = rolls.Where(x => request.TransIds.Contains(x.TransId)).ToList();
        if (selected.Count == 0)
            return (false, "No matching despatch rolls for those trans ids.");
        var tickKg = selected.Sum(x => x.NetWt);
        if (Math.Abs(tickKg - line.AcceptedKg) > 0.05m)
            return (false, $"Ticked kg ({tickKg}) must match MRN accepted kg ({line.AcceptedKg}) within 0.05.");

        var user = string.IsNullOrWhiteSpace(request.UserName) ? "PO.Portal" : request.UserName!.Trim();
        var table = lt == "NeedleLoom" ? "MISNeedleOutsideRollEntry" : "MISOutsideRollEntry";
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT COUNT(*) FROM {table} WITH (NOLOCK) WHERE StoreInwardNo = @sr AND FGITEMCODE = @ic";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
            var existing = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            if (existing > 0)
                return (false, "Rolls are already saved for this MRN and item.");
        }

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            foreach (var roll in selected)
            {
                await using var freeze = connection.CreateCommand();
                freeze.Transaction = tx;
                freeze.CommandText = "UPDATE MISRollforDespatch SET isFreeze = 'true' WHERE transid = @id";
                freeze.Parameters.Add("@id", SqlDbType.Int).Value = roll.TransId;
                await freeze.ExecuteNonQueryAsync(ct);

                await InsertRollMoveAsync(connection, tx, company, roll.RollNo, code, lt, roll.NetWt, user, billDate, ct);
                // Note: full MISOutsideRollEntry card insert still runs in ERP for outside parties; internal freeze + Prod_RMD matches SaveCards move step.
            }
            await tx.CommitAsync(ct);
            return (true, $"Saved {selected.Count} roll(s) onto Roll Material Godown.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return (false, ex.Message);
        }
    }

    private static async Task InsertRollMoveAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string rollNo,
        string fgItemCode,
        string loomType,
        decimal netWt,
        string user,
        DateTime billDate,
        CancellationToken ct)
    {
        await using var ins = connection.CreateCommand();
        ins.Transaction = tx;
        ins.CommandText = @"
INSERT INTO Prod_RMD_InOut (vCompanyName, iQty, vFromGodown, vToGodown, vItemCode, vItemName, dSysdate,
    iActualGSM, iMeter, vUserName, vType, vStatus, fPendingQty, dModifyDate, FGITEMCODE)
VALUES (@co, @qty, '', @wh, @roll, '', @dt, 0, 0, @user, @lt, 'Approved', @qty, @dt, @fg)";
        ins.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        ins.Parameters.Add("@qty", SqlDbType.Float).Value = (double)netWt;
        ins.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = RollGodown;
        ins.Parameters.Add("@roll", SqlDbType.VarChar, 80).Value = rollNo;
        ins.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
        ins.Parameters.Add("@lt", SqlDbType.VarChar, 20).Value = loomType;
        ins.Parameters.Add("@fg", SqlDbType.VarChar, 50).Value = fgItemCode;
        ins.Parameters.Add("@dt", SqlDbType.DateTime).Value = billDate.Date;
        await ins.ExecuteNonQueryAsync(ct);
    }

    private static async Task<decimal> RollKgSavedAsync(SqlConnection connection, string srNo, string itemCode, string loomType, CancellationToken ct)
    {
        var table = loomType == "NeedleLoom" ? "MISNeedleOutsideRollEntry" : "MISOutsideRollEntry";
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SELECT ISNULL(SUM(NetWt), 0) FROM {table} WITH (NOLOCK) WHERE StoreInwardNo = @sr AND FGITEMCODE = @ic";
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = srNo;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        var o = await cmd.ExecuteScalarAsync(ct);
        return o == null || o == DBNull.Value ? 0 : Convert.ToDecimal(o);
    }

    private static async Task<bool> IsInternalVendorAsync(SqlConnection connection, string party, CancellationToken ct)
    {
        if (party.Trim().Length == 0)
            return false;
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM InternalVendor WITH (NOLOCK) WHERE FirmName = @p";
        cmd.Parameters.Add("@p", SqlDbType.VarChar, 200).Value = party.Trim();
        var c = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return c > 0;
    }

    private static string LoomTypeForItem(string itemCode)
    {
        if (LoomFabricCodes.Any(c => c.Equals(itemCode, StringComparison.OrdinalIgnoreCase)))
            return "Loom";
        if (NeedleFabricCodes.Any(c => c.Equals(itemCode, StringComparison.OrdinalIgnoreCase)))
            return "NeedleLoom";
        return "";
    }

    private static string NormalizeLoomType(string? loomType)
    {
        var t = (loomType ?? "Loom").Trim();
        if (t.Equals("Needleloom", StringComparison.OrdinalIgnoreCase) || t.Equals("Needle Loom", StringComparison.OrdinalIgnoreCase))
            return "NeedleLoom";
        return t.Equals("NeedleLoom", StringComparison.OrdinalIgnoreCase) ? "NeedleLoom" : "Loom";
    }
}