using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.Serialization;

namespace ResticDrop.Models
{
    /// <summary>One finished backup, manual or scheduled.</summary>
    [DataContract]
    public class HistoryEntry
    {
        [DataMember] public string When { get; set; }        // round trip "o" format
        [DataMember] public string Profile { get; set; }
        [DataMember] public string Source { get; set; }      // Manual, or the schedule name
        [DataMember] public string Path { get; set; }
        [DataMember] public string Tag { get; set; }
        [DataMember] public string Status { get; set; }      // Done, Failed, Stopped
        [DataMember] public long Bytes { get; set; }
        [DataMember] public string SnapshotId { get; set; }
        [DataMember] public string Error { get; set; }

        public string WhenLocal
        {
            get
            {
                DateTime t;
                return DateTime.TryParse(When, out t)
                    ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : When;
            }
        }

        public string Added
        {
            get
            {
                if (Bytes >= 1073741824) return (Bytes / 1073741824.0).ToString("N1") + " GB";
                if (Bytes >= 1048576) return (Bytes / 1048576.0).ToString("N1") + " MB";
                return (Bytes / 1024.0).ToString("N0") + " KB";
            }
        }

        public string Detail
        {
            get { return string.IsNullOrEmpty(Error) ? SnapshotId : Error; }
        }
    }

    /// <summary>
    /// A recurring backup. The app writes a matching Windows Task Scheduler
    /// entry that invokes ResticDrop.exe with --run, so runs survive reboots and
    /// missed windows without the app being open.
    /// </summary>
    [DataContract]
    public class Schedule : INotifyPropertyChanged
    {
        private bool _enabled = true;

        [DataMember] public string Name { get; set; }
        [DataMember] public string ProfileName { get; set; }
        [DataMember] public List<string> Paths { get; set; }
        [DataMember] public List<string> Excludes { get; set; }

        /// <summary>Minutes, Hourly or Daily.</summary>
        [DataMember] public string Frequency { get; set; }

        /// <summary>Interval for Minutes and Hourly.</summary>
        [DataMember] public int Every { get; set; }

        /// <summary>HH:mm for Daily.</summary>
        [DataMember] public string TimeOfDay { get; set; }

        [DataMember]
        public bool Enabled
        {
            get { return _enabled; }
            set { _enabled = value; Raise("Enabled"); }
        }

        public static Schedule Create(string name, string profile)
        {
            return new Schedule
            {
                Name = name,
                ProfileName = profile,
                Paths = new List<string>(),
                Excludes = new List<string> { "node_modules", ".gradle", "build", "*.tmp" },
                Frequency = "Daily",
                Every = 15,
                TimeOfDay = "02:00",
                Enabled = true
            };
        }

        public string Summary
        {
            get
            {
                var when = Frequency == "Daily" ? "Daily at " + TimeOfDay
                         : Frequency == "Hourly" ? "Every " + Every + " hours"
                         : "Every " + Every + " minutes";
                var n = Paths == null ? 0 : Paths.Count;
                return when + ", " + n + (n == 1 ? " path" : " paths");
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Raise(string n)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(n));
        }
    }

    /// <summary>
    /// One row in the snapshot list.
    ///
    /// Tags and paths are kept as lists, and the grid columns read the joined
    /// form. The details window reads the lists.
    /// </summary>
    public class SnapshotInfo
    {
        public SnapshotInfo()
        {
            TagList = new List<string>();
            PathList = new List<string>();
        }

        public string Id { get; set; }
        public string ShortId { get { return Id != null && Id.Length >= 8 ? Id.Substring(0, 8) : Id; } }
        public DateTime Time { get; set; }
        public string TimeLocal { get { return Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm"); } }
        public string Host { get; set; }

        public List<string> TagList { get; private set; }
        public List<string> PathList { get; private set; }

        public string Tags { get { return string.Join(", ", TagList); } }
        public string Paths { get { return string.Join("   ", PathList); } }
        public string PathCount
        {
            get { return PathList.Count + (PathList.Count == 1 ? " path" : " paths"); }
        }
    }

    /// <summary>
    /// One file or directory inside a snapshot, as one row of the file list.
    ///
    /// IsChecked drives the checkbox column, and it raises change notification
    /// so the selection count updates without rebuilding the grid.
    /// </summary>
    public class FileNode : INotifyPropertyChanged
    {
        private bool _checked;

        public string Name { get; set; }
        public string Path { get; set; }
        public bool IsDirectory { get; set; }
        public long Size { get; set; }
        public DateTime Modified { get; set; }

        public bool IsChecked
        {
            get { return _checked; }
            set { _checked = value; Raise("IsChecked"); }
        }

        public string SizeText
        {
            get
            {
                if (IsDirectory) return "";
                if (Size >= 1073741824) return (Size / 1073741824.0).ToString("N1") + " GB";
                if (Size >= 1048576) return (Size / 1048576.0).ToString("N1") + " MB";
                if (Size >= 1024) return (Size / 1024.0).ToString("N0") + " KB";
                return Size + " B";
            }
        }

        public string TypeText { get { return IsDirectory ? "Directory" : "File"; } }

        public string ModifiedText
        {
            get { return Modified == DateTime.MinValue ? "" : Modified.ToLocalTime().ToString("yyyy-MM-dd HH:mm"); }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Raise(string n)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(n));
        }
    }
}
