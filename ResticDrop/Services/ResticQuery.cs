using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>
    /// The read side of restic: listing snapshots, listing files inside one, and
    /// restoring a selection.
    ///
    /// restic mount would give a browsable drive, and it needs FUSE, which
    /// Windows does not have. Everything here goes through restic ls instead,
    /// which needs no driver and nothing to unmount when the app closes.
    ///
    /// Every call blocks, so callers run them off the UI thread.
    /// </summary>
    public static class ResticQuery
    {
        private static ProcessStartInfo Psi(Profile p, string arguments)
        {
            var psi = new ProcessStartInfo
            {
                FileName = ResticPath.Exe(),
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["RESTIC_REPOSITORY"] = SettingsStore.BuildRepoUri(p);
            psi.EnvironmentVariables["RESTIC_PASSWORD"] = SettingsStore.Unprotect(p.RepoPassEnc);
            return psi;
        }

        private static string Run(Profile p, string arguments)
        {
            Process started;
            try
            {
                started = Process.Start(Psi(p, arguments));
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new Exception(ResticRunner.Explain(ex));
            }

            using (var proc = started)
            {
                var stdout = proc.StandardOutput.ReadToEnd();
                var stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (proc.ExitCode != 0)
                {
                    var err = (stderr + stdout).Trim();
                    var lines = err.Split('\n');
                    throw new Exception(lines.Length > 0 ? lines[lines.Length - 1].Trim() : "restic failed");
                }
                return stdout;
            }
        }

        // ------------------------------------------------------------- snapshots

        private static readonly Regex RxId = new Regex("\"id\":\"([0-9a-f]+)\"", RegexOptions.Compiled);
        private static readonly Regex RxTime = new Regex("\"time\":\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex RxHost = new Regex("\"hostname\":\"([^\"]*)\"", RegexOptions.Compiled);
        private static readonly Regex RxTags = new Regex("\"tags\":\\[([^\\]]*)\\]", RegexOptions.Compiled);
        private static readonly Regex RxPaths = new Regex("\"paths\":\\[([^\\]]*)\\]", RegexOptions.Compiled);

        public static List<SnapshotInfo> Snapshots(Profile p)
        {
            var json = Run(p, "snapshots --json");
            var list = new List<SnapshotInfo>();

            foreach (var obj in SplitTopLevelObjects(json))
            {
                var id = RxId.Match(obj);
                if (!id.Success) continue;

                DateTime t;
                var time = RxTime.Match(obj);
                DateTime.TryParse(time.Success ? time.Groups[1].Value : "",
                    CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out t);

                var info = new SnapshotInfo
                {
                    Id = id.Groups[1].Value,
                    Time = t,
                    Host = Group(RxHost, obj)
                };
                info.TagList.AddRange(Items(Group(RxTags, obj)));
                info.PathList.AddRange(Items(Group(RxPaths, obj)));
                list.Add(info);
            }

            list.Sort((a, b) => b.Time.CompareTo(a.Time));
            return list;
        }

        // ----------------------------------------------------------------- files

        /// <summary>
        /// Lists a whole snapshot and returns it indexed by parent directory.
        ///
        /// restic ls emits one JSON object per line, each carrying a full path.
        /// The index is built from those paths in one pass. Opening a directory
        /// afterward is a dictionary lookup with no further call to restic.
        /// </summary>
        public static SnapshotIndex ListSnapshot(Profile p, string snapshotId)
        {
            return ListSnapshot(p, snapshotId, true);
        }

        public static SnapshotIndex ListSnapshot(Profile p, string snapshotId, bool useCache)
        {
            var output = useCache ? ListingCache.Read(snapshotId) : null;
            if (output == null)
            {
                output = Run(p, "ls " + snapshotId + " --json");
                ListingCache.Write(snapshotId, output);
            }

            var index = new SnapshotIndex();

            foreach (var line in output.Split('\n'))
            {
                var node = LsLineParser.Parse(line);
                if (node != null) index.Add(node);
            }

            index.Sort();
            return index;
        }

        // --------------------------------------------------------------- restore

        /// <summary>
        /// Restores from a snapshot into a folder. Each selected path is passed
        /// as its own include, which is how restic scopes a partial restore. A
        /// null selection restores the whole snapshot.
        /// </summary>
        public static string Restore(Profile p, string snapshotId, IEnumerable<string> paths, string target)
        {
            var sb = new StringBuilder();
            sb.Append("restore ").Append(snapshotId);
            sb.Append(" --target \"").Append(target.TrimEnd('\\')).Append('"');

            if (paths != null)
            {
                var any = false;
                foreach (var path in paths)
                {
                    any = true;
                    sb.Append(" --include \"").Append(path).Append('"');
                }
                if (!any) throw new Exception("Nothing selected to restore.");
            }

            return Run(p, sb.ToString());
        }

        // --------------------------------------------------------------- helpers

        private static string Group(Regex rx, string s)
        {
            var m = rx.Match(s);
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>
        /// Splits the inside of a JSON string array into its values, dropping
        /// the quotes and resolving the escapes.
        /// </summary>
        private static List<string> Items(string inner)
        {
            var found = new List<string>();
            if (string.IsNullOrWhiteSpace(inner)) return found;

            foreach (var piece in inner.Split(','))
            {
                var value = Unescape(piece.Trim().Trim('"')).Trim();
                if (value.Length > 0) found.Add(value);
            }
            return found;
        }

        private static string Unescape(string s)
        {
            return s.Replace("\\\\", "\\").Replace("\\\"", "\"").Replace("\\/", "/");
        }

        /// <summary>
        /// Splits a JSON array into its top level objects by brace depth outside
        /// strings. Matching on a field name breaks whenever restic renames one.
        /// </summary>
        public static List<string> SplitTopLevelObjects(string json)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(json)) return result;

            int depth = 0, start = -1;
            bool inString = false, escaped = false;

            for (var i = 0; i < json.Length; i++)
            {
                var c = json[i];
                if (escaped) { escaped = false; continue; }
                if (c == '\\' && inString) { escaped = true; continue; }
                if (c == '"') { inString = !inString; continue; }
                if (inString) continue;

                if (c == '{')
                {
                    if (depth == 0) start = i;
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0 && start >= 0)
                    {
                        result.Add(json.Substring(start, i - start + 1));
                        start = -1;
                    }
                }
            }
            return result;
        }
    }
}
