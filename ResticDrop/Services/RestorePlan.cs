using System;
using System.Collections.Generic;
using System.IO;

namespace ResticDrop.Services
{
    /// <summary>
    /// Works out where a restore will land and copies anything already there
    /// out of the way first.
    ///
    /// restic rebuilds the original absolute path under the target folder, so a
    /// restore into a folder that already holds those paths overwrites them. The
    /// copy aside turns that into a recoverable step.
    /// </summary>
    public static class RestorePlan
    {
        /// <summary>
        /// The local path restic will write for one snapshot path. A snapshot
        /// path of /D/Projects/app under a target of C:\recovered becomes
        /// C:\recovered\D\Projects\app.
        /// </summary>
        public static string DestinationOf(string target, string snapshotPath)
        {
            var relative = (snapshotPath ?? "").Replace('/', '\\').TrimStart('\\');
            return Path.Combine(target, relative);
        }

        /// <summary>Destinations that already exist on disk.</summary>
        public static List<string> ExistingAt(string target, IEnumerable<string> snapshotPaths)
        {
            var found = new List<string>();
            foreach (var p in snapshotPaths)
            {
                var dest = DestinationOf(target, p);
                if (File.Exists(dest) || Directory.Exists(dest)) found.Add(dest);
            }
            return found;
        }

        /// <summary>Marks the folders this class creates, so a copy never recurses into one.</summary>
        public const string AsidePrefix = "_before-restore-";

        /// <summary>
        /// Top level entries already in the target. Used when the whole snapshot
        /// is restored and no individual paths were picked.
        /// </summary>
        public static List<string> ExistingInFolder(string target)
        {
            var found = new List<string>();
            if (!Directory.Exists(target)) return found;

            foreach (var entry in Directory.GetFileSystemEntries(target))
            {
                var name = Path.GetFileName(entry);
                if (name.StartsWith(AsidePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                found.Add(entry);
            }
            return found;
        }

        /// <summary>The folder a copy aside would create, named for the moment.</summary>
        public static string AsideFolder(string target)
        {
            return Path.Combine(target, AsidePrefix + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        }

        /// <summary>
        /// Copies each existing destination into the aside folder, keeping its
        /// position under the target. Returns the number of files copied.
        /// </summary>
        public static int CopyAside(string target, IEnumerable<string> existing, string asideFolder)
        {
            var copied = 0;
            var root = Path.GetFullPath(target);

            foreach (var source in existing)
            {
                var full = Path.GetFullPath(source);
                if (Path.GetFileName(full).StartsWith(AsidePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                var relative = full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    ? full.Substring(root.Length).TrimStart('\\')
                    : Path.GetFileName(full);

                var destination = Path.Combine(asideFolder, relative);

                if (Directory.Exists(full))
                {
                    copied += CopyTree(full, destination);
                }
                else if (File.Exists(full))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    File.Copy(full, destination, true);
                    copied++;
                }
            }
            return copied;
        }

        private static int CopyTree(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            var copied = 0;

            foreach (var file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
                copied++;
            }
            foreach (var dir in Directory.GetDirectories(source))
            {
                copied += CopyTree(dir, Path.Combine(destination, Path.GetFileName(dir)));
            }
            return copied;
        }
    }
}
