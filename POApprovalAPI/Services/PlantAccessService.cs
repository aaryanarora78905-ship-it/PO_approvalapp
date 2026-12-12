using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace POApprovalAPI.Services;

/// <summary>
/// Portal plant-module access mapped to the same ERP rights the production menu uses.
///
/// Mapping (ERPMenu FrmMenu + frmDisplay UpdateRightsNewAlgorithm):
///   Loom Entry (FrmMISLOOMProductionEntryNew)     → LoginRights.CrLoomEntry / access_name CrLoomEntry
///   Cutting Entry (FrmCuttingEntry)               → LoginRights.DisRoll / access_name DisRoll
///   Plant Consumption (FrmConsumptionMaster etc.) → LoginRights.CrPlantConsumption / CrPlantConsumption
///   View-all units / warehouses (IsProductionadmin)→ LoginRights.isproductionadmin / isproductionadmin
///
/// Primary source: loginentry.dbo.LoginRights columns (what FrmRightsAllocation still writes).
/// Secondary: loginentry erp_security_* tables (what ERPACCESS.GetPermission reads) — any company,
/// matching ACCESS_TYPE.DISPLAY on the named right.
/// Optional allow-list LoomReport:ViewAllUsers still grants canViewAllUnits (Prakash).
/// </summary>
public class PlantAccessService
{
    private readonly DatabaseService _db;
    private readonly IConfiguration _config;

