using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ResticDrop.Services
{
    /// <summary>
    /// Keeps the output of restic ls for a snapshot at
    /// %APPDATA%\ResticDrop\cache, compressed and keyed by snapshot id.
    ///
    /// A snapshot id is the hash of its content and never changes, so a cached
    /// listing never goes stale and needs no invalidation. The first listing of
    /// a large snapshot crosses the network once. Every later open reads a local
    /// file.
    /// </summary>
    public static class ListingCache
    {
        private const int MaxEntries = 40;

        public static string Folder
        {
            get { return Path.Combine(SettingsStore.Folder, "cache"); }
        }

        private static string PathFor(string snapshotId)
        {
            var safe = Safe(snapshotId);
            return Path.Combine(Folder, safe + ".ls.gz");
        }

        private static string Safe(string id)
        {
            var sb = new StringBuilder();
            foreach (var c in id ?? "")
            {
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "unknown";
        }

        public static bool Has(string snapshotId)
        {
            return File.Exists(PathFor(snapshotId));
        }

        /// <summary>The cached listing, or null when nothing is stored.</summary>
        public static string Read(string snapshotId)
        {
            var path = PathFor(snapshotId);
            try
            {
                if (!File.Exists(path)) return null;
                using (var file = File.OpenRead(path))
                using (var gzip = new GZipStream(file, CompressionMode.Decompress))
                using (var reader = new StreamReader(gzip, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch
            {
                // A truncated or unreadable cache file is the same as no cache.
                try { File.Delete(path); } catch { }
                return null;
            }
        }

        public static void Write(string snapshotId, string listing)
        {
            if (string.IsNullOrEmpty(listing)) return;
            try
            {
                Directory.CreateDirectory(Folder);
                using (var file = File.Create(PathFor(snapshotId)))
                using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
                using (var writer = new StreamWriter(gzip, new UTF8Encoding(false)))
                {
                    writer.Write(listing);
                }
                Prune();
            }
            catch
            {
                // A cache that cannot be written must never stop a listing.
            }
        }

        public static void Clear()
        {
            try { Directory.Delete(Folder, true); } catch { }
        }

        public static long Bytes()
        {
            try
            {
                if (!Directory.Exists(Folder)) return 0;
                long total = 0;
                foreach (var f in Directory.GetFiles(Folder, "*.ls.gz")) total += new FileInfo(f).Length;
                return total;
            }
            catch { return 0; }
        }

        /// <summary>Drops the oldest entries once the folder passes MaxEntries.</summary>
        private static void Prune()
        {
            try
            {
                var files = new DirectoryInfo(Folder).GetFiles("*.ls.gz");
                if (files.Length <= MaxEntries) return;

                Array.Sort(files, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
                for (var i = 0; i < files.Length - MaxEntries; i++)
                {
                    try { files[i].Delete(); } catch { }
                }
            }
            catch { }
        }
    }
}
