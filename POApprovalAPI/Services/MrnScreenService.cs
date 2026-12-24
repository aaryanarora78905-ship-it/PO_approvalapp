using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// Lists that fill the cancel, bill-date, request, and send-to-HO MRN screens.
/// </summary>
public class MrnScreenService
{
    private readonly DatabaseService _database;

    public MrnScreenService(DatabaseService database) => _database = database;

    public async Task<List<string>> YearsAsync(CancellationToken ct = default)
    {
        var years = new List<string>();
        await using var connection = _database.CreateConnection();
        await TryListAsync(connection, "SELECT Yr FROM yearMaster WITH (NOLOCK) ORDER BY Yr DESC", years, ct);
        if (years.Count == 0)
            await TryListAsync(connection, "SELECT DISTINCT Yr FROM storeinwardspayment WITH (NOLOCK) WHERE ISNULL(Yr,'')<>'' ORDER BY Yr DESC", years, ct);
        return years;
    }

    public async Task<MrnCancelScreen> CancelScreenAsync(
        string companyName, string? year, string? reportType, string? category, string? subCategory, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");

        var screen = new MrnCancelScreen
        {
            Years = await YearsAsync(ct),
            ReportTypes = ["GENERAL", "RAW MATERIAL", "JOB IN", "JOB OUT", "OTHER"],
        };

        await using var connection = _database.CreateConnection();
        await TryListAsync(connection, "SELECT DISTINCT category FROM categorymaster WITH (NOLOCK) WHERE ISNULL(category,'')<>'' ORDER BY category", screen.Categories, ct);

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT DISTINCT category, subcategory FROM categorymaster WITH (NOLOCK) WHERE ISNULL(subcategory,'')<>''";
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                screen.SubCategories.Add(new MrnSubCategoryOption
                {
                    Category = r.IsDBNull(0) ? "" : r.GetString(0).Trim(),
                    SubCategory = r.IsDBNull(1) ? "" : r.GetString(1).Trim(),
                });
            }
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT p.SrNo, ISNULL(p.MRNo,''), ISNULL(p.PartyName,''), ISNULL(p.Yr,''), ISNULL(p.Category,''),
       ISNULL(p.SubCategory,''), ISNULL(p.ReportType,''), ISNULL(r.status,'')
FROM storeinwardspayment p WITH (NOLOCK)
LEFT JOIN MRNCancellationRequest r WITH (NOLOCK)
  ON r.StoreinwardNo = p.SrNo AND r.CompanyName = p.CompanyName
WHERE p.CompanyName = @co
  AND ISNULL(p.Cancel,'') <> 'Cancelled'
  AND (@yr = '' OR ISNULL(p.Yr,'') = @yr)
  AND (@cat = '' OR ISNULL(p.Category,'') = @cat)
  AND (@sub = '' OR ISNULL(p.SubCategory,'') = @sub)
  AND (@rpt = '' OR ISNULL(p.ReportType,'') = @rpt OR @rpt IN ('GENERAL','RAW MATERIAL','JOB IN','JOB OUT','OTHER'))
ORDER BY p.SrNo DESC";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@yr", SqlDbType.VarChar, 20).Value = (year ?? "").Trim();
            cmd.Parameters.Add("@cat", SqlDbType.VarChar, 50).Value = (category ?? "").Trim();
            cmd.Parameters.Add("@sub", SqlDbType.VarChar, 50).Value = (subCategory ?? "").Trim();
            cmd.Parameters.Add("@rpt", SqlDbType.VarChar, 50).Value = (reportType ?? "").Trim();
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var row = new MrnCancelInwardOption
                {
                    SrNo = r.GetString(0).Trim(),
                    MrNo = r.GetString(1).Trim(),
                    PartyName = r.GetString(2).Trim(),
                    Year = r.GetString(3).Trim(),
                    Category = r.GetString(4).Trim(),
                    SubCategory = r.GetString(5).Trim(),
                    ReportType = r.GetString(6).Trim(),
                    RequestStatus = r.GetString(7).Trim(),
                };
                screen.Inwards.Add(row);
                if (row.MrNo.Length > 0 && !screen.MrNos.Contains(row.MrNo))
                    screen.MrNos.Add(row.MrNo);
            }
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT SrNo, ISNULL(PartyName,''), ISNULL(MRNo,'')
FROM storeinwardspayment WITH (NOLOCK)
WHERE CompanyName = @co AND Cancel = 'Cancelled'
ORDER BY SrNo DESC";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                screen.Cancelled.Add(new MrnCancelledRow
                {
                    SrNo = r.GetString(0).Trim(),
                    PartyName = r.GetString(1).Trim(),
                    MrNo = r.GetString(2).Trim(),
                });
            }
        }

        return screen;
    }

    public async Task<MrnScreenDetail?> DetailAsync(string srNo, string companyName, CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        var company = (companyName ?? "").Trim();
        if (sr.Length == 0 || company.Length == 0)
            throw new ArgumentException("Inward number and company are required.");

        await using var connection = _database.CreateConnection();
        MrnScreenDetail? detail = null;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT TOP 1 p.SrNo, p.CompanyName, ISNULL(p.PartyName,''), ISNULL(p.MRNo,''), ISNULL(p.BillNo,''), ISNULL(p.ChallanNo,''),
       ISNULL(p.Yr,''), ISNULL(p.Category,''), ISNULL(p.SubCategory,''), ISNULL(p.ReportType,''), ISNULL(p.GodownName,''),
       ISNULL(p.Cancel,''), p.BillDate, p.ChallanDate, p.sysdate, ISNULL(r.status,'')
FROM storeinwardspayment p WITH (NOLOCK)
LEFT JOIN MRNCancellationRequest r WITH (NOLOCK)
  ON r.StoreinwardNo = p.SrNo AND r.CompanyName = p.CompanyName
WHERE p.SrNo = @sr AND p.CompanyName = @co";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return null;
            detail = new MrnScreenDetail
            {
                SrNo = r.GetString(0).Trim(),
                CompanyName = r.GetString(1).Trim(),
                PartyName = r.GetString(2).Trim(),
                MrNo = r.GetString(3).Trim(),
                BillNo = r.GetString(4).Trim(),
                ChallanNo = r.GetString(5).Trim(),
                Year = r.GetString(6).Trim(),
                Category = r.GetString(7).Trim(),
                SubCategory = r.GetString(8).Trim(),
                ReportType = r.GetString(9).Trim(),
                GodownName = r.GetString(10).Trim(),
                Cancel = r.GetString(11).Trim(),
                BillDate = r.IsDBNull(12) ? null : r.GetDateTime(12),
                ChallanDate = r.IsDBNull(13) ? null : r.GetDateTime(13),
                SysDate = r.IsDBNull(14) ? null : r.GetDateTime(14),
                RequestStatus = r.GetString(15).Trim(),
            };
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT s.ItemCode, ISNULL(s.ItemName,''), ISNULL(s.Unit,''), ISNULL(s.AcceptedQty,0), ISNULL(s.PONo,''),
       ISNULL(g.GodownName, '')
FROM storeinwards s WITH (NOLOCK)
LEFT JOIN MRNLineGodown g WITH (NOLOCK)
  ON g.SrNo = s.SrNo AND g.ItemCode = s.ItemCode
WHERE s.SrNo = @sr AND s.companyname = @co
ORDER BY s.ItemCode";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            try
            {
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var po = r.GetString(4).Trim();
                    detail.Lines.Add(new MrnScreenLine
                    {
                        ItemCode = r.GetString(0).Trim(),
                        ItemName = r.GetString(1).Trim(),
                        Unit = r.GetString(2).Trim(),
                        AcceptedQty = Convert.ToDouble(r.GetValue(3)),
                        PoNo = po,
                        GodownName = r.GetString(5).Trim(),
                    });
                    if (po.Length > 0 && po != "No PO" && !detail.PoNos.Contains(po))
                        detail.PoNos.Add(po);
                }
            }
            catch (SqlException)
            {
                await using var fallback = connection.CreateCommand();
                fallback.CommandText = @"
SELECT ItemCode, ISNULL(ItemName,''), ISNULL(Unit,''), ISNULL(AcceptedQty,0), ISNULL(PONo,'')
FROM storeinwards WITH (NOLOCK)
WHERE SrNo = @sr AND companyname = @co
ORDER BY ItemCode";
                fallback.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                fallback.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await using var r = await fallback.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var po = r.GetString(4).Trim();
                    detail.Lines.Add(new MrnScreenLine
                    {
                        ItemCode = r.GetString(0).Trim(),
                        ItemName = r.GetString(1).Trim(),
                        Unit = r.GetString(2).Trim(),
                        AcceptedQty = Convert.ToDouble(r.GetValue(3)),
                        PoNo = po,
                    });
                    if (po.Length > 0 && po != "No PO" && !detail.PoNos.Contains(po))
                        detail.PoNos.Add(po);
                }
            }
        }

        return detail;
    }

    public async Task<MrnBillDateList> BillDateListAsync(string companyName, string? year, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");
        var list = new MrnBillDateList { Years = await YearsAsync(ct) };
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT SrNo, ISNULL(MRNo,''), BillDate, ChallanDate
FROM storeinwardspayment WITH (NOLOCK)
WHERE CompanyName = @co AND (@yr = '' OR ISNULL(Yr,'') = @yr)
ORDER BY SrNo DESC";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@yr", SqlDbType.VarChar, 20).Value = (year ?? "").Trim();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Rows.Add(new MrnBillDateOption
            {
                SrNo = r.GetString(0).Trim(),
                MrNo = r.GetString(1).Trim(),
                BillDate = r.IsDBNull(2) ? null : r.GetDateTime(2),
                ChallanDate = r.IsDBNull(3) ? null : r.GetDateTime(3),
            });
        }
        return list;
    }

    public async Task<List<MrnRequestRow>> CancellationRequestsAsync(string companyName, CancellationToken ct = default)
        => await RequestsAsync("MRNCancellationRequest", "ReasonforCancellation", null, companyName, ct);

    public async Task<List<MrnRequestRow>> ModificationRequestsAsync(string companyName, CancellationToken ct = default)
        => await RequestsAsync("MRNModificationRequest", "ReasonforModification", "ThingstobeModified", companyName, ct);

    public async Task<MrnPostResult> SaveCancellationRequestAsync(MrnRequestSave request, CancellationToken ct = default)
        => await SaveRequestAsync("MRNCancellationRequest", "ReasonforCancellation", null, request, ct);

    public async Task<MrnPostResult> SaveModificationRequestAsync(MrnRequestSave request, CancellationToken ct = default)
        => await SaveRequestAsync("MRNModificationRequest", "ReasonforModification", "ThingstobeModified", request, ct);

    public async Task<MrnPostResult> UpdateCancellationRequestAsync(MrnRequestSave request, CancellationToken ct = default)
        => await UpdateRequestAsync("MRNCancellationRequest", "ReasonforCancellation", null, request, ct);

    public async Task<MrnPostResult> UpdateModificationRequestAsync(MrnRequestSave request, CancellationToken ct = default)
        => await UpdateRequestAsync("MRNModificationRequest", "ReasonforModification", "ThingstobeModified", request, ct);

    public async Task<MrnPostResult> DeleteCancellationRequestAsync(int srNo, string companyName, CancellationToken ct = default)
        => await DeleteRequestAsync("MRNCancellationRequest", srNo, companyName, ct);

    public async Task<MrnPostResult> DeleteModificationRequestAsync(int srNo, string companyName, CancellationToken ct = default)
        => await DeleteRequestAsync("MRNModificationRequest", srNo, companyName, ct);

    public async Task<List<MrnSendHoRow>> SendHoAsync(string companyName, string? reportType, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");
        var rows = new List<MrnSendHoRow>();
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT SrNo, ISNULL(MRNo,''), CONVERT(varchar(10), sysdate, 23), ISNULL(PartyName,''), ISNULL(BillNo,''),
       ISNULL(BillAMount,0), ISNULL(SendTo,''), ISNULL(ExpenseHead,''), CONVERT(varchar(10), CourierDate, 23)
FROM storeinwardspayment WITH (NOLOCK)
WHERE CompanyName = @co
  AND (@rpt = '' OR ISNULL(ReportType,'') = @rpt
       OR @rpt IN ('General','Raw Material','JOB IN','JOB OUT','OTHER','GENERAL','RAW MATERIAL'))
  AND (@from IS NULL OR sysdate >= @from)
  AND (@to IS NULL OR sysdate < DATEADD(day, 1, @to))
ORDER BY sysdate, SrNo";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@rpt", SqlDbType.VarChar, 50).Value = (reportType ?? "").Trim();
        cmd.Parameters.Add("@from", SqlDbType.DateTime).Value = (object?)from?.Date ?? DBNull.Value;
        cmd.Parameters.Add("@to", SqlDbType.DateTime).Value = (object?)to?.Date ?? DBNull.Value;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(new MrnSendHoRow
            {
                SrNo = r.GetString(0).Trim(),
                MrNo = r.GetString(1).Trim(),
                Date = r.GetString(2).Trim(),
                PartyName = r.GetString(3).Trim(),
                BillNo = r.GetString(4).Trim(),
                BillAmount = Convert.ToDouble(r.GetValue(5)),
                SendTo = r.GetString(6).Trim(),
                AccountHead = r.GetString(7).Trim(),
                CourierDate = r.IsDBNull(8) ? "" : r.GetString(8).Trim(),
            });
        }
        return rows;
    }

    public async Task<MrnPostResult> SaveSendHoAsync(MrnSendHoSave request, CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        if (company.Length == 0)
            return new MrnPostResult { Success = false, Message = "Company is required." };
        await using var connection = _database.CreateConnection();
        foreach (var row in request.Rows)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
UPDATE storeinwardspayment
SET SendTo = @s, ExpenseHead = @h, CourierDate = COALESCE(@c, CourierDate)
WHERE SrNo = @sr AND CompanyName = @co";
            cmd.Parameters.Add("@s", SqlDbType.VarChar, 50).Value = (row.SendTo ?? "").Trim();
            cmd.Parameters.Add("@h", SqlDbType.VarChar, 150).Value = (row.AccountHead ?? "").Trim();
            cmd.Parameters.Add("@c", SqlDbType.DateTime).Value = request.CourierDate.HasValue ? request.CourierDate.Value.Date : DBNull.Value;
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = (row.SrNo ?? "").Trim();
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return new MrnPostResult { Success = true, Message = "Send MRN to HO saved." };
    }

    private async Task<List<MrnRequestRow>> RequestsAsync(string table, string reasonCol, string? thingsCol, string companyName, CancellationToken ct)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");
        var rows = new List<MrnRequestRow>();
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        var things = thingsCol == null ? "''" : "ISNULL(" + thingsCol + ",'')";
        var hodTable = table == "MRNCancellationRequest" ? "MRNCancelationHODApproval" : "MRNModificationHODApproval";
        var hoTable = table == "MRNCancellationRequest" ? "MRNCancelationHOApproval" : "MRNModificationHOApproval";
        cmd.CommandText = $@"
