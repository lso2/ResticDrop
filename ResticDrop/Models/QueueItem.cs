using System.ComponentModel;
using System.IO;

namespace ResticDrop.Models
{
    /// <summary>
    /// One dropped path waiting to be uploaded. Raises change notifications so
    /// the grid updates from the progress stream without being rebuilt, which
    /// would lose the selection and scroll position on every status line.
    /// </summary>
    public class QueueItem : INotifyPropertyChanged
    {
        private string _status = "Queued";
        private double _percent;
        private string _detail = "";
        private string _sizeText = "";
        private string _filesText = "";
        private long _bytes;
        private long _fileCount;

        public QueueItem(string path)
        {
            Path = path;
            Name = System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar));
            if (string.IsNullOrEmpty(Name)) Name = path;   // a bare drive root such as D:\
            IsFolder = Directory.Exists(path);
        }

        public string Path { get; private set; }
        public string Name { get; private set; }
        public bool IsFolder { get; private set; }

        /// <summary>Queued, Running, Done, Failed or Stopped.</summary>
        public string Status
        {
            get { return _status; }
            set { _status = value; Raise("Status"); }
        }

        public double Percent
        {
            get { return _percent; }
            set { _percent = value; Raise("Percent"); }
        }

        /// <summary>Bytes and file counts while running, then the snapshot id.</summary>
        public string Detail
        {
            get { return _detail; }
            set { _detail = value; Raise("Detail"); }
        }

        /// <summary>
        /// What the path holds once the skip list is applied, measured before
        /// the queue starts so a person can see the size of what they dropped
        /// rather than discovering it an hour into a transfer.
        /// </summary>
        public long Bytes
        {
            get { return _bytes; }
            set { _bytes = value; Raise("Bytes"); }
        }

        public long FileCount
        {
            get { return _fileCount; }
            set { _fileCount = value; Raise("FileCount"); }
        }

        public string SizeText
        {
            get { return _sizeText; }
            set { _sizeText = value; Raise("SizeText"); }
        }

        public string FilesText
        {
            get { return _filesText; }
            set { _filesText = value; Raise("FilesText"); }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Raise(string name)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
    }
}
