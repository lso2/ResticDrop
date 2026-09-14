using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ResticDrop.Services
{
    /// <summary>What a queued path holds once the skip list is applied.</summary>
    public class ScanResult
    {
        public long Bytes;
        public long Files;
        public bool Cancelled;
    }

    /// <summary>
    /// Counts what a queued path will actually send.
    ///
    /// The figure has to account for the skip list, because a source tree whose
    /// archive folders are excluded is a small fraction of its size on disk, and
    /// a queue showing the size on disk would misstate every estimate made from
    /// it. Junctions are not followed, matching restic, so a link into another
    /// drive is not counted twice.
    /// </summary>
    public static class PathScan
    {
        public static ScanResult Run(string root, IList<string> excludes, CancellationToken token)
        {
            var result = new ScanResult();
            var patterns = Compile(excludes);

            if (File.Exists(root))
            {
                if (!Excluded(Path.GetFileName(root), patterns))
                {
                    result.Bytes = Length(root);
                    result.Files = 1;
                }
                return result;
            }
            if (!Directory.Exists(root)) return result;

            var stack = new Stack<string>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                if (token.IsCancellationRequested) { result.Cancelled = true; return result; }

                var dir = stack.Pop();

                // One unreadable folder must not end the walk, so files and
                // subdirectories are enumerated separately and each guarded.
                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        if (Excluded(Path.GetFileName(file), patterns)) continue;
                        result.Bytes += Length(file);
                        result.Files++;
                    }
                }
                catch { }

                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        if (Excluded(Path.GetFileName(sub), patterns)) continue;
                        if (IsLink(sub)) continue;
                        stack.Push(sub);
                    }
                }
                catch { }
            }
            return result;
        }

        private static long Length(string file)
        {
            try { return new FileInfo(file).Length; }
            catch { return 0; }
        }

        private static bool IsLink(string dir)
        {
            try
            {
                return (new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint)
                       == FileAttributes.ReparsePoint;
            }
            catch { return true; }   // unreadable is safer skipped than walked
        }

        // ------------------------------------------------------------ patterns

        private static bool Excluded(string name, List<Regex> patterns)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (var rx in patterns)
            {
                if (rx.IsMatch(name)) return true;
            }
            return false;
        }

        /// <summary>
        /// Turns each skip pattern into a name matcher. A pattern carrying a
        /// separator addresses a location rather than a name, which this count
        /// leaves to restic itself.
        /// </summary>
        private static List<Regex> Compile(IList<string> excludes)
        {
            var list = new List<Regex>();
            if (excludes == null) return list;

            foreach (var raw in excludes)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;

                var p = raw.Trim();
                if (p.IndexOf('/') >= 0 || p.IndexOf('\\') >= 0) continue;

                try { list.Add(new Regex(ToRegex(p), RegexOptions.IgnoreCase | RegexOptions.Compiled)); }
                catch { }
            }
            return list;
        }

        private static string ToRegex(string glob)
        {
            var sb = new StringBuilder("^");
            foreach (var c in glob)
            {
                if (c == '*') sb.Append(".*");
                else if (c == '?') sb.Append('.');
                else sb.Append(Regex.Escape(c.ToString()));
            }
            return sb.Append('$').ToString();
        }
    }
}
