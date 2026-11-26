using System.Reflection;

namespace HardwareMonitoR.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute { }

public sealed class SkipException : Exception
{
    public SkipException(string reason) : base(reason) { }
}

public static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition) throw new Exception(message ?? "Expected true.");
    }

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception("Expected <" + expected + "> but got <" + actual + ">.");
    }

    public static void Near(double expected, double actual, double tolerance = 1e-9)
    {
        if (!(Math.Abs(expected - actual) <= tolerance))
            throw new Exception("Expected " + expected + " (+/- " + tolerance + ") but got " + actual + ".");
    }

    public static void SeqEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual)
    {
        var e = expected.ToList();
        var a = actual.ToList();
        if (e.Count != a.Count || !e.SequenceEqual(a))
            throw new Exception("Expected [" + string.Join(", ", e) + "] but got [" + string.Join(", ", a) + "].");
    }

    public static TEx Throws<TEx>(Action action) where TEx : Exception
    {
        try { action(); }
        catch (TEx ex) { return ex; }
        catch (Exception ex) { throw new Exception("Expected " + typeof(TEx).Name + " but got " + ex.GetType().Name + "."); }
        throw new Exception("Expected " + typeof(TEx).Name + " but nothing was thrown.");
    }

    public static void Skip(string reason) => throw new SkipException(reason);
}

public static class TestRoot
{
    private static readonly List<string> TempFolders = new();

    public static string RepoRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "app-root.marker"))) return dir.FullName;
                dir = dir.Parent;
            }
        }
        throw new InvalidOperationException("app-root.marker not found above the current folder.");
    }

    public static string Temp()
    {
        string p = Path.Combine(Path.GetTempPath(), "hm-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(p);
        lock (TempFolders) TempFolders.Add(p);
        return p;
    }

    internal static void Cleanup()
    {
        lock (TempFolders)
        {
            foreach (string p in TempFolders)
            {
                try { if (Directory.Exists(p)) Directory.Delete(p, true); }
                catch (Exception) { /* best effort */ }
            }
            TempFolders.Clear();
        }
    }
}

public static class Runner
{
    // Optional arguments: a test runs only if its Class.Method name contains one of them. No arguments runs everything.
    public static int Main(string[] args)
    {
        int passed = 0, failed = 0, skipped = 0;
        var types = Assembly.GetExecutingAssembly().GetTypes()
            .Where(t => t.IsClass && t.IsPublic && !t.IsAbstract)
            .OrderBy(t => t.Name, StringComparer.Ordinal);
        foreach (var type in types)
        {
            var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                .OrderBy(m => m.Name, StringComparer.Ordinal);
            foreach (var m in methods)
            {
                string name = type.Name + "." + m.Name;
                if (args.Length > 0 && !args.Any(a => name.Contains(a, StringComparison.Ordinal))) continue;
                try
                {
                    object? inst = m.IsStatic ? null : Activator.CreateInstance(type);
                    m.Invoke(inst, null);
                    Console.WriteLine("PASS " + name);
                    passed++;
                }
                catch (TargetInvocationException tie) when (tie.InnerException is SkipException sk)
                {
                    Console.WriteLine("SKIP " + name + " (" + sk.Message + ")");
                    skipped++;
                }
                catch (Exception ex)
                {
                    var inner = ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex;
                    Console.WriteLine("FAIL " + name + " - " + inner.Message.Replace('\r', ' ').Replace('\n', ' '));
                    failed++;
                }
                finally
                {
                    TestRoot.Cleanup();
                }
            }
        }
        Console.WriteLine("SUMMARY passed=" + passed + " failed=" + failed + " skipped=" + skipped);
        return failed > 0 ? 1 : 0;
    }
}

public class RunnerTests
{
    [Test]
    public void Trivial() => Assert.Equal(4, 2 + 2);
}
