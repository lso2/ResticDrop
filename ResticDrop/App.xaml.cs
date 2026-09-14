using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using ResticDrop.Models;
using ResticDrop.Services;
using ResticDrop.UI;

namespace ResticDrop
{
    /// <summary>
    /// Application entry point.
    ///
    /// Two modes. With no arguments the window opens. With --run "name" the
    /// scheduled backup of that name runs with no window and the process exits,
    /// which is how Windows Task Scheduler invokes it.
    ///
    /// The window is created here rather than through StartupUri, because a
    /// StartupUri opens a window before OnStartup can decide against one.
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var scheduleName = ScheduleArgument(e.Args);
            if (scheduleName != null)
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var code = RunHeadless(scheduleName);
                Shutdown(code);
                return;
            }

            DispatcherUnhandledException += (s, args) =>
            {
                MessageBox.Show(args.Exception.ToString(), "ResticDrop error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                MessageBox.Show(Convert.ToString(args.ExceptionObject), "ResticDrop error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            };

            new MainWindow().Show();
        }

        /// <summary>The name after --run, or null when the flag is absent.</summary>
        private static string ScheduleArgument(string[] args)
        {
            for (var i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--run", StringComparison.OrdinalIgnoreCase)) continue;
                return i + 1 < args.Length ? args[i + 1] : "";
            }
            return null;
        }

        /// <summary>
        /// Runs one schedule to completion and records the result. Every exit
        /// path writes a history entry, so a scheduled run that failed before
        /// reaching restic is still visible in the History tab.
        /// </summary>
        private static int RunHeadless(string name)
        {
            var schedule = ScheduleStore.ByName(name);
            if (schedule == null)
            {
                Log(name, "", "Failed", 0, "", "No schedule named " + name + " in schedules.json");
                return 2;
            }

            if (!schedule.Enabled)
            {
                Log(name, schedule.ProfileName, "Skipped", 0, "", "The schedule is disabled.");
                return 0;
            }

            var profile = AppState.Settings.ByName(schedule.ProfileName);
            if (profile == null)
            {
                Log(name, schedule.ProfileName, "Failed", 0, "",
                    "No profile named " + schedule.ProfileName + " in settings.json");
                return 3;
            }

            var paths = schedule.Paths ?? new List<string>();
            if (paths.Count == 0)
            {
                Log(name, profile.Name, "Failed", 0, "", "The schedule has no paths.");
                return 4;
            }

            var runner = new ResticRunner();
            var finished = new ManualResetEvent(false);
            ResticResult result = null;

            runner.Finished += r => { result = r; finished.Set(); };

            try
            {
                runner.Start(paths, schedule.Name, profile, schedule.Excludes);
            }
            catch (Exception ex)
            {
                // The usual cause is restic missing from the PATH of the account
                // the task runs under.
                Log(name, profile.Name, "Failed", 0, "", ex.Message);
                return 5;
            }

            finished.WaitOne();

            if (result == null)
            {
                Log(name, profile.Name, "Failed", 0, "", "restic exited without reporting a result.");
                return 6;
            }

            var ok = result.ExitCode == 0;
            Log(name, profile.Name, ok ? "Done" : "Failed",
                result.DataAdded, result.SnapshotId,
                ok ? "" : (string.IsNullOrEmpty(result.LastError)
                            ? "restic exited with code " + result.ExitCode
                            : result.LastError));

            return ok ? 0 : 1;
        }

        private static void Log(string scheduleName, string profileName, string status,
                                long bytes, string snapshotId, string error)
        {
            HistoryStore.Append(HistoryStore.Entry(
                profileName ?? "", scheduleName, "", scheduleName,
                status, bytes, snapshotId, error));
        }
    }
}
