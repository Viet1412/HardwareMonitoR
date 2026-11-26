namespace HardwareMonitoR.Core;

// The rules of the quick RAM clean that do not need Windows: which processes are left alone, how long the rocket
// blinks and the balloon stays, and the text of the result. The Windows calls are in App/Platform/MemoryCleaner.cs.
public static class MemoryCleanRules
{
    // The rocket blinks at least this long, so a very fast clean is still seen.
    public const int MinBusyMs = 1200;

    // The balloon below the widget stays this long.
    public const int BalloonMs = 4000;

    // System Idle (0) and System (4) are never touched, nor this app, nor the program the person is working in.
    public static bool ShouldTrim(int pid, int ownPid, int foregroundPid)
    {
        if (pid <= 0 || pid == 4) return false;
        return pid != ownPid && pid != foregroundPid;
    }

    // The balloon text. worked: at least one step did something. deep: the standby cache was emptied (needs administrator).
    public static string Message(bool worked, double usedBeforeMb, double usedAfterMb, bool deep)
    {
        if (!worked) return "Clean failed";
        double freed = usedBeforeMb - usedAfterMb;
        string head = !double.IsFinite(freed) || freed < 1
            ? "Nothing to free"
            : "Freed " + Format.Value(SensorKind.Megabytes, freed, "auto");
        return deep ? head : head + "\nRun as administrator for a deeper clean.";
    }
}
