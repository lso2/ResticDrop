using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>
    /// Schedules at %APPDATA%\ResticDrop\schedules.json, mirrored into Windows
    /// Task Scheduler.
    ///
    /// Windows owns the timing, so the schedule keeps running with this app
    /// closed. The task is created under the current account with no stored
    /// password, which means it runs while that account is logged on and needs
    /// no administrator rights to install.
    ///
    /// A background service would need administrator rights, a second process
    /// and its own logging, and it would still have to decrypt a password that
    /// DPAPI ties to the interactive account.
    ///
    /// Each task invokes this executable with --run "name", so a scheduled backup
    /// writes to the same history as a manual one.
    /// </summary>
    public static class ScheduleStore
    {
        private const string Folder = "ResticDrop";

        public static string FilePath
        {
            get { return Path.Combine(SettingsStore.Folder, "schedules.json"); }
        }

        public static string ExePath
        {
            get { return Assembly.GetExecutingAssembly().Location; }
        }

        public static List<Schedule> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new List<Schedule>();
                using (var fs = File.OpenRead(FilePath))
                {
                    var ser = new DataContractJsonSerializer(typeof(List<Schedule>));
                    return (List<Schedule>)ser.ReadObject(fs) ?? new List<Schedule>();
                }
            }
            catch
            {
                return new List<Schedule>();
            }
        }

        public static void Save(List<Schedule> list)
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            using (var fs = File.Create(FilePath))
            {
                var ser = new DataContractJsonSerializer(typeof(List<Schedule>));
                ser.WriteObject(fs, list);
            }
        }

        public static Schedule ByName(string name)
        {
            foreach (var s in Load())
            {
                if (s.Name == name) return s;
            }
            return null;
        }

        // =================================================== Windows Task Scheduler

        private static string TaskName(Schedule s)
        {
            return "\\" + Folder + "\\" + s.Name;
        }

        /// <summary>
        /// Creates or replaces the Windows task for this schedule. Returns the
        /// text schtasks printed, which carries the reason on failure.
        /// </summary>
        public static string Register(Schedule s, out bool ok)
        {
            var action = "\"" + ExePath + "\" --run \"" + s.Name + "\"";

            var args = new StringBuilder();
            args.Append("/Create /F");
            args.Append(" /TN \"").Append(TaskName(s)).Append('"');
            args.Append(" /TR \"").Append(action.Replace("\"", "\\\"")).Append('"');

            if (s.Frequency == "Daily")
            {
                args.Append(" /SC DAILY /ST ").Append(string.IsNullOrEmpty(s.TimeOfDay) ? "02:00" : s.TimeOfDay);
            }
            else if (s.Frequency == "Hourly")
            {
                args.Append(" /SC HOURLY /MO ").Append(Math.Max(1, s.Every));
            }
            else
            {
                args.Append(" /SC MINUTE /MO ").Append(Math.Max(1, s.Every));
            }

            return RunSchtasks(args.ToString(), out ok);
        }

        public static string Unregister(Schedule s, out bool ok)
        {
            return RunSchtasks("/Delete /F /TN \"" + TaskName(s) + "\"", out ok);
        }

        public static string SetEnabled(Schedule s, bool enabled, out bool ok)
        {
            var verb = enabled ? "/Enable" : "/Disable";
            return RunSchtasks("/Change /TN \"" + TaskName(s) + "\" " + verb, out ok);
        }

        /// <summary>Runs the task now, without waiting for its next window.</summary>
        public static string RunNow(Schedule s, out bool ok)
        {
            return RunSchtasks("/Run /TN \"" + TaskName(s) + "\"", out ok);
        }

        public static string Query(Schedule s, out bool ok)
        {
            return RunSchtasks("/Query /TN \"" + TaskName(s) + "\" /FO LIST", out ok);
        }

        private static string RunSchtasks(string arguments, out bool ok)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            try
            {
                using (var p = Process.Start(psi))
                {
                    var stdout = p.StandardOutput.ReadToEnd();
                    var stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    ok = p.ExitCode == 0;
                    var text = (stdout + stderr).Trim();
                    return string.IsNullOrEmpty(text)
                        ? (ok ? "Done." : "schtasks exited with code " + p.ExitCode)
                        : text;
                }
            }
            catch (Exception ex)
            {
                ok = false;
                return ex.Message;
            }
        }
    }
}