SELECT SrNo, ISNULL(CompanyName,''), RequestDate, ISNULL(ReportType,''), ISNULL(MRNNo,''), ISNULL(StoreinwardNo,''),
       ISNULL({reasonCol},''), {things}, ISNULL(LoginName,''), ISNULL(status,''),
       ISNULL((SELECT STUFF((SELECT ', ' + ApprovalName + '-' + Status FROM {hodTable} A WHERE A.SINo = StoreinwardNo FOR XML PATH('')), 1, 2, '')), ''),
       ISNULL((SELECT STUFF((SELECT ', ' + ApprovalName + '-' + Status FROM {hoTable} A WHERE A.SINo = StoreinwardNo FOR XML PATH('')), 1, 2, '')), '')
FROM {table} WITH (NOLOCK)
WHERE CompanyName = @co
ORDER BY SrNo DESC";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(new MrnRequestRow
            {
                SrNo = Convert.ToInt32(r.GetValue(0)),
                CompanyName = r.GetString(1).Trim(),
                RequestDate = r.IsDBNull(2) ? null : r.GetDateTime(2),
                ReportType = r.GetString(3).Trim(),
                MrNo = r.GetString(4).Trim(),
                StoreInwardNo = r.GetString(5).Trim(),
                Reason = r.GetString(6).Trim(),
                ThingsToModify = r.GetString(7).Trim(),
                LoginName = r.GetString(8).Trim(),
                Status = r.GetString(9).Trim(),
                HodApproval = r.GetString(10).Trim(),
                HoApproval = r.GetString(11).Trim(),
            });
        }
        return rows;
    }

    private async Task<MrnPostResult> SaveRequestAsync(string table, string reasonCol, string? thingsCol, MrnRequestSave request, CancellationToken ct)
    {
        var company = (request.CompanyName ?? "").Trim();
        var inward = (request.StoreInwardNo ?? "").Trim();
        var reason = (request.Reason ?? "").Trim();
        if (company.Length == 0 || inward.Length == 0 || reason.Length == 0)
            return new MrnPostResult { Success = false, Message = "Company, store inward number, and reason are required." };

        await using var connection = _database.CreateConnection();
        int next = 1;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT ISNULL(MAX(SrNo), 0) + 1 FROM {table}";
            next = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        }

        await using (var cmd = connection.CreateCommand())
        {
            if (thingsCol == null)
            {
                cmd.CommandText = $@"
INSERT INTO {table} (CompanyName, RequestDate, ReportType, MRNNo, StoreinwardNo, {reasonCol}, LoginName, SrNo, status)
VALUES (@co, @dt, @rpt, @mr, @sr, @reason, @user, @id, 'Pending')";
            }
            else
            {
                cmd.CommandText = $@"
INSERT INTO {table} (CompanyName, RequestDate, ReportType, MRNNo, StoreinwardNo, {reasonCol}, {thingsCol}, LoginName, SrNo, status)
VALUES (@co, @dt, @rpt, @mr, @sr, @reason, @things, @user, @id, 'Pending')";
                cmd.Parameters.Add("@things", SqlDbType.VarChar, 500).Value = (request.ThingsToModify ?? "").Trim();
            }
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = (request.RequestDate ?? DateTime.Today).Date;
            cmd.Parameters.Add("@rpt", SqlDbType.VarChar, 50).Value = (request.ReportType ?? "").Trim();
            cmd.Parameters.Add("@mr", SqlDbType.VarChar, 50).Value = (request.MrNo ?? "").Trim();
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = inward;
            cmd.Parameters.Add("@reason", SqlDbType.VarChar, 500).Value = reason;
            cmd.Parameters.Add("@user", SqlDbType.VarChar, 80).Value = string.IsNullOrWhiteSpace(request.UserName) ? "tester" : request.UserName.Trim();
            cmd.Parameters.Add("@id", SqlDbType.Int).Value = next;
            await cmd.ExecuteNonQueryAsync(ct);
        }

        return new MrnPostResult { Success = true, SrNo = inward, Message = "Request " + next + " saved as Pending." };
    }

    private async Task<MrnPostResult> UpdateRequestAsync(string table, string reasonCol, string? thingsCol, MrnRequestSave request, CancellationToken ct)
    {
        var company = (request.CompanyName ?? "").Trim();
        var reason = (request.Reason ?? "").Trim();
        if (request.SrNo <= 0 || company.Length == 0 || reason.Length == 0)
            return new MrnPostResult { Success = false, Message = "Request number, company, and reason are required." };

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        if (thingsCol == null)
        {
            cmd.CommandText = $@"
UPDATE {table}
SET RequestDate = @dt, ReportType = @rpt, MRNNo = @mr, StoreinwardNo = @sr, {reasonCol} = @reason
WHERE SrNo = @id AND CompanyName = @co AND ISNULL(status,'') = 'Pending'";
        }
        else
        {
            cmd.CommandText = $@"
UPDATE {table}
SET RequestDate = @dt, ReportType = @rpt, MRNNo = @mr, StoreinwardNo = @sr, {reasonCol} = @reason, {thingsCol} = @things
WHERE SrNo = @id AND CompanyName = @co AND ISNULL(status,'') = 'Pending'";
            cmd.Parameters.Add("@things", SqlDbType.VarChar, 500).Value = (request.ThingsToModify ?? "").Trim();
        }
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = (request.RequestDate ?? DateTime.Today).Date;
        cmd.Parameters.Add("@rpt", SqlDbType.VarChar, 50).Value = (request.ReportType ?? "").Trim();
        cmd.Parameters.Add("@mr", SqlDbType.VarChar, 50).Value = (request.MrNo ?? "").Trim();
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = (request.StoreInwardNo ?? "").Trim();
        cmd.Parameters.Add("@reason", SqlDbType.VarChar, 500).Value = reason;
        cmd.Parameters.Add("@id", SqlDbType.Int).Value = request.SrNo;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var updated = await cmd.ExecuteNonQueryAsync(ct);
        if (updated == 0)
            return new MrnPostResult { Success = false, Message = "Only a Pending request can be updated." };
        return new MrnPostResult { Success = true, Message = "Request " + request.SrNo + " updated." };
    }

    private async Task<MrnPostResult> DeleteRequestAsync(string table, int srNo, string companyName, CancellationToken ct)
    {
        var company = (companyName ?? "").Trim();
        if (srNo <= 0 || company.Length == 0)
            return new MrnPostResult { Success = false, Message = "Request number and company are required." };

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"DELETE FROM {table} WHERE SrNo = @id AND CompanyName = @co AND ISNULL(status,'') = 'Pending'";
        cmd.Parameters.Add("@id", SqlDbType.Int).Value = srNo;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var deleted = await cmd.ExecuteNonQueryAsync(ct);
        if (deleted == 0)
            return new MrnPostResult { Success = false, Message = "Only a Pending request can be deleted." };
        return new MrnPostResult { Success = true, Message = "Request " + srNo + " deleted." };
    }

    private static async Task TryListAsync(SqlConnection connection, string sql, List<string> target, CancellationToken ct)
    {
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var value = r.IsDBNull(0) ? "" : Convert.ToString(r.GetValue(0))?.Trim() ?? "";
                if (value.Length > 0) target.Add(value);
            }
        }
        catch
        {
            // Optional master tables stay empty when the database has none.
        }
    }
}
