using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;

namespace POApprovalAPI.Services;

/// <summary>
/// Render Free is 512MB. Chrome needs a large share of that, so the live Linux
/// host skips startup cache warmup and frees caches before a GST browser start.
/// </summary>
internal static class LiveHostMemory
{
    private const long ConstrainedLimitBytes = 768L * 1024 * 1024;
    private const long ChromeHeadroomBytes = 280L * 1024 * 1024;

    public static bool SkipStartupWarmup => IsConstrainedHost();

    public static void PrepareForChrome(IMemoryCache cache, ILogger logger)
    {
        if (!IsConstrainedHost())
            return;

        if (cache is MemoryCache memoryCache)
            memoryCache.Compact(1.0);

        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

        var used = ReadUsedBytes();
        var limit = ReadLimitBytes();
        if (used is null || limit is null)
        {
            logger.LogInformation("Live host memory could not be read before GST Chrome start.");
            return;
        }

        logger.LogInformation(
            "Live host memory before GST Chrome: {UsedMb} MB of {LimitMb} MB.",
            used.Value / (1024 * 1024),
            limit.Value / (1024 * 1024));

        if (used.Value > limit.Value - ChromeHeadroomBytes)
        {
            throw new InvalidOperationException(
                "GST browser needs more free memory on the API host. Using "
                + (used.Value / (1024 * 1024))
                + " MB of "
                + (limit.Value / (1024 * 1024))
                + " MB.");
        }
    }

    private static bool IsConstrainedHost()
    {
        if (!OperatingSystem.IsLinux())
            return false;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RENDER")))
            return true;
        var limit = ReadLimitBytes();
        return limit is > 0 and <= ConstrainedLimitBytes;
    }

    private static long? ReadUsedBytes()
    {
        return ReadLongFile("/sys/fs/cgroup/memory.current")
            ?? ReadLongFile("/sys/fs/cgroup/memory/memory.usage_in_bytes")
            ?? ProcessWorkingSet();
    }

    private static long? ReadLimitBytes()
    {
        var max = ReadTextFile("/sys/fs/cgroup/memory.max");
        if (max is not null && !max.Equals("max", StringComparison.OrdinalIgnoreCase)
            && long.TryParse(max, out var cgroup2) && cgroup2 > 0)
            return cgroup2;

        var cgroup1 = ReadLongFile("/sys/fs/cgroup/memory/memory.limit_in_bytes");
        if (cgroup1 is > 0 and < 1L << 60)
            return cgroup1;

        return null;
    }

    private static long? ProcessWorkingSet()
    {
        try
        {
            return Process.GetCurrentProcess().WorkingSet64;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static long? ReadLongFile(string path)
    {
        var text = ReadTextFile(path);
        return text is not null && long.TryParse(text, out var value) ? value : null;
    }

    private static string? ReadTextFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
