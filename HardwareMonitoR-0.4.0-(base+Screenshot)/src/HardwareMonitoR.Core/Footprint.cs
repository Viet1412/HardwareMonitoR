using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace HardwareMonitoR.Core;

// Everything the app changes outside its own folder goes through this file, ledger first (see Ledger.cs).
public static class Names
{
    public const string TaskName = "HardwareMonitoR";
    public const string ExeName = "HardwareMonitoR.exe";
    public const string BinDirName = "bin";
    public const string KindTask = "scheduled-task";
    public const string KindService = "service";
    public const string KindAcl = "acl";
    public const string KindPackage = "package";

    // winget package of the PawnIO driver: the sensor library reads CPU temperature, power and core clocks only through it.
    public const string PawnIoId = "namazso.PawnIO";

    // Service names that may be recorded in the ledger and passed to sc.exe: [A-Za-z0-9_.-]{1,80}
    public static bool ServiceNameOk(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 80) return false;
        foreach (char c in name)
        {
            bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
            if (!ok) return false;
        }
        return true;
    }
}

public static class TaskXml
{
    private static readonly Regex SidPattern = new(@"^S-1-[0-9-]{1,80}\z", RegexOptions.CultureInvariant);
    private static readonly Regex RootedPattern = new(@"^([A-Za-z]:[\\/]|\\\\)", RegexOptions.CultureInvariant);

