using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Controls;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>One row in the stored list.</summary>
    public class StoredRow
    {
        public string Path { get; set; }
        public string Size { get; set; }
    }

    /// <summary>
    /// What a running transfer is doing right now.
    ///
    /// A queue row alone reports a percentage that barely moves across a
    /// hundred thousand small files, which reads as a stall rather than as
    /// progress. Two meters and a list of what has just been stored make the
    /// difference between slow and stopped visible without waiting.
    /// </summary>
    public partial class TransferMonitor : UserControl
    {
        private const int MaxRows = 300;

        /// <summary>Rate is averaged over this window so it does not flicker.</summary>
        private static readonly TimeSpan RateWindow = TimeSpan.FromSeconds(12);

        /// <summary>Status lines a named file may go quiet for before another
        /// file that is plainly moving takes the row.</summary>
        private const int QuietLimit = 4;

        private readonly ObservableCollection<StoredRow> _rows = new ObservableCollection<StoredRow>();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly OffsetWatch _watch = new OffsetWatch();

        /// <summary>Last read position of each open file, to tell which is moving.</summary>
        private readonly Dictionary<string, long> _seen =
            new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        private long _markBytes;
        private long _markNet;
        private TimeSpan _markAt;
        private double _rate;
        private double _netRate;
        private long _stored;

        private string _shown = "";
        private int _quiet;
        private string _sizePath = "";
        private long _sizeValue;

        public TransferMonitor()
        {
            InitializeComponent();
            ItemList.ItemsSource = _rows;
            Reset();
        }

        public void Reset()
        {
            _rows.Clear();
            _seen.Clear();
            _watch.Clear();

            _markBytes = 0;
            _markNet = 0;
            _markAt = _clock.Elapsed;
            _rate = 0;
            _netRate = 0;
            _stored = 0;

            _shown = "";
            _quiet = 0;
            _sizePath = "";
            _sizeValue = 0;

            ReadRate.Text = "Waiting for restic";
            NetRate.Text = "";
            TimeLeft.Text = "";
            FileCount.Text = "";
            ByteCount.Text = "";
            BytePercent.Text = "";
            ByteBar.Value = 0;

            FileText.Text = "";
            FileNote.Text = "";
            FileBytes.Text = "";
            FilePercent.Text = "";
            FileBar.Value = 0;

            StoredHeader.Text = "Stored";
        }

        /// <summary>Called for every status line restic emits.</summary>
        public void Show(ResticProgress p, bool paused, long networkBytes, int processId)
        {
            if (p == null) return;

            ByteCount.Text = AppState.Bytes(p.BytesDone) + " / " + AppState.Bytes(p.TotalBytes);
            BytePercent.Text = Percent(p.PercentDone * 100.0);
            ByteBar.Value = Clamp(p.PercentDone * 100.0);

            FileCount.Text = p.TotalFiles > 0
                ? Count(p.FilesDone) + " / " + Count(p.TotalFiles) + " files"
                : Count(p.FilesDone) + " files";

            Track(p.BytesDone, networkBytes);
            ShowRate(p, paused);
            ShowFile(p, paused, processId);
        }

        /// <summary>Called once per file restic finishes.</summary>
        public void Add(ResticItem item)
        {
            if (item.Unchanged) return;          // nothing was sent for these
            if (item.Path.EndsWith("/")) return; // directory entries carry no bytes

            _stored++;
            _rows.Insert(0, new StoredRow
            {
                Path = Windows(item.Path),
                Size = item.Bytes > 0 ? AppState.Bytes(item.Bytes) : ""
            });

            while (_rows.Count > MaxRows) _rows.RemoveAt(_rows.Count - 1);
            StoredHeader.Text = "Stored   " + Count(_stored) + " files this run";
        }

        // ----------------------------------------------------------- file

        /// <summary>
        /// The file restic is reading, and how far into it.
        ///
        /// restic names the files it has open but never says how far into one it
        /// has got, so the position comes from Windows, which holds the read
        /// offset of every open handle. Those offsets jump forward in bursts and
        /// then hold while the upload drains a buffer already several files
        /// ahead, so a bar that sits still is reporting the transfer rather than
        /// the reading.
        /// </summary>
        private void ShowFile(ResticProgress p, bool paused, int processId)
        {
            var open = Open(p);
            if (open.Count == 0)
            {
                _shown = "";
                _quiet = 0;
                _seen.Clear();

                FileText.Text = paused ? "Paused" : "Looking for the next file";
                FileNote.Text = "";
                FileBytes.Text = "";
                FilePercent.Text = "";
                FileBar.Value = 0;
                return;
            }

            var offsets = _watch.Read(processId, open);
            var path = Pick(open, offsets);

            _shown = path;
            FileText.Text = path;

            var size = Size(path);
            long at;
            var known = offsets.TryGetValue(path, out at);

            if (known && size > 0)
            {
                if (at > size) at = size;
                FileBytes.Text = AppState.Bytes(at) + " / " + AppState.Bytes(size);
                FilePercent.Text = Percent(at * 100.0 / size);
                FileBar.Value = Clamp(at * 100.0 / size);
            }
            else
            {
                FileBytes.Text = size > 0 ? AppState.Bytes(size) : "";
                FilePercent.Text = "";
                FileBar.Value = 0;
            }

            FileNote.Text = Note(open.Count, known);
        }

        private string Note(int openCount, bool known)
        {
            if (!known && _watch.Ready) return "position unavailable";
            if (openCount > 1) return "and " + (openCount - 1) + " more open";
            return "";
        }

        /// <summary>The open paths in the spelling Windows uses for them.</summary>
        private static List<string> Open(ResticProgress p)
        {
            var open = new List<string>();
            if (p.CurrentFiles == null) return open;

            foreach (var f in p.CurrentFiles)
            {
                var w = Windows(f);
                if (w.Length > 0 && !Has(open, w)) open.Add(w);
            }
            return open;
        }

        /// <summary>
        /// Which open file to name. restic reads several at once, so the one
        /// whose position moved most since the last look is the one being worked
        /// on. Once named it keeps the row until restic closes it, because a row
        /// that swaps files every second cannot be read. The exception is a
        /// named file that has gone quiet while another is plainly moving.
        /// </summary>
        private string Pick(List<string> open, Dictionary<string, long> offsets)
        {
            string busiest = null;
            long most = 0;
            long movedShown = 0;

            foreach (var path in open)
            {
                long at;
                if (!offsets.TryGetValue(path, out at)) continue;

                long was;
                var moved = _seen.TryGetValue(path, out was) ? at - was : 0;
                _seen[path] = at;

                if (Same(path, _shown)) movedShown = moved;
                if (moved > most) { most = moved; busiest = path; }
            }

            Forget(open);

            if (_shown.Length == 0 || !Has(open, _shown))
            {
                _quiet = 0;
                return busiest ?? open[0];
            }

            _quiet = movedShown > 0 ? 0 : _quiet + 1;

            if (_quiet >= QuietLimit && busiest != null && !Same(busiest, _shown))
            {
                _quiet = 0;
                return busiest;
            }
            return _shown;
        }

        /// <summary>Drops the positions of files restic has closed.</summary>
        private void Forget(List<string> open)
        {
            if (_seen.Count <= open.Count) return;

            var gone = new List<string>();
            foreach (var key in _seen.Keys)
            {
                if (!Has(open, key)) gone.Add(key);
            }
            foreach (var key in gone) _seen.Remove(key);
        }

        /// <summary>
        /// The file's size on disk, asked once. The named file keeps the row
        /// until restic closes it, so one answer covers every status line about
        /// it and the disk is not touched per line.
        /// </summary>
        private long Size(string path)
        {
            if (Same(path, _sizePath)) return _sizeValue;

            _sizePath = path;
            try { _sizeValue = new System.IO.FileInfo(path).Length; }
            catch { _sizeValue = 0; }
            return _sizeValue;
        }

        // ----------------------------------------------------------- rate

        private void Track(long bytesDone, long networkBytes)
        {
            var now = _clock.Elapsed;
            var span = now - _markAt;
            if (span < RateWindow) return;

            var moved = bytesDone - _markBytes;
            _rate = moved > 0 ? moved / span.TotalSeconds : 0;
            _markBytes = bytesDone;

            if (networkBytes > 0)
            {
                var sent = networkBytes - _markNet;
                _netRate = sent > 0 && _markNet > 0 ? sent / span.TotalSeconds : _netRate;
                _markNet = networkBytes;
            }

            _markAt = now;
        }

        /// <summary>
        /// Two rates, because they differ and the difference is the answer to
        /// why a backup that reports megabytes a second finishes no faster.
        /// restic's own figure counts source bytes read, which races ahead
        /// wherever content is already stored, while the network figure is what
        /// left the machine.
        /// </summary>
        private void ShowRate(ResticProgress p, bool paused)
        {
            if (paused)
            {
                // The reassurance goes in the cell the network rate leaves
                // empty during a pause, which is the one with room for it.
                ReadRate.Text = "Paused";
                NetRate.Text = "restic keeps its place";
                TimeLeft.Text = "";
                return;
            }

            // The windowed rate needs two samples, so the average over the run
            // so far stands in until then rather than showing nothing.
            var rate = _rate;
            if (rate <= 0 && p.SecondsElapsed > 0 && p.BytesDone > 0)
            {
                rate = (double)p.BytesDone / p.SecondsElapsed;
            }

            if (rate <= 0)
            {
                ReadRate.Text = "Starting";
                NetRate.Text = "";
                TimeLeft.Text = "";
                return;
            }

            ReadRate.Text = AppState.Bytes((long)rate) + "/s read";
            NetRate.Text = _netRate > 0 ? AppState.Bytes((long)_netRate) + "/s to the server" : "";

            var left = p.SecondsRemaining > 0
                ? p.SecondsRemaining
                : (p.TotalBytes > p.BytesDone ? (long)((p.TotalBytes - p.BytesDone) / rate) : 0);

            TimeLeft.Text = left > 0 ? Span(left) + " left" : "";
        }

        // ----------------------------------------------------------- text

        private static string Percent(double pct)
        {
            return Clamp(pct).ToString("0.0", CultureInfo.InvariantCulture) + " %";
        }

        private static double Clamp(double pct)
        {
            if (double.IsNaN(pct) || pct < 0) return 0;
            return pct > 100 ? 100 : pct;
        }

        private static string Count(long n)
        {
            return n.ToString("N0", CultureInfo.CurrentCulture);
        }

        private static string Span(long seconds)
        {
            if (seconds < 90) return seconds + " seconds";
            if (seconds < 5400) return Math.Round(seconds / 60.0) + " minutes";
            if (seconds < 172800) return Math.Round(seconds / 3600.0, 1) + " hours";
            return Math.Round(seconds / 86400.0, 1) + " days";
        }

        private static bool Has(List<string> list, string value)
        {
            foreach (var s in list)
            {
                if (Same(s, value)) return true;
            }
            return false;
        }

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// restic names a path as /D/folder/file, which is the form its own
        /// commands take. The window shows the Windows spelling instead, since
        /// that is what the person dropped and what the file offsets are keyed
        /// by.
        /// </summary>
        private static string Windows(string resticPath)
        {
            if (string.IsNullOrEmpty(resticPath)) return "";

            var s = resticPath.Replace('/', '\\');
            if (s.Length >= 3 && s[0] == '\\' && char.IsLetter(s[1]) && s[2] == '\\')
            {
                s = s.Substring(1, 1) + ":" + s.Substring(2);
            }
            return s.TrimEnd('\\');
        }
    }
}
