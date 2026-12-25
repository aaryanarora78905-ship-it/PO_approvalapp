using System.Text.Json;

namespace POApprovalAPI.Services;

/// <summary>
/// Manual HSN overrides for credit / debit note lines (the ERP often carries no HSN on notes) and a
/// user-maintained HSN → GST description map (≤30 chars) used by the HSN Summary / HSN B2B / HSN B2C sheets.
/// </summary>
public sealed class HsnOverrideService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly object _gate = new();
    private readonly string _storePath;
    private HsnOverrideStore? _store;

    public HsnOverrideService(IConfiguration config, IHostEnvironment env)
    {
        var configured = config["HsnOverrides:DataDirectory"];
        var root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(env.ContentRootPath, "Data", "HsnOverrides")
            : configured;
        Directory.CreateDirectory(root);
        var ignore = Path.Combine(root, ".gitignore");
        if (!File.Exists(ignore))
            File.WriteAllText(ignore, "*\n");
        _storePath = Path.Combine(root, "store.json");
    }

    public static string LineKey(string company, string erpNoteNo, int rowNum) =>
        $"{company.Trim()}|{erpNoteNo.Trim()}|{rowNum}";

    public (IReadOnlyDictionary<string, HsnLineOverride> Lines, IReadOnlyDictionary<string, string> Descriptions) Snapshot()
    {
        lock (_gate)
        {
            var s = Load();
            return (new Dictionary<string, HsnLineOverride>(s.Lines, StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, string>(s.Descriptions, StringComparer.Ordinal));
        }
    }

    public void SetLine(string key, HsnLineOverride? value)
    {
        lock (_gate)
        {
            var s = Load();
            if (value is null || value.IsEmpty)
                s.Lines.Remove(key);
            else
                s.Lines[key] = value with { UpdatedAtUtc = DateTime.UtcNow };
            Save(s);
        }
    }

    public void SetDescription(string hsn, string? description)
    {
        var digits = new string((hsn ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
            throw new InvalidOperationException("HSN is required.");
        lock (_gate)
        {
            var s = Load();
            var text = (description ?? "").Trim();
            if (text.Length == 0)
                s.Descriptions.Remove(digits);
            else
                s.Descriptions[digits] = text.Length > HsnDescriptions.MaxLength ? text[..HsnDescriptions.MaxLength] : text;
            Save(s);
        }
    }

    private HsnOverrideStore Load()
    {
        if (_store is not null)
            return _store;
        var loaded = File.Exists(_storePath)
            ? JsonSerializer.Deserialize<HsnOverrideStore>(File.ReadAllText(_storePath)) ?? new HsnOverrideStore()
            : new HsnOverrideStore();
        _store = new HsnOverrideStore
        {
            Lines = new Dictionary<string, HsnLineOverride>(loaded.Lines, StringComparer.OrdinalIgnoreCase),
            Descriptions = new Dictionary<string, string>(loaded.Descriptions, StringComparer.Ordinal),
        };
        return _store;
    }

    private void Save(HsnOverrideStore store)
    {
        var tmp = _storePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(store, JsonOptions));
        File.Move(tmp, _storePath, overwrite: true);
        _store = store;
    }
}

public sealed class HsnOverrideStore
{
    public Dictionary<string, HsnLineOverride> Lines { get; set; } = new();
    public Dictionary<string, string> Descriptions { get; set; } = new();
}

public sealed record HsnLineOverride(string? Hsn, string? Description, string? Uqc, decimal? Qty, DateTime? UpdatedAtUtc = null)
{
    public bool IsEmpty => string.IsNullOrWhiteSpace(Hsn) && string.IsNullOrWhiteSpace(Description)
                           && string.IsNullOrWhiteSpace(Uqc) && Qty is null;
}