    public static string Build(string exePath, string userSid, bool logonEnabled)
    {
        if (string.IsNullOrEmpty(exePath) || !RootedPattern.IsMatch(exePath))
            throw new ArgumentException("The program path must be a full path.", nameof(exePath));
        foreach (char c in exePath)
            if (c == '"' || char.IsControl(c))
                throw new ArgumentException("The program path contains a character that is not allowed.", nameof(exePath));
        if (!exePath.EndsWith("\\" + Names.ExeName, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The program path must end with " + Names.ExeName + ".", nameof(exePath));
        if (string.IsNullOrEmpty(userSid) || !SidPattern.IsMatch(userSid))
            throw new ArgumentException("The user id is not valid.", nameof(userSid));

        string cmd = SecurityElement.Escape(exePath) ?? "";
        string sid = SecurityElement.Escape(userSid) ?? "";
        string enabled = logonEnabled ? "true" : "false";
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
        sb.AppendLine("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
        sb.AppendLine("  <Triggers>");
        sb.AppendLine("    <LogonTrigger>");
        sb.AppendLine("      <Enabled>" + enabled + "</Enabled>");
        sb.AppendLine("      <UserId>" + sid + "</UserId>");
        sb.AppendLine("    </LogonTrigger>");
        sb.AppendLine("  </Triggers>");
        sb.AppendLine("  <Principals>");
        sb.AppendLine("    <Principal id=\"Author\">");
        sb.AppendLine("      <UserId>" + sid + "</UserId>");
        sb.AppendLine("      <LogonType>InteractiveToken</LogonType>");
        sb.AppendLine("      <RunLevel>HighestAvailable</RunLevel>");
        sb.AppendLine("    </Principal>");
        sb.AppendLine("  </Principals>");
        sb.AppendLine("  <Settings>");
        sb.AppendLine("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
        sb.AppendLine("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
        sb.AppendLine("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
        sb.AppendLine("    <AllowStartOnDemand>true</AllowStartOnDemand>");
        sb.AppendLine("    <Enabled>true</Enabled>");
        sb.AppendLine("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
        sb.AppendLine("  </Settings>");
        sb.AppendLine("  <Actions Context=\"Author\">");
        sb.AppendLine("    <Exec>");
        sb.AppendLine("      <Command>" + cmd + "</Command>");
        sb.AppendLine("      <Arguments>--autostart</Arguments>");
        sb.AppendLine("    </Exec>");
        sb.AppendLine("  </Actions>");
        sb.AppendLine("</Task>");
        return sb.ToString();
    }
}

public interface IScheduledTaskStore
{
    bool Exists(string name);
    void CreateOrReplace(string name, string xml);
}

public interface IServiceStore
{
    IReadOnlyList<string> DriverNames();
}

public interface IAclStore
{
    string GetSddl(string dir);
    void LockToAdmins(string dir);
}

public static class TaskSetup
{
    // The program path the task may run: exactly <root>\bin\HardwareMonitoR.exe.
    public static string ExpectedExe(string root) =>
        root.TrimEnd('\\', '/') + "\\" + Names.BinDirName + "\\" + Names.ExeName;

    private static string Norm(string p) => p.Replace('/', '\\').TrimEnd('\\');

    public static bool Install(Ledger ledger, IScheduledTaskStore tasks, IAclStore acls, string root, string exePath, string userSid)
    {
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(exePath)) return false;
        if (!string.Equals(Norm(exePath), Norm(ExpectedExe(root)), StringComparison.OrdinalIgnoreCase)) return false;

        string binDir = root.TrimEnd('\\', '/') + "\\" + Names.BinDirName;
        if (!ledger.Has(Names.KindAcl, Names.BinDirName))
        {
            string before = acls.GetSddl(binDir);
            ledger.Record(new LedgerEntry(Names.KindAcl, Names.BinDirName, Names.BinDirName, true, before));
        }
        acls.LockToAdmins(binDir);
        if (!ledger.Has(Names.KindTask, Names.TaskName))
            ledger.Record(new LedgerEntry(Names.KindTask, "\\", Names.TaskName, false, null));
        tasks.CreateOrReplace(Names.TaskName, TaskXml.Build(exePath, userSid, true));
        return true;
    }
}

public static class Autostart
{
    // Turns the logon trigger on or off. Returns false when this app never created the task.
    public static bool Set(Ledger ledger, IScheduledTaskStore tasks, string exePath, string userSid, bool on)
    {
        if (!ledger.Has(Names.KindTask, Names.TaskName)) return false;
        tasks.CreateOrReplace(Names.TaskName, TaskXml.Build(exePath, userSid, on));
        return true;
    }
}

public static class DriverWatch
{
    // Records driver services that appeared while the sensor library started. Returns the names recorded.
    public static IReadOnlyList<string> Record(Ledger ledger, IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var known = new HashSet<string>(before, StringComparer.OrdinalIgnoreCase);
        var recorded = new List<string>();
        foreach (string name in after)
        {
            if (known.Contains(name)) continue;
            if (!Names.ServiceNameOk(name)) continue;
            if (ledger.Has(Names.KindService, name)) continue;
            ledger.Record(new LedgerEntry(Names.KindService, "", name, false, null));
            recorded.Add(name);
        }
        return recorded;
    }
}

public interface IDriverPackageStore
{
    bool PawnIoInstalled();
    bool InstallPawnIo();
}

public enum DriverResult
{
    AlreadyInstalled,
    Installed,
    Failed,
}

public static class DriverSetup
{
    // Installs the PawnIO driver only when it is missing. Ledger first: the entry is written before the install runs, so
    // Uninstall can reverse it. A driver that was already there is never recorded, so it is never removed. When the install
    // fails (or throws) and the driver is still missing, the entry this call wrote is taken back.
    public static DriverResult Install(Ledger ledger, IDriverPackageStore store)
    {
        if (store.PawnIoInstalled()) return DriverResult.AlreadyInstalled;

        bool recorded = false;
        if (!ledger.Has(Names.KindPackage, Names.PawnIoId))
        {
            ledger.Record(new LedgerEntry(Names.KindPackage, "winget", Names.PawnIoId, false, null));
            recorded = true;
        }

        bool ran;
        try
        {
            ran = store.InstallPawnIo();
        }
        catch
        {
            if (recorded && !store.PawnIoInstalled()) ledger.Remove(Names.KindPackage, Names.PawnIoId);
            throw;
        }

        if (ran || store.PawnIoInstalled()) return DriverResult.Installed;
        if (recorded) ledger.Remove(Names.KindPackage, Names.PawnIoId);
        return DriverResult.Failed;
    }
}
