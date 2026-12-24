using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace POApprovalAPI.Services;

/// <summary>
/// Portal plant-module access mapped to the same ERP rights the production menu uses.
///
/// Mapping (ERPMenu FrmMenu + frmDisplay UpdateRightsNewAlgorithm):
///   Loom Entry (FrmMISLOOMProductionEntryNew)     → LoginRights.CrLoomEntry / access_name CrLoomEntry
///   Loom Allocation (Prod_LoomAlocationMaster)    → LoginRights.CrLoomMaster / UpLoomMaster / DelLoomMaster / DisLoomMaster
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
        var crLoomMaster = Flag(flags, "CrLoomMaster");
        var upLoomMaster = Flag(flags, "UpLoomMaster");
        var delLoomMaster = Flag(flags, "DelLoomMaster");
        var disLoomMaster = Flag(flags, "DisLoomMaster");
        var prodAdmin = Flag(flags, "isproductionadmin");
        var viewAllConfig = IsViewAllAllowlisted(user);
        var viewAll = prodAdmin || viewAllConfig;
        var canLoom = crLoom || disLoom;
        var canCutting = disRoll || crRoll;
        var canConsumption = crPlant || disPlant;
        // Skip full plant list for production-admin / view-all (was slow and not needed for menu flags).
        var allocatedPlants = viewAll
            ? new List<string>()
            : await LoadAllocatedPlantNamesAsync(user, viewAll: false, ct);
        var hasTapePlant = viewAll || allocatedPlants.Any(p =>
            p.Equals("Tape Plant", StringComparison.OrdinalIgnoreCase));
        // Cutting UI is temporarily hidden — do not surface Plant Reports for DisRoll-only logins.
        var canReports = canLoom || (canConsumption && (viewAll || allocatedPlants.Count > 0)) || viewAll;
        var canTapeUi = canConsumption && (viewAll || hasTapePlant);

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
            CanAccessPlantConsumption = canConsumption,
            CanCreatePlantConsumption = crPlant,
            // ERP FrmMenu opens Allocation Master on CrLoomEntry; buttons follow the LoomMaster rights.
            // Production-admin may act; the Prakash view-all allow-list may not.
            CanAccessLoomAllocation = disLoomMaster || crLoomMaster || upLoomMaster || delLoomMaster || crLoom || prodAdmin,
            CanCreateLoomAllocation = crLoomMaster || prodAdmin,
            CanUpdateLoomAllocation = upLoomMaster || prodAdmin,
            CanDeleteLoomAllocation = delLoomMaster || prodAdmin,
            IsProductionAdmin = prodAdmin,
            CanViewAllUnits = viewAll,
            CanAccessPlantReports = canReports,
            CanAccessPlantEntry = canConsumption || canLoom,
            CanAccessTapePlant = canTapeUi,
            AllocatedPlants = allocatedPlants,
            SourceNotes =
                "LoginRights + plantmaster entryuser/approvalauth + erp_security DISPLAY + LoomReport:ViewAllUsers",
        };
    }

    public async Task EnsureCanLoomAllocationAsync(string? username, LoomAllocationAction action, CancellationToken ct = default)
    {
        var access = await ResolveAsync(username, ct);
        var (allowed, message) = action switch
        {
            LoomAllocationAction.Create => (access.CanCreateLoomAllocation,
                "No ERP right to allocate looms (CrLoomMaster)."),
            LoomAllocationAction.Update => (access.CanUpdateLoomAllocation,
                "No ERP right to edit loom allocation (UpLoomMaster)."),
            LoomAllocationAction.Delete => (access.CanDeleteLoomAllocation,
                "No ERP right to delete loom allocation (DelLoomMaster)."),
            _ => (access.CanAccessLoomAllocation,
                "No ERP right to open Loom Allocation (DisLoomMaster / CrLoomMaster / CrLoomEntry)."),
        };
        if (!allowed) throw new UnauthorizedAccessException(message);
    }

    /// <summary>Same plantmaster entryuser/approvalauth filter ERP GetPlantList_userWise uses.</summary>
    public async Task<bool> UserCanAccessPlantAsync(
        string? username, string company, string plant, bool viewAll, CancellationToken ct = default)
    {
        if (viewAll) return true;
        var user = (username ?? "").Trim();
        var plantName = (plant ?? "").Trim();
        var companyName = (company ?? "").Trim();
        if (user.Length == 0 || plantName.Length == 0 || companyName.Length == 0) return false;

        try
        {
            await using var conn = _db.CreateConnection();
            await using var cmd = new SqlCommand("""
                SELECT COUNT(*) FROM plantmaster WITH (NOLOCK)
                WHERE companyname = @c
                  AND LOWER(LTRIM(RTRIM(PlantName))) = LOWER(@p)
                  AND (
                    LOWER(LTRIM(RTRIM(ISNULL(entryuser1, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(entryuser2, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(entryuser3, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(entryuser4, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(entryuser5, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth1, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth2, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth3, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth4, '')))) = LOWER(@u)
                    OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth5, '')))) = LOWER(@u)
                  )
                """, conn);
            cmd.Parameters.AddWithValue("@c", companyName);
            cmd.Parameters.AddWithValue("@p", plantName);
            cmd.Parameters.AddWithValue("@u", user);
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct) ?? 0);
            return count > 0;
        }
        catch
        {
            return false;
        }
    }

    private async Task<List<string>> LoadAllocatedPlantNamesAsync(string username, bool viewAll, CancellationToken ct)
    {
        var plants = new List<string>();
        try
        {
            await using var conn = _db.CreateConnection();
            await using var cmd = new SqlCommand(
                viewAll
                    ? """
                      SELECT DISTINCT LTRIM(RTRIM(PlantName))
                      FROM plantmaster WITH (NOLOCK)
                      WHERE PlantName IS NOT NULL AND LTRIM(RTRIM(PlantName)) <> ''
                      ORDER BY 1
                      """
                    : """
                      SELECT DISTINCT LTRIM(RTRIM(PlantName))
                      FROM plantmaster WITH (NOLOCK)
                      WHERE PlantName IS NOT NULL AND LTRIM(RTRIM(PlantName)) <> ''
                        AND (
                          LOWER(LTRIM(RTRIM(ISNULL(entryuser1, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(entryuser2, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(entryuser3, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(entryuser4, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(entryuser5, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth1, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth2, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth3, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth4, '')))) = LOWER(@u)
                          OR LOWER(LTRIM(RTRIM(ISNULL(approvalauth5, '')))) = LOWER(@u)
                        )
                      ORDER BY 1
                      """,
                conn);
            if (!viewAll)
                cmd.Parameters.AddWithValue("@u", username);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (reader.IsDBNull(0)) continue;
                var name = Convert.ToString(reader.GetValue(0))?.Trim() ?? "";
                if (name.Length > 0) plants.Add(name);
            }
        }
        catch
        {
            // Allocation lookup optional if plantmaster briefly unavailable.
        }
        return plants;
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

    /// <summary>ERP frmProductionTapePlantConsumption delete is production-admin only.</summary>
    public async Task EnsureCanDeletePlantConsumptionAsync(string? username, CancellationToken ct = default)
    {
        var access = await ResolveAsync(username, ct);
        if (!access.IsProductionAdmin && !access.CanViewAllUnits)
            throw new UnauthorizedAccessException("Only production admin can delete Tape Plant / plant consumption entries.");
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
                    isproductionadmin,
                    CrLoomMaster, UpLoomMaster, DelLoomMaster, DisLoomMaster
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
            SetYes(flags, "CrLoomMaster", reader, 9);
            SetYes(flags, "UpLoomMaster", reader, 10);
            SetYes(flags, "DelLoomMaster", reader, 11);
            SetYes(flags, "DisLoomMaster", reader, 12);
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
                      'CrLoomMaster','UpLoomMaster','DelLoomMaster','DisLoomMaster',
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
    /// <summary>Any LoomMaster right, CrLoomEntry (ERP menu gate) or production-admin.</summary>
    public bool CanAccessLoomAllocation { get; set; }
    /// <summary>CrLoomMaster or production-admin (allocate / re-allocate).</summary>
    public bool CanCreateLoomAllocation { get; set; }
    /// <summary>UpLoomMaster or production-admin.</summary>
    public bool CanUpdateLoomAllocation { get; set; }
    /// <summary>DelLoomMaster or production-admin.</summary>
    public bool CanDeleteLoomAllocation { get; set; }
    public bool IsProductionAdmin { get; set; }
    public bool CanViewAllUnits { get; set; }
    public bool CanAccessPlantReports { get; set; }
    public bool CanAccessPlantEntry { get; set; }
    /// <summary>CrPlantConsumption and Tape Plant appears on plantmaster for this login (or view-all).</summary>
    public bool CanAccessTapePlant { get; set; }
    /// <summary>Distinct plant names from plantmaster for this login (all companies when view-all).</summary>
    public List<string> AllocatedPlants { get; set; } = new();
    public string SourceNotes { get; set; } = "";
}

public enum LoomAllocationAction { View, Create, Update, Delete }
