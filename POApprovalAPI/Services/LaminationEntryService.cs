using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// FrmMISLaminationEntry_New. Consumes the unlaminated roll and produces the laminated item.
/// The stock report reads this only when HodApprove is Approved.
/// </summary>
public class LaminationEntryService
{
    private readonly DatabaseService _database;
    private readonly PlantProductionService _plant;

    public LaminationEntryService(DatabaseService database, PlantProductionService plant)
    {
        _database = database;
        _plant = plant;
    }

    public Task<object> RollsAsync(string company, DateTime onDate, CancellationToken ct)
        => _plant.GetLaminationRollsAsync(company, onDate, ct);

    public async Task<object> SaveGridAsync(LaminationSaveRequest request, CancellationToken ct)
    {
        var company = (request.Company ?? "").Trim();
        var rolls = request.Rolls.Where(r => r.SourceNet > 0 || r.LamGross > 0 || r.LamTare > 0).ToList();
        if (company.Length == 0) throw new ArgumentException("Choose a company.");
        if (rolls.Count == 0) throw new ArgumentException("Tick at least one roll.");
        request.Company = company;
        request.Rolls = rolls;

        foreach (var roll in rolls)
        {
            if (string.IsNullOrWhiteSpace(roll.UlCode) || string.IsNullOrWhiteSpace(roll.LamCode))
                throw new ArgumentException("Pls fill Item Code for Roll No :" + roll.SourceRoll);
            if (string.IsNullOrWhiteSpace(roll.LamRoll))
                throw new ArgumentException("Pls fill data properly one of the field is blank");
            var lamNet = roll.LamGross - roll.LamTare;
            if (lamNet <= 0)
                throw new ArgumentException("Pls fill data properly one of the field is blank");
            if (roll.SourceNet > lamNet)
                throw new ArgumentException("Laminated Net Wt should not be Less than for U/L Roll No's Netwt : " + roll.SourceRoll);
        }

        foreach (var group in rolls.GroupBy(r => r.SourceRoll.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var nets = group.Select(r => r.SourceNet).ToList();
            if (nets.Count > 1 && nets.Distinct().Count() != nets.Count)
                throw new ArgumentException("Net Wt should not be same for U/L Roll No : " + group.Key);
            var original = group.Max(r => r.OriginalNet);
            if (original > 0 && Math.Round(nets.Sum(), 2) != Math.Round(original, 2))
                throw new ArgumentException("UL Fabric Netwt is not matached with Actual Unlaminted Roll netwt");
        }

        await using var connection = _database.CreateConnection();
        var yesterday = request.EntryDate.Date.AddDays(-1);
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT COUNT(*) FROM tapePlantConsumption WITH (NOLOCK)
WHERE PlantName = 'Lamination' AND companyname = @c AND sysDate >= @d AND sysDate < DATEADD(day, 1, @d)";
            cmd.Parameters.Add("@c", SqlDbType.VarChar, 200).Value = company;
            cmd.Parameters.Add("@d", SqlDbType.Date).Value = yesterday;
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            if (count == 0)
                throw new ArgumentException("You can't do entry because You have not done Consumption entry for :" + yesterday.ToString("yyyy-MM-dd"));
        }

        foreach (var roll in rolls)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM vw_RollNo WITH (NOLOCK) WHERE ROLLNO = @r AND companyname = @c";
            cmd.Parameters.Add("@r", SqlDbType.VarChar, 200).Value = roll.SourceRoll.Trim();
            cmd.Parameters.Add("@c", SqlDbType.VarChar, 200).Value = company;
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            if (count == 0)
                throw new ArgumentException("Roll No :" + roll.SourceRoll + " is not available.");
        }

        var saved = await _plant.SaveLaminationAsync(request, ct);
        return saved;
    }

    public async Task<(bool Ok, string Message)> SaveAsync(LaminationEntryRequest request, CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var fromItem = (request.UnlaminatedItem ?? "").Trim();
        var toItem = (request.LaminatedItem ?? "").Trim();
        var fromRoll = (request.UnlaminatedRoll ?? "").Trim();
        var toRoll = (request.LaminatedRoll ?? "").Trim();
        var fromKg = request.UnlaminatedKg;
        var toKg = request.LaminatedKg;
        var when = (request.EntryDate ?? DateTime.Today).Date;
        if (company.Length == 0 || fromItem.Length == 0 || toItem.Length == 0 || fromRoll.Length == 0 || toRoll.Length == 0)
            return (false, "Company, both items, and both roll numbers are required.");
        if (fromKg <= 0 || toKg <= 0)
            return (false, "Both weights must be greater than zero.");
        if (fromItem.Length > 10 || toItem.Length > 10)
            return (false, "Lamination item codes must be 10 characters or less.");

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO MISLaminationEntry
    (RollNo, URollNo, UNetWt, NetWt, Companyname, Sysdate, shift, Username, Category, HodApprove, FGItemCode, FGLAMCODE)
VALUES
    (@roll, @uroll, @ukg, @kg, @co, @dt, @shift, @user, @cat, 'Approved', @fromItem, @toItem)";
                cmd.Parameters.Add("@roll", SqlDbType.VarChar, 200).Value = toRoll;
                cmd.Parameters.Add("@uroll", SqlDbType.VarChar, 200).Value = fromRoll;
                cmd.Parameters.Add("@ukg", SqlDbType.Float).Value = fromKg;
                cmd.Parameters.Add("@kg", SqlDbType.Float).Value = toKg;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 200).Value = company;
                cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
                cmd.Parameters.Add("@shift", SqlDbType.VarChar, 10).Value = string.IsNullOrWhiteSpace(request.Shift) ? "A" : request.Shift.Trim();
                cmd.Parameters.Add("@user", SqlDbType.VarChar, 100).Value = string.IsNullOrWhiteSpace(request.UserName) ? "tester" : request.UserName.Trim();
                cmd.Parameters.Add("@cat", SqlDbType.VarChar, 10).Value = string.IsNullOrWhiteSpace(request.Category) ? "LAM" : request.Category.Trim();
                cmd.Parameters.Add("@fromItem", SqlDbType.VarChar, 10).Value = fromItem;
                cmd.Parameters.Add("@toItem", SqlDbType.VarChar, 10).Value = toItem;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await MrnGodownStock.ApplyStockDeltaAsync(connection, tx, company, fromItem, "KG", request.FromGodown ?? "Loom Godown", -fromKg, ct);
            await MrnGodownStock.ApplyStockDeltaAsync(connection, tx, company, toItem, "KG", request.ToGodown ?? "Roll Material Godown", toKg, ct);
            await tx.CommitAsync(ct);
            return (true, $"Lamination saved. {fromKg} kg of {fromItem} consumed and {toKg} kg of {toItem} produced.");
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }
}

public class LaminationEntryRequest
{
    public string? CompanyName { get; set; }
    public DateTime? EntryDate { get; set; }
    public string? Shift { get; set; }
    public string? Category { get; set; }
    public string? UnlaminatedItem { get; set; }
    public string? UnlaminatedRoll { get; set; }
    public double UnlaminatedKg { get; set; }
    public string? LaminatedItem { get; set; }
    public string? LaminatedRoll { get; set; }
    public double LaminatedKg { get; set; }
    public string? FromGodown { get; set; }
    public string? ToGodown { get; set; }
    public string? UserName { get; set; }
}
