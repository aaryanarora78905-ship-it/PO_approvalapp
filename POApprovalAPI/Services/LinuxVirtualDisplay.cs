using System.Diagnostics;

namespace POApprovalAPI.Services;

/// <summary>
/// Headed Chrome on the Linux API host needs an X display. Render has no monitor,
/// so the process starts Xvfb and points DISPLAY at it before Playwright launches.
/// </summary>
internal static class LinuxVirtualDisplay
{
    private static readonly object Gate = new();
    private static Process? _xvfb;

    public static void Ensure()
    {
        if (!OperatingSystem.IsLinux())
            return;

        lock (Gate)
        {
            var display = Environment.GetEnvironmentVariable("DISPLAY");
            if (string.IsNullOrWhiteSpace(display))
            {
                display = ":99";
                Environment.SetEnvironmentVariable("DISPLAY", display);
            }

            if (DisplayReady(display))
                return;

            Start(display);
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                if (DisplayReady(display))
                    return;
                Thread.Sleep(200);
            }

            throw new InvalidOperationException(
                "GST virtual display did not start on " + display + ". " + DescribeFailure());
        }
    }

    private static void Start(string display)
    {
        var number = DisplayNumber(display)
            ?? throw new InvalidOperationException("DISPLAY " + display + " is not a local X display.");
        var xvfb = FindXvfb()
            ?? throw new InvalidOperationException("Xvfb is not installed on the API host.");

        Directory.CreateDirectory("/tmp/.X11-unix");

        var lockPath = "/tmp/.X" + number + "-lock";
        if (File.Exists(lockPath) && !DisplayReady(display))
        {
            try { File.Delete(lockPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        if (_xvfb is { HasExited: false })
            return;

        var start = new ProcessStartInfo
        {
            FileName = xvfb,
            Arguments = display + " -screen 0 1280x900x24 -ac -nolisten tcp -noreset",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        _xvfb = Process.Start(start)
            ?? throw new InvalidOperationException("Xvfb did not start.");
        _xvfb.BeginOutputReadLine();
        _xvfb.BeginErrorReadLine();
    }

    private static bool DisplayReady(string display)
    {
        var number = DisplayNumber(display);
        if (number is null)
            return false;
        var socket = "/tmp/.X11-unix/X" + number;
        try
        {
            return Directory.Exists("/tmp/.X11-unix")
                && Directory.GetFileSystemEntries("/tmp/.X11-unix", "X" + number).Length > 0
                && (File.Exists(socket) || SocketPresent(socket));
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool SocketPresent(string socket)
    {
        try
        {
            _ = File.GetAttributes(socket);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static string? DisplayNumber(string display)
    {
        var colon = display.LastIndexOf(':');
        if (colon < 0 || colon == display.Length - 1)
            return null;
        var rest = display[(colon + 1)..];
        var dot = rest.IndexOf('.');
        if (dot >= 0)
            rest = rest[..dot];
        return rest.Length > 0 && rest.All(char.IsDigit) ? rest : null;
    }

    private static string? FindXvfb()
    {
        foreach (var path in new[] { "/usr/bin/Xvfb", "/usr/bin/xvfb" })
        {
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    private static string DescribeFailure()
    {
        if (_xvfb is null)
            return "Xvfb was not started.";
        if (!_xvfb.HasExited)
            return "Xvfb is running but the display socket is missing.";
        return "Xvfb exited with code " + _xvfb.ExitCode + ".";
    }
}
