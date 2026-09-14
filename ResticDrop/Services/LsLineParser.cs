using System;
using System.Globalization;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>
    /// Turns one line of restic ls output into a file row.
    ///
    /// A snapshot of forty thousand files is forty thousand lines, and regular
    /// expressions cost about two seconds over that. Scanning for each field by
    /// name with IndexOf does the same work in a fraction of it.
    /// </summary>
    public static class LsLineParser
    {
        private const string Marker = "\"struct_type\":\"node\"";

        public static FileNode Parse(string line)
        {
            if (line == null || line.Length < 24) return null;
            if (line.IndexOf(Marker, StringComparison.Ordinal) < 0) return null;

            var path = Text(line, "\"path\":\"");
            if (path == null) return null;

            var node = new FileNode
            {
                Path = SnapshotIndex.Normalize(path),
                Name = SnapshotIndex.LeafOf(path),
                IsDirectory = Text(line, "\"type\":\"") == "dir",
                Size = Number(line, "\"size\":"),
                Modified = Time(Text(line, "\"mtime\":\""))
            };
            return node;
        }

        /// <summary>
        /// The string value after a field name, with JSON escapes resolved.
        /// Returns null when the field is absent.
        /// </summary>
        private static string Text(string line, string field)
        {
            var at = line.IndexOf(field, StringComparison.Ordinal);
            if (at < 0) return null;

            var i = at + field.Length;
            var escaped = false;
            var start = i;

            while (i < line.Length)
            {
                var c = line[i];
                if (escaped) { escaped = false; i++; continue; }
                if (c == '\\') { escaped = true; i++; continue; }
                if (c == '"') break;
                i++;
            }
            if (i >= line.Length) return null;

            var raw = line.Substring(start, i - start);
            return raw.IndexOf('\\') < 0 ? raw : Unescape(raw);
        }

        private static long Number(string line, string field)
        {
            var at = line.IndexOf(field, StringComparison.Ordinal);
            if (at < 0) return 0;

            var i = at + field.Length;
            long value = 0;
            var any = false;

            while (i < line.Length && line[i] >= '0' && line[i] <= '9')
            {
                value = value * 10 + (line[i] - '0');
                any = true;
                i++;
            }
            return any ? value : 0;
        }

        /// <summary>
        /// restic writes RFC 3339, so the leading nineteen characters are read
        /// positionally. Anything shorter or malformed comes back unset.
        /// </summary>
        private static DateTime Time(string value)
        {
            if (value == null || value.Length < 19) return DateTime.MinValue;

            int year, month, day, hour, minute, second;
            if (!int.TryParse(value.Substring(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out year)) return DateTime.MinValue;
            if (!int.TryParse(value.Substring(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out month)) return DateTime.MinValue;
            if (!int.TryParse(value.Substring(8, 2), NumberStyles.None, CultureInfo.InvariantCulture, out day)) return DateTime.MinValue;
            if (!int.TryParse(value.Substring(11, 2), NumberStyles.None, CultureInfo.InvariantCulture, out hour)) return DateTime.MinValue;
            if (!int.TryParse(value.Substring(14, 2), NumberStyles.None, CultureInfo.InvariantCulture, out minute)) return DateTime.MinValue;
            if (!int.TryParse(value.Substring(17, 2), NumberStyles.None, CultureInfo.InvariantCulture, out second)) return DateTime.MinValue;

            try
            {
                return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Local);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        private static string Unescape(string s)
        {
            return s.Replace("\\\\", "\\").Replace("\\\"", "\"").Replace("\\/", "/");
        }
    }
}
