using System.Globalization;
using System.Text;

namespace HardwareMonitoR.Core;

public static class LogRetention
{
    public static int Purge(string logsDir, DateTime nowUtc)
    {
        int deleted = 0;
        try
        {
            if (!Directory.Exists(logsDir)) return 0;
            DateTime cutoff = nowUtc - TimeSpan.FromDays(28);
            foreach (string f in Directory.GetFiles(logsDir, "hardwaremonitor-*.log"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(f) < cutoff)
                    {
                        File.Delete(f);
                        deleted++;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // skip file
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // never throws
        }
        return deleted;
    }
}

public class DebugLog
{
    private const long MaxBytes = 1048576;
    private readonly AppPaths _paths;
    private readonly Func<bool> _enabled;
    private readonly Func<DateTime> _nowLocal;
    private readonly object _lock = new();

    public DebugLog(AppPaths p, Func<bool> enabled, Func<DateTime> nowLocal)
    {
        _paths = p;
        _enabled = enabled;
        _nowLocal = nowLocal;
    }

    public static string Line(DateTime t, string code) =>
        t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + " " + code;

    private static bool ValidCode(string? code)
    {
        if (code == null || code.Length < 1 || code.Length > 16) return false;
        foreach (char c in code)
            if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-')) return false;
        return true;
    }

    public void Event(string code)
    {
        try
        {
            if (!_enabled()) return;
            if (!ValidCode(code)) code = "E-BAD";
            DateTime now = _nowLocal();
            string line = Line(now, code) + "\n";
            byte[] bytes = new UTF8Encoding(false).GetBytes(line);
            string file = Path.Combine(_paths.LogsDir, "hardwaremonitor-" + now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");
            lock (_lock)
            {
                long len = File.Exists(file) ? new FileInfo(file).Length : 0;
                if (len + bytes.Length > MaxBytes) return;
                Directory.CreateDirectory(_paths.LogsDir);
                using var fs = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read);
                fs.Write(bytes, 0, bytes.Length);
            }
        }
        catch (Exception)
        {
            // logging must never disturb the app (S-007)
        }
    }
}