    public PlantAccessService(DatabaseService db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<PlantAccessDto> ResolveAsync(string? username, CancellationToken ct = default)
    {
        var user = (username ?? "").Trim();
        if (user.Length == 0)
        {
            return new PlantAccessDto { Username = "" };
        }

        var flags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        await TryLoadLoginRightsAsync(user, flags, ct);
        await TryLoadErpSecurityAsync(user, flags, ct);

        var crLoom = Flag(flags, "CrLoomEntry");
        var upLoom = Flag(flags, "UpLoomEntry");
        var delLoom = Flag(flags, "DelLoomEntry");
        var disLoom = Flag(flags, "DisLoomEntry");
        var crPlant = Flag(flags, "CrPlantConsumption");
        var disPlant = Flag(flags, "DisPlantConsumption");
        var crRoll = Flag(flags, "CrRoll");
        var disRoll = Flag(flags, "DisRoll");
        var prodAdmin = Flag(flags, "isproductionadmin");
        var viewAllConfig = IsViewAllAllowlisted(user);
        var viewAll = prodAdmin || viewAllConfig;
        var canLoom = crLoom || disLoom;
        var canCutting = disRoll || crRoll;

        return new PlantAccessDto
        {
            Username = user,
            CanAccessLoomEntry = canLoom,
            CanCreateLoomEntry = crLoom,
            CanUpdateLoomEntry = upLoom,
            CanDeleteLoomEntry = delLoom,
            CanDisplayLoomEntry = disLoom || crLoom,
            CanAccessCuttingEntry = canCutting,
            CanCreateRoll = crRoll,
            CanDisplayRoll = disRoll,
            CanAccessPlantConsumption = crPlant || disPlant,
            CanCreatePlantConsumption = crPlant,
            IsProductionAdmin = prodAdmin,
            CanViewAllUnits = viewAll,
            // View-all / production admin must see Plant Reports + ERP register without save rights.
            CanAccessPlantReports = canLoom || canCutting || viewAll,
            CanAccessPlantEntry = crPlant || disPlant || crLoom || disLoom,
            SourceNotes =
                "LoginRights CrLoomEntry/DisRoll/CrPlantConsumption/isproductionadmin + erp_security ACCESS_TYPE.DISPLAY + LoomReport:ViewAllUsers",
        };
    }

    public async Task EnsureCanAccessLoomAsync(string? username, bool requireCreate, CancellationToken ct = default)
    {
        var access = await ResolveAsync(username, ct);
        if (requireCreate)
        {
            if (!access.CanCreateLoomEntry)
                throw new UnauthorizedAccessException("No ERP right to create Loom Entry (CrLoomEntry).");
            return;
        }

        // Read/register: entry right OR production-admin / ViewAllUsers allow-list.
        if (!access.CanAccessLoomEntry && !access.CanViewAllUnits)
            throw new UnauthorizedAccessException("No ERP right to open Loom Entry (CrLoomEntry / DisLoomEntry).");
    }

    public async Task EnsureCanAccessCuttingAsync(string? username, bool requireCreate = false, CancellationToken ct = default)
    {
        var access = await ResolveAsync(username, ct);
        if (requireCreate)
        {
            if (!access.CanAccessCuttingEntry)
                throw new UnauthorizedAccessException("No ERP right to save Cutting Entry (DisRoll / CrRoll).");
            return;
        }

        if (!access.CanAccessCuttingEntry && !access.CanViewAllUnits)
            throw new UnauthorizedAccessException("No ERP right to open Cutting Entry (DisRoll / CrRoll).");
    }

    public async Task EnsureCanAccessPlantConsumptionAsync(string? username, bool requireCreate, CancellationToken ct = default)
    {
        var access = await ResolveAsync(username, ct);
        if (requireCreate)
        {
            if (!access.CanCreatePlantConsumption)
                throw new UnauthorizedAccessException("No ERP right to create Plant Consumption (CrPlantConsumption).");
            return;
        }

        if (!access.CanAccessPlantConsumption)
            throw new UnauthorizedAccessException("No ERP right to open Plant Consumption (CrPlantConsumption).");
    }

    public bool IsViewAllAllowlisted(string? username)
    {
        var key = (username ?? "").Trim().ToLowerInvariant();
        if (key.Length == 0) return false;
        var allowed = _config.GetSection("LoomReport:ViewAllUsers").Get<string[]>() ?? ["prakash"];
        return allowed.Any(u => string.Equals(u?.Trim(), key, StringComparison.OrdinalIgnoreCase));
    }

    private async Task TryLoadLoginRightsAsync(
        string username,
        Dictionary<string, bool> flags,
        CancellationToken ct)
    {
        try
        {
            await using var conn = _db.CreateLoginEntryConnection();
            await using var cmd = new SqlCommand("""
                SELECT TOP 1
                    CrLoomEntry, UpLoomEntry, DelLoomEntry, DisLoomEntry,
                    CrPlantConsumption, DisPlantConsumption,
                    CrRoll, DisRoll,
                    isproductionadmin
                FROM dbo.LoginRights WITH (NOLOCK)
                WHERE LOWER(LTRIM(RTRIM(Name))) = LOWER(@u)
                """, conn);
            cmd.Parameters.AddWithValue("@u", username.Trim());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return;

            SetYes(flags, "CrLoomEntry", reader, 0);
            SetYes(flags, "UpLoomEntry", reader, 1);
            SetYes(flags, "DelLoomEntry", reader, 2);
            SetYes(flags, "DisLoomEntry", reader, 3);
            SetYes(flags, "CrPlantConsumption", reader, 4);
            SetYes(flags, "DisPlantConsumption", reader, 5);
            SetYes(flags, "CrRoll", reader, 6);
            SetYes(flags, "DisRoll", reader, 7);
            SetYes(flags, "isproductionadmin", reader, 8);
        }
        catch
        {
            // LoginRights may be briefly unavailable; erp_security fallback still applies.
        }
    }

    private async Task TryLoadErpSecurityAsync(
        string username,
        Dictionary<string, bool> flags,
        CancellationToken ct)
    {
        try
        {
            await using var conn = _db.CreateLoginEntryConnection();
            await using var cmd = new SqlCommand("""
                SELECT
                    ean.access_name,
                    CONVERT(bit, MAX(CONVERT(int, esa.is_display))) AS is_display
                FROM dbo.erp_security_access esa WITH (NOLOCK)
                INNER JOIN dbo.erp_access_name_list ean WITH (NOLOCK)
                    ON esa.access_id = ean.access_id
                INNER JOIN dbo.erp_security_allocation esal WITH (NOLOCK)
                    ON esa.security_id = esal.security_id
                INNER JOIN dbo.[users] u WITH (NOLOCK)
                    ON esal.[user_id] = u.[user_id]
                WHERE LOWER(LTRIM(RTRIM(u.[user_name]))) = LOWER(@u)
                  AND ean.access_name IN (
                      'CrLoomEntry','UpLoomEntry','DelLoomEntry','DisLoomEntry',
                      'CrPlantConsumption','DisPlantConsumption',
                      'CrRoll','DisRoll','isproductionadmin')
                GROUP BY ean.access_name
                """, conn);
            cmd.Parameters.AddWithValue("@u", username.Trim());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var name = reader.IsDBNull(0) ? "" : Convert.ToString(reader.GetValue(0)) ?? "";
                if (name.Length == 0) continue;
                var display = !reader.IsDBNull(1) && Convert.ToBoolean(reader.GetValue(1));
                if (display)
                    flags[name] = true;
            }
        }
        catch
        {
            // Tables may not exist on older DBs; LoginRights remains primary.
        }
    }

    private static bool Flag(Dictionary<string, bool> flags, string name) =>
        flags.TryGetValue(name, out var v) && v;

    private static void SetYes(Dictionary<string, bool> flags, string name, SqlDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal)) return;
        var raw = Convert.ToString(reader.GetValue(ordinal))?.Trim() ?? "";
        if (string.Equals(raw, "yes", StringComparison.OrdinalIgnoreCase))
            flags[name] = true;
    }
}

public class PlantAccessDto
{
    public string Username { get; set; } = "";
    public bool CanAccessLoomEntry { get; set; }
    public bool CanCreateLoomEntry { get; set; }
    public bool CanUpdateLoomEntry { get; set; }
    public bool CanDeleteLoomEntry { get; set; }
    public bool CanDisplayLoomEntry { get; set; }
    public bool CanAccessCuttingEntry { get; set; }
    public bool CanCreateRoll { get; set; }
    public bool CanDisplayRoll { get; set; }
    public bool CanAccessPlantConsumption { get; set; }
    public bool CanCreatePlantConsumption { get; set; }
    public bool IsProductionAdmin { get; set; }
    public bool CanViewAllUnits { get; set; }
    public bool CanAccessPlantReports { get; set; }
    public bool CanAccessPlantEntry { get; set; }
    public string SourceNotes { get; set; } = "";
}
