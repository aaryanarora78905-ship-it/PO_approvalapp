using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// ERP AutoMail RM reports. Executes the existing parameterless ERP procedures only.
/// Does not create, alter, or write ERP objects or data.
/// </summary>
public class RmAutoMailReportService
{
    private const int SpTimeoutSeconds = 180;
    private readonly DatabaseService _database;
    private readonly ILogger<RmAutoMailReportService> _logger;

    public RmAutoMailReportService(DatabaseService database, ILogger<RmAutoMailReportService> logger)
    {
        _database = database;
        _logger = logger;
    }

    public Task<RmAutoMailReportResult> GetStockReportAsync(CancellationToken ct = default) =>
        RunAsync(
            "sp_stockmailauto",
            "RM Stock Report (Unit Wise) in KGS",
            ct);

    public Task<RmAutoMailReportResult> GetWeeklyConsumedReportAsync(CancellationToken ct = default) =>
        RunAsync(
            "sp_consumptionreportauto",
            "Weekly RM Consumed Avg. Per Day Report (Unit Wise)",
            ct);

    private async Task<RmAutoMailReportResult> RunAsync(string procedure, string title, CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = procedure;
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandTimeout = SpTimeoutSeconds;

        _logger.LogInformation("Executing ERP AutoMail SP {Sp}", procedure);

        var tables = new List<RmReportTable>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var index = 0;
        do
        {
            tables.Add(await ReadTableAsync(reader, $"Table{index}", ct));
            index++;
        } while (await reader.NextResultAsync(ct));

        return new RmAutoMailReportResult
        {
            Title = title,
            Procedure = procedure,
            GeneratedAt = DateTime.Now,
            Tables = tables,
        };
    }

    private static async Task<RmReportTable> ReadTableAsync(SqlDataReader reader, string name, CancellationToken ct)
    {
        var columns = new List<string>(reader.FieldCount);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            var raw = reader.GetName(i);
            columns.Add(string.IsNullOrWhiteSpace(raw) ? $"Col{i}" : raw.Trim());
        }

        var rows = new List<object?[]>();
        while (await reader.ReadAsync(ct))
        {
            var cells = new object?[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
                cells[i] = Normalize(reader.GetValue(i));
            rows.Add(cells);
        }

        return new RmReportTable
        {
            Name = name,
            Columns = columns,
            Rows = rows,
        };
    }

    private static object? Normalize(object value)
    {
        if (value is DBNull or null) return null;
        if (value is DateTime dt) return dt.ToString("yyyy-MM-dd");
        if (value is decimal or double or float or int or long or short or byte or bool) return value;
        var text = Convert.ToString(value)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
