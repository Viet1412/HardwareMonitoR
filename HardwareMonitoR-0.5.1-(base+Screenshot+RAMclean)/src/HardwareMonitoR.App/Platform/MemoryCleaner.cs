using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Platform
{
    internal readonly record struct CleanResult(double UsedBeforeMb, double UsedAfterMb, int Trimmed, bool StandbyPurged)
    {
        // At least one step did something.
        public bool Worked => Trimmed > 0 || StandbyPurged;
    }

    // The quick RAM clean. Nothing is closed and nothing is written anywhere: it only asks Windows to take pages back.
    //  1. The working set of every other process is trimmed (not System, not this app, not the program in front).
    //  2. With the privilege (administrator), the standby list is emptied.
    // The privilege is enabled on this process only and ends with it. Nothing here belongs to the footprint.
    internal sealed class MemoryCleaner
    {
        private const uint ProcessSetQuota = 0x0100;
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private const uint TokenAdjustPrivileges = 0x0020;
        private const uint TokenQuery = 0x0008;
        private const uint SePrivilegeEnabled = 0x2;
        private const int ErrorNotAllAssigned = 1300;
        private const int SystemMemoryListInformation = 80;
        private const int MemoryPurgeStandbyList = 4;
        private const string ProfilePrivilege = "SeProfileSingleProcessPrivilege";

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Luid
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TokenPrivileges
        {
            public uint PrivilegeCount;
            public Luid Luid;
            public uint Attributes;
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool K32EmptyWorkingSet(IntPtr process);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool LookupPrivilegeValue(string? system, string name, out Luid luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AdjustTokenPrivileges(IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool disableAll,
            ref TokenPrivileges newState, uint bufferLength, IntPtr previousState, IntPtr returnLength);

        [DllImport("ntdll.dll")]
        private static extern int NtSetSystemInformation(int infoClass, ref int info, int length);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        // Runs the clean. Call it from a background thread. Never throws for a single process that cannot be opened.
        public CleanResult Run()
        {
            double before = UsedMb();
            int trimmed = TrimWorkingSets(Environment.ProcessId, ForegroundPid());
            bool purged = false;
            if (EnablePrivilege(ProfilePrivilege))
            {
                int command = MemoryPurgeStandbyList;
                purged = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int)) >= 0;
            }
            double after = UsedMb();
            return new CleanResult(before, after, trimmed, purged);
        }

        // Used memory as the widget draws it: total minus available.
        private static double UsedMb()
        {
            var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (!GlobalMemoryStatusEx(ref m)) return double.NaN;
            return (m.TotalPhys - m.AvailPhys) / 1048576.0;
        }

        private static int ForegroundPid()
        {
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero) return 0;
                GetWindowThreadProcessId(h, out uint pid);
                return (int)pid;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static int TrimWorkingSets(int ownPid, int foregroundPid)
        {
            Process[] all;
            try { all = Process.GetProcesses(); }
            catch (Exception) { return 0; }
            int count = 0;
            foreach (Process p in all)
            {
                try
                {
                    int pid = p.Id;
                    if (!MemoryCleanRules.ShouldTrim(pid, ownPid, foregroundPid)) continue;
                    IntPtr h = OpenProcess(ProcessQueryLimitedInformation | ProcessSetQuota, false, pid);
                    if (h == IntPtr.Zero) continue;   // protected, or already gone
                    try
                    {
                        if (K32EmptyWorkingSet(h)) count++;
                    }
                    finally
                    {
                        CloseHandle(h);
                    }
                }
                catch (Exception)
                {
                    // the process ended or cannot be read: leave it alone
                }
                finally
                {
                    p.Dispose();
                }
            }
            return count;
        }

        // True only when the privilege is now on. AdjustTokenPrivileges reports success even when the token does not hold
        // the privilege (not an administrator); that case is ERROR_NOT_ALL_ASSIGNED in the last error.
        private static bool EnablePrivilege(string name)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out token)) return false;
                if (!LookupPrivilegeValue(null, name, out Luid luid)) return false;
                var state = new TokenPrivileges { PrivilegeCount = 1, Luid = luid, Attributes = SePrivilegeEnabled };
                if (!AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero)) return false;
                return Marshal.GetLastWin32Error() != ErrorNotAllAssigned;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }
    }
}
