namespace HardwareMonitoR.Core;

// The version text shown to the user. The number itself is set in one place:
// Directory.Build.props (the Version line). Nothing else needs editing.
public static class AppVersion
{
    public static string Text { get; } = Read();

    private static string Read()
    {
        var v = typeof(AppVersion).Assembly.GetName().Version;
        return v == null ? "0.0.0" : v.ToString(3);
    }
}
