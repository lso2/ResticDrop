using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ResticDrop.Services
{
    /// <summary>One queue row as it is written to disk.</summary>
    [DataContract]
    public class QueueRecord
    {
        [DataMember] public string Path { get; set; }
        [DataMember] public string Status { get; set; }
        [DataMember] public string Profile { get; set; }

        /// <summary>True when the queue was mid-transfer as the app closed.</summary>
        [DataMember] public bool WasRunning { get; set; }
    }

    /// <summary>
    /// The pending queue at %APPDATA%\ResticDrop\queue.json.
    ///
    /// A backup interrupted partway leaves every uploaded pack in the repository
    /// and writes no snapshot, so running the same path again continues from
    /// what is already stored rather than starting over. Keeping the queue on
    /// disk is what lets the app offer that continuation after a close, a crash
    /// or a restart, instead of losing the list of what was still to come.
    /// </summary>
    public static class QueueStore
    {
        public static string FilePath
        {
            get { return Path.Combine(SettingsStore.Folder, "queue.json"); }
        }

        public static List<QueueRecord> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new List<QueueRecord>();
                using (var fs = File.OpenRead(FilePath))
                {
                    var ser = new DataContractJsonSerializer(typeof(List<QueueRecord>));
                    return (List<QueueRecord>)ser.ReadObject(fs) ?? new List<QueueRecord>();
                }
            }
            catch
            {
                return new List<QueueRecord>();
            }
        }

        public static void Save(List<QueueRecord> rows)
        {
            try
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                using (var fs = File.Create(FilePath))
                {
                    var ser = new DataContractJsonSerializer(typeof(List<QueueRecord>));
                    ser.WriteObject(fs, rows);
                }
            }
            catch
            {
                // A queue that cannot be written still uploads; only the
                // continuation after a restart is lost.
            }
        }

        public static void Clear()
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch { }
        }
    }
}
