using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using HardwareMonitoR.Core;
using Microsoft.Win32;

namespace HardwareMonitoR.App.Platform
{
    public sealed record ProcessResult(int ExitCode, string Output, bool TimedOut);

    // Runs a program with an argument list. No shell, no command string built from input (S-003).
    public static class ProcessRunner
    {
        public static ProcessResult Run(string exe, IReadOnlyList<string> args, int timeoutMs)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (string a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("The program did not start.");
            Task<string> stdout = p.StandardOutput.ReadToEndAsync();
            Task<string> stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(true); } catch (Exception) { /* already gone */ }
                return new ProcessResult(-1, "", true);
            }
            p.WaitForExit();
            string text = stdout.GetAwaiter().GetResult();
            _ = stderr.GetAwaiter().GetResult();
            return new ProcessResult(p.ExitCode, text, false);
        }
    }

    public sealed class SchtasksStore : IScheduledTaskStore
    {
        private const int TimeoutMs = 30000;
        private readonly string _workDir;

        public SchtasksStore(string workDir) => _workDir = workDir;

        private static void CheckName(string name)
        {
            if (!string.Equals(name, Names.TaskName, StringComparison.Ordinal))
                throw new ArgumentException("Unexpected task name.", nameof(name));
        }

        public bool Exists(string name)
        {
            CheckName(name);
            var r = ProcessRunner.Run("schtasks.exe", new[] { "/query", "/tn", name }, TimeoutMs);
            return !r.TimedOut && r.ExitCode == 0;
        }

        public void CreateOrReplace(string name, string xml)
        {
            CheckName(name);
            Directory.CreateDirectory(_workDir);
            string file = Path.Combine(_workDir, "hm-task.xml");
            try
            {
                File.WriteAllText(file, xml, Encoding.Unicode); // UTF-16 with byte order mark, as Task Scheduler expects
                var r = ProcessRunner.Run("schtasks.exe", new[] { "/create", "/tn", name, "/xml", file, "/f" }, TimeoutMs);
                if (r.TimedOut || r.ExitCode != 0) throw new InvalidOperationException("The task could not be created.");
            }
            finally
            {
                try { File.Delete(file); } catch (Exception) { /* leftover is removed by Clean or Uninstall with the folder */ }
            }
        }
    }

    public sealed class ServiceStore : IServiceStore
    {
        public IReadOnlyList<string> DriverNames()
        {
            var names = new List<string>();
            var r = ProcessRunner.Run("sc.exe", new[] { "query", "type=", "driver", "state=", "all" }, 30000);
            if (r.TimedOut) return names;
            foreach (string raw in r.Output.Split('\n'))
            {
                string line = raw.Trim();
                const string tag = "SERVICE_NAME:";
                if (line.StartsWith(tag, StringComparison.OrdinalIgnoreCase)) names.Add(line.Substring(tag.Length).Trim());
            }
            return names;
        }
    }

    public sealed class AclStore : IAclStore
    {
        public string GetSddl(string dir) =>
            new DirectoryInfo(dir).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

        // Administrators and SYSTEM: full control. Users: read and execute. Nothing inherited from above.
        public void LockToAdmins(string dir)
        {
            var di = new DirectoryInfo(dir);
            DirectorySecurity sec = di.GetAccessControl();
            sec.SetAccessRuleProtection(true, false);
            foreach (FileSystemAccessRule old in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                sec.RemoveAccessRuleSpecific(old);
            const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier("S-1-5-32-544"), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier("S-1-5-18"), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier("S-1-5-32-545"), FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
            di.SetAccessControl(sec);
        }
    }

    // PawnIO is the driver the sensor library needs for CPU temperature, power and core clocks. It is detected through the
    // uninstall entry its own installer writes (64-bit registry view) and installed with winget.
    public sealed class DriverPackageStore : IDriverPackageStore
    {
        private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
        private const int InstallTimeoutMs = 600000;

        public bool PawnIoInstalled()
        {
            using RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? key = hklm.OpenSubKey(UninstallKey);
            return key != null;
        }

        public bool InstallPawnIo()
        {
            var r = ProcessRunner.Run("winget.exe", new[]
            {
                "install", "--id", Names.PawnIoId, "--exact", "--source", "winget", "--silent",
                "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
            }, InstallTimeoutMs);
            return !r.TimedOut && r.ExitCode == 0;
        }
    }

    public static class Elevation
    {
        public static bool IsElevated()
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public static string CurrentUserSid()
        {
            using var id = WindowsIdentity.GetCurrent();
            return id.User?.Value ?? "";
        }
    }
}
