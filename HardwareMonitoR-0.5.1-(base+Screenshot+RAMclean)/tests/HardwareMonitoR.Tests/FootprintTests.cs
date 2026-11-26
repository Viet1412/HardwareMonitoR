using System.Xml.Linq;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class FootprintTests
{
    private sealed class FakeTasks : IScheduledTaskStore
    {
        public List<string> Calls { get; }
        public string? LastXml;
        public FakeTasks(List<string> calls) => Calls = calls;
        public bool Exists(string name) => LastXml != null;
        public void CreateOrReplace(string name, string xml)
        {
            Calls.Add("Create " + name);
            LastXml = xml;
        }
    }

    private sealed class FakeAcls : IAclStore
    {
        private readonly List<string> _calls;
        private readonly Ledger _ledger;
        public bool ThrowOnLock;
        public FakeAcls(List<string> calls, Ledger ledger) { _calls = calls; _ledger = ledger; }
        public string GetSddl(string dir)
        {
            _calls.Add("GetSddl");
            return "D:FAKE";
        }
        public void LockToAdmins(string dir)
        {
            _calls.Add("Lock acl-in-ledger=" + _ledger.Has(Names.KindAcl, "bin"));
            if (ThrowOnLock) throw new InvalidOperationException("boom");
        }
    }

    private const string Sid = "S-1-5-21-1-2-3-1001";

    private static (Ledger L, FakeTasks T, FakeAcls A, List<string> Calls) Setup()
    {
        var ledger = new Ledger(new AppPaths(TestRoot.Temp()));
        var calls = new List<string>();
        return (ledger, new FakeTasks(calls), new FakeAcls(calls, ledger), calls);
    }

    [Test]
    public void S003_TaskXml()
    {
        string xml = TaskXml.Build(@"C:\A&B\bin\HardwareMonitoR.exe", Sid, true);
        Assert.True(xml.Contains(@"C:\A&amp;B\bin\HardwareMonitoR.exe"), "escaped path");
        Assert.True(xml.Contains("<RunLevel>HighestAvailable</RunLevel>"), "RunLevel");
        Assert.True(xml.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>"), "ExecutionTimeLimit");
        Assert.True(xml.Contains("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"), "StopIfGoingOnBatteries");
        Assert.True(xml.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>"), "MultipleInstancesPolicy");
        Assert.True(xml.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-16\"?>"), "declaration");
        var doc = XDocument.Parse(xml);
        Assert.Equal("Task", doc.Root!.Name.LocalName);
    }

    [Test]
    public void S003_TaskXmlRejects()
    {
        Assert.Throws<ArgumentException>(() => TaskXml.Build("C:\\a\"b\\bin\\HardwareMonitoR.exe", Sid, true));
        Assert.Throws<ArgumentException>(() => TaskXml.Build(@"C:\x\Other.exe", Sid, true));
        Assert.Throws<ArgumentException>(() => TaskXml.Build(@"C:\x\bin\HardwareMonitoR.exe", "S-1-5; x", true));
        Assert.Throws<ArgumentException>(() => TaskXml.Build(@"bin\HardwareMonitoR.exe", Sid, true));
        Assert.Throws<ArgumentException>(() => TaskXml.Build("C:\\x\n\\bin\\HardwareMonitoR.exe", Sid, true));
    }

    [Test]
    public void S005_InstallLedgerFirst()
    {
        var (l, t, a, calls) = Setup();
        bool ok = TaskSetup.Install(l, t, a, @"C:\r", @"C:\r\bin\HardwareMonitoR.exe", Sid);
        Assert.True(ok);
        Assert.SeqEqual(new[] { "GetSddl", "Lock acl-in-ledger=True", "Create HardwareMonitoR" }, calls);
        Assert.Equal(2, l.Entries.Count);
        Assert.Equal("acl", l.Entries[0].Kind);
        Assert.Equal("D:FAKE", l.Entries[0].Prior);
        Assert.Equal("scheduled-task", l.Entries[1].Kind);
    }

    [Test]
    public void S005_LockFailsKeepsLedger()
    {
        var (l, t, a, _) = Setup();
        a.ThrowOnLock = true;
        Assert.Throws<InvalidOperationException>(() => TaskSetup.Install(l, t, a, @"C:\r", @"C:\r\bin\HardwareMonitoR.exe", Sid));
        Assert.True(l.Has(Names.KindAcl, "bin"));
        Assert.True(!l.Has(Names.KindTask, Names.TaskName));
        Assert.Equal(null, t.LastXml);
    }

    [Test]
    public void S003_InstallRefusesForeignExe()
    {
        var (l, t, a, calls) = Setup();
        bool ok = TaskSetup.Install(l, t, a, @"C:\r", @"C:\r\bin\Other.exe", Sid);
        Assert.True(!ok);
        Assert.Equal(0, l.Entries.Count);
        Assert.Equal(0, calls.Count);
        bool ok2 = TaskSetup.Install(l, t, a, @"C:\r", @"C:\elsewhere\bin\HardwareMonitoR.exe", Sid);
        Assert.True(!ok2);
    }

    [Test]
    public void R024_AutostartToggle()
    {
        var (l, t, a, _) = Setup();
        string exe = @"C:\r\bin\HardwareMonitoR.exe";
        Assert.True(!Autostart.Set(l, t, exe, Sid, false));
        Assert.True(TaskSetup.Install(l, t, a, @"C:\r", exe, Sid));
        Assert.True(Autostart.Set(l, t, exe, Sid, false));
        Assert.Equal("false", LogonEnabled(t.LastXml!));
        Assert.True(Autostart.Set(l, t, exe, Sid, true));
        Assert.Equal("true", LogonEnabled(t.LastXml!));
    }

    private static string LogonEnabled(string xml)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        return XDocument.Parse(xml).Root!.Element(ns + "Triggers")!.Element(ns + "LogonTrigger")!.Element(ns + "Enabled")!.Value;
    }

    [Test]
    public void U001_DriverWatch()
    {
        var (l, _, _, _) = Setup();
        var first = DriverWatch.Record(l, new[] { "A", "B" }, new[] { "B", "C", "bad name!" });
        Assert.SeqEqual(new[] { "C" }, first);
        Assert.True(l.Has(Names.KindService, "C"));
        var second = DriverWatch.Record(l, new[] { "A", "B" }, new[] { "B", "C", "bad name!" });
        Assert.Equal(0, second.Count);
        Assert.Equal(1, l.Entries.Count);
    }

    [Test]
    public void R023_LedgerRoundTrip()
    {
        string root = TestRoot.Temp();
        var paths = new AppPaths(root);
        var l = new Ledger(paths);
        string prior = "D:PAI(A;OICI;FA;;;BA)(A;;\"x\";;;\\SY) back\\slash \"quoted\"";
        l.Record(new LedgerEntry("acl", "bin", "bin", true, prior));
        var again = new Ledger(paths);
        Assert.Equal(1, again.Entries.Count);
        Assert.Equal(prior, again.Entries[0].Prior);
        Assert.True(again.Entries[0].HadPrior);
    }

    private sealed class FakePawnIo : IDriverPackageStore
    {
        private readonly List<string> _calls;
        private readonly Ledger _ledger;
        public bool Installed;
        public bool InstallWorks = true;
        public bool LeavesNoTrace;
        public bool ThrowOnInstall;
        public FakePawnIo(List<string> calls, Ledger ledger) { _calls = calls; _ledger = ledger; }
        public bool PawnIoInstalled() => Installed;
        public bool InstallPawnIo()
        {
            _calls.Add("Install package-in-ledger=" + _ledger.Has(Names.KindPackage, Names.PawnIoId));
            if (ThrowOnInstall) throw new InvalidOperationException("boom");
            if (InstallWorks && !LeavesNoTrace) Installed = true;
            return InstallWorks;
        }
    }

    private static (Ledger L, FakePawnIo S, List<string> Calls, AppPaths P) DriverSetupFixture()
    {
        var paths = new AppPaths(TestRoot.Temp());
        var ledger = new Ledger(paths);
        var calls = new List<string>();
        return (ledger, new FakePawnIo(calls, ledger), calls, paths);
    }

    [Test]
    public void D001_DriverInstallLedgerFirst()
    {
        var (l, s, calls, paths) = DriverSetupFixture();
        Assert.Equal(DriverResult.Installed, DriverSetup.Install(l, s));
        Assert.SeqEqual(new[] { "Install package-in-ledger=True" }, calls);
        Assert.Equal(1, l.Entries.Count);
        Assert.Equal("package", l.Entries[0].Kind);
        Assert.Equal("namazso.PawnIO", l.Entries[0].Name);
        Assert.Equal("winget", l.Entries[0].Path);
        Assert.True(!l.Entries[0].HadPrior);
        var again = new Ledger(paths);
        Assert.True(again.Has(Names.KindPackage, Names.PawnIoId));
    }

    [Test]
    public void D001_DriverAlreadyThereIsNeverRecorded()
    {
        var (l, s, calls, _) = DriverSetupFixture();
        s.Installed = true;
        Assert.Equal(DriverResult.AlreadyInstalled, DriverSetup.Install(l, s));
        Assert.Equal(0, calls.Count);
        Assert.Equal(0, l.Entries.Count);
    }

    [Test]
    public void D001_DriverInstallFailsTakesEntryBack()
    {
        var (l, s, _, paths) = DriverSetupFixture();
        s.InstallWorks = false;
        Assert.Equal(DriverResult.Failed, DriverSetup.Install(l, s));
        Assert.Equal(0, l.Entries.Count);
        Assert.Equal(0, new Ledger(paths).Entries.Count);
    }

    [Test]
    public void D001_DriverInstallThrowsTakesEntryBack()
    {
        var (l, s, _, paths) = DriverSetupFixture();
        s.ThrowOnInstall = true;
        Assert.Throws<InvalidOperationException>(() => DriverSetup.Install(l, s));
        Assert.Equal(0, l.Entries.Count);
        Assert.Equal(0, new Ledger(paths).Entries.Count);
    }

    [Test]
    public void D001_DriverReportedDoneKeepsEntry()
    {
        // winget says done but the check cannot see the driver yet: the entry stays, so Uninstall can still reverse it.
        var (l, s, _, _) = DriverSetupFixture();
        s.LeavesNoTrace = true;
        Assert.Equal(DriverResult.Installed, DriverSetup.Install(l, s));
        Assert.Equal(1, l.Entries.Count);
    }

    [Test]
    public void D001_DriverNoDuplicateEntry()
    {
        var (l, s, _, _) = DriverSetupFixture();
        l.Record(new LedgerEntry(Names.KindPackage, "winget", Names.PawnIoId, false, null));
        s.InstallWorks = false;
        Assert.Equal(DriverResult.Failed, DriverSetup.Install(l, s));
        Assert.Equal(1, l.Entries.Count);
        s.InstallWorks = true;
        Assert.Equal(DriverResult.Installed, DriverSetup.Install(l, s));
        Assert.Equal(1, l.Entries.Count);
    }

    [Test]
    public void D001_LedgerRemove()
    {
        string root = TestRoot.Temp();
        var paths = new AppPaths(root);
        var l = new Ledger(paths);
        l.Record(new LedgerEntry(Names.KindTask, "\\", Names.TaskName, false, null));
        l.Record(new LedgerEntry(Names.KindPackage, "winget", Names.PawnIoId, false, null));
        Assert.True(!l.Remove(Names.KindPackage, "other.Package"));
        Assert.True(!l.Remove(Names.KindService, Names.PawnIoId));
        Assert.True(l.Remove(Names.KindPackage, "NAMAZSO.PAWNIO"));
        Assert.Equal(1, l.Entries.Count);
        var again = new Ledger(paths);
        Assert.Equal(1, again.Entries.Count);
        Assert.Equal("scheduled-task", again.Entries[0].Kind);
    }
}
