using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>
    /// The run log at %APPDATA%\ResticDrop\history.json.
    ///
    /// Snapshots already live in the repository, so this records the runs instead,
    /// including the failed ones that never produced a snapshot. A scheduled run
    /// that could not reach the server leaves no trace anywhere else.
    ///
    /// Appends are read, modify, write, which is safe because a scheduled run and
    /// the window never back up at the same moment. A conflict would cost one log
    /// line and no backup data.
    /// </summary>
    public static class HistoryStore
    {
        private const int MaxEntries = 2000;

        public static string FilePath
        {
            get { return Path.Combine(SettingsStore.Folder, "history.json"); }
        }

        public static List<HistoryEntry> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new List<HistoryEntry>();
                using (var fs = File.OpenRead(FilePath))
                {
                    var ser = new DataContractJsonSerializer(typeof(List<HistoryEntry>));
                    return (List<HistoryEntry>)ser.ReadObject(fs) ?? new List<HistoryEntry>();
                }
            }
            catch
            {
                return new List<HistoryEntry>();
            }
        }

        public static void Save(List<HistoryEntry> entries)
        {
            try
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                using (var fs = File.Create(FilePath))
                {
                    var ser = new DataContractJsonSerializer(typeof(List<HistoryEntry>));
                    ser.WriteObject(fs, entries);
                }
            }
            catch
            {
                // A log that cannot be written must never stop a backup.
            }
        }

        public static void Append(HistoryEntry e)
        {
            var all = Load();
            all.Insert(0, e);
            if (all.Count > MaxEntries) all.RemoveRange(MaxEntries, all.Count - MaxEntries);
            Save(all);
        }

        public static void Clear()
        {
            Save(new List<HistoryEntry>());
        }

        public static HistoryEntry Entry(string profile, string source, string path, string tag,
                                         string status, long bytes, string snapshotId, string error)
        {
            return new HistoryEntry
            {
                When = DateTime.UtcNow.ToString("o"),
                Profile = profile,
                Source = source,
                Path = path,
                Tag = tag,
                Status = status,
                Bytes = bytes,
                SnapshotId = snapshotId ?? "",
                Error = error ?? ""
            };
        }
    }
}
