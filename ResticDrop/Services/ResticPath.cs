using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace ResticDrop.Services
{
    /// <summary>
    /// Finds restic.exe without trusting the PATH this process happened to
    /// inherit.
    ///
    /// A process started from Explorer, from a terminal, from Task Scheduler and
    /// from an installer each receive a different environment, so a lookup that
    /// only reads the inherited PATH works one day and reports restic missing
    /// the next while the file has not moved. The registry copies of PATH are
    /// the values Windows itself composes an environment from, which is why they
    /// are searched even when the inherited PATH has already failed.
    /// </summary>
    public static class ResticPath
    {
        private static string _found;

        /// <summary>
        /// The full path to restic.exe, or the bare name when nothing was found,
        /// so a failed launch still reports through the usual error path.
        /// </summary>
        public static string Exe()
        {
            if (!string.IsNullOrEmpty(_found)) return _found;

            foreach (var dir in Directories())
            {
                var candidate = Combine(dir, "restic.exe");
                if (candidate != null && File.Exists(candidate))
                {
                    _found = candidate;
                    return _found;
                }
            }
            return "restic";
        }

        /// <summary>True once a real file has been located.</summary>
        public static bool Resolved { get { return Exe() != "restic"; } }

        /// <summary>Clears the cache, for when a person installs restic and retries.</summary>
        public static void Forget() { _found = null; }

        /// <summary>Every place searched, in order, for the message shown on failure.</summary>
        public static List<string> Searched()
        {
            return Directories();
        }

        private static List<string> Directories()
        {
            var dirs = new List<string>();

            Add(dirs, Environment.GetEnvironmentVariable("PATH"));
            Add(dirs, Registry.GetValue(@"HKEY_CURRENT_USER\Environment", "PATH", null) as string);
            Add(dirs, Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Environment",
                "PATH", null) as string);

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var files = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            One(dirs, Combine(home, "bin"));
            One(dirs, Combine(home, ".local\\bin"));
            One(dirs, Combine(home, "scoop\\shims"));
            One(dirs, Combine(local, "Programs\\restic"));
            One(dirs, Combine(local, "Microsoft\\WinGet\\Links"));
            One(dirs, Combine(files, "restic"));
            One(dirs, "C:\\ProgramData\\chocolatey\\bin");

            return dirs;
        }

        private static void Add(List<string> dirs, string pathValue)
        {
            if (string.IsNullOrEmpty(pathValue)) return;
            foreach (var part in pathValue.Split(';')) One(dirs, part);
        }

        private static void One(List<string> dirs, string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;

            var trimmed = dir.Trim().Trim('"');
            if (trimmed.Length == 0) return;

            // A PATH entry can be malformed or hold variables that never
            // expanded, and neither should stop the search.
            try { trimmed = Environment.ExpandEnvironmentVariables(trimmed); }
            catch { return; }

            if (!dirs.Contains(trimmed)) dirs.Add(trimmed);
        }

        private static string Combine(string dir, string leaf)
        {
            try { return Path.Combine(dir, leaf); }
            catch { return null; }   // invalid characters in a stray PATH entry
        }
    }
}
