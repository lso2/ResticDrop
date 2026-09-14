using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ResticDrop.Models;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// The drop queue.
    ///
    /// Queue items run one at a time, each becoming its own restic snapshot
    /// tagged with the item name, so the snapshot list reads as a record of what
    /// was dropped and when. Dropping more while a transfer runs appends to the
    /// queue without interrupting it.
    /// </summary>
    public partial class TransferTab : UserControl
    {
        private readonly ObservableCollection<QueueItem> _queue = new ObservableCollection<QueueItem>();
        private readonly ResticRunner _runner = new ResticRunner();
        private QueueItem _active;
        private bool _running;

        /// <summary>Raised when the queue needs a tab switch, carrying the index.</summary>
        public event Action<int> RequestTab;

        public TransferTab()
        {
            InitializeComponent();

            QueueGrid.ItemsSource = _queue;
            _runner.Progress += OnProgress;
            _runner.Finished += OnFinished;
            StatusText.Text = "Drop folders to begin";

            LoadSkips();
            AppState.Changed += LoadSkips;   // a profile switch brings its own list
        }

        // --------------------------------------------------------------- skips

        /// <summary>
        /// The button carries the count so a closed panel still says how many
        /// patterns are in force, which matters when a queue is left running
        /// overnight on the strength of what it was told to leave out.
        /// </summary>
        private void LoadSkips()
        {
            var list = AppState.Active.ExcludeList();
            TbSkip.Text = string.Join(Environment.NewLine, list);
            SetSkipCaption(list.Count);
        }

        private void SetSkipCaption(int count)
        {
            SkipBtn.Content = (SkipPanel.Visibility == Visibility.Visible ? "Hide" : "Show")
                            + " what gets skipped   " + count + " patterns";
        }

        private void SaveSkips()
        {
            var lines = TbSkip.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var list = new System.Collections.Generic.List<string>();
            foreach (var line in lines)
            {
                var t = line.Trim();
                if (t.Length > 0 && !list.Contains(t)) list.Add(t);
            }

            AppState.Active.Excludes = list;
            SettingsStore.Save(AppState.Settings);
            SetSkipCaption(list.Count);
        }

        private void TbSkip_LostFocus(object sender, RoutedEventArgs e) { SaveSkips(); }

        private void SkipBtn_Click(object sender, RoutedEventArgs e)
        {
            if (SkipPanel.Visibility == Visibility.Visible)
            {
                SaveSkips();   // closing the panel is the other way editing ends
                SkipPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                SkipPanel.Visibility = Visibility.Visible;
            }
            SetSkipCaption(AppState.Active.ExcludeList().Count);
        }

        public bool IsRunning { get { return _runner.IsRunning; } }

        public void CancelAll()
        {
            _runner.Cancel();
        }

        // --------------------------------------------------------- drag and drop

        private void DropZone_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
                ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void DropZone_DragEnter(object sender, DragEventArgs e)
        {
            DropZone.BorderBrush = (Brush)FindResource("AccentBrush");
            DropZone.Background = (Brush)FindResource("CardBackground");
        }

        private void DropZone_DragLeave(object sender, DragEventArgs e)
        {
            ResetDropZone();
        }

        private void DropZone_Drop(object sender, DragEventArgs e)
        {
            ResetDropZone();
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            foreach (var p in paths)
            {
                // The same path queued twice while still pending uploads twice
                // for no gain.
                if (_queue.Any(q => q.Path == p && q.Status == "Queued")) continue;
                _queue.Add(new QueueItem(p));
            }
            StatusText.Text = _queue.Count + " items";
        }

        private void ResetDropZone()
        {
            DropZone.BorderBrush = (Brush)FindResource("DropBorder");
            DropZone.Background = (Brush)FindResource("PanelBackground");
        }

        // ------------------------------------------------------------ transfers

        private void StartBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_running) return;

            if (string.IsNullOrWhiteSpace(SettingsStore.BuildRepoUri(AppState.Active)))
            {
                StatusText.Text = "Configure the repository first";
                var h = RequestTab;
                if (h != null) h(4);
                return;
            }
            if (!_queue.Any(q => q.Status == "Queued"))
            {
                StatusText.Text = "Nothing queued";
                return;
            }

            _running = true;
            StartBtn.IsEnabled = false;
            StopBtn.IsEnabled = true;
            StartNext();
        }

        private void StopBtn_Click(object sender, RoutedEventArgs e)
        {
            StatusText.Text = "Stopping";
            _runner.Cancel();
        }

        private void RemoveBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in QueueGrid.SelectedItems.Cast<QueueItem>().ToList())
            {
                if (item.Status == "Running") continue;   // cancel it rather than orphan the process
                _queue.Remove(item);
            }
            StatusText.Text = _queue.Count + " items";
        }

        private void ClearBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _queue.Where(q => q.Status == "Done"
                                                || q.Status == "Failed"
                                                || q.Status == "Stopped").ToList())
            {
                _queue.Remove(item);
            }
            StatusText.Text = _queue.Count + " items";
        }

        private void StartNext()
        {
            _active = _queue.FirstOrDefault(q => q.Status == "Queued");
            if (_active == null)
            {
                _running = false;
                StartBtn.IsEnabled = true;
                StopBtn.IsEnabled = false;
                StatusText.Text = "Queue finished";
                return;
            }

            _active.Status = "Running";
            StatusText.Text = "Uploading " + _active.Name;

            try
            {
                _runner.Start(new[] { _active.Path }, _active.Name,
                              AppState.Active, AppState.Active.ExcludeList());
            }
            catch (Exception ex)
            {
                // The usual cause is restic missing from PATH.
                _active.Status = "Failed";
                _active.Detail = ex.Message;
                Log(_active, "Failed", 0, "", ex.Message);
                _active = null;
                StartNext();
            }
        }

        private void OnProgress(ResticProgress p)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_active == null) return;
                _active.Percent = Math.Round(p.PercentDone * 100, 1);
                _active.Detail = string.Format("{0} of {1}, {2}/{3} files",
                    AppState.Bytes(p.BytesDone), AppState.Bytes(p.TotalBytes),
                    p.FilesDone, p.TotalFiles);
            }));
        }

        private void OnFinished(ResticResult r)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_active != null)
                {
                    if (r.Cancelled)
                    {
                        _active.Status = "Stopped";
                        Log(_active, "Stopped", r.DataAdded, r.SnapshotId, "");
                    }
                    else if (r.ExitCode == 0)
                    {
                        _active.Status = "Done";
                        _active.Percent = 100;
                        _active.Detail = string.Format("{0} added, snapshot {1}",
                            AppState.Bytes(r.DataAdded), Short(r.SnapshotId));
                        Log(_active, "Done", r.DataAdded, r.SnapshotId, "");
                    }
                    else
                    {
                        _active.Status = "Failed";
                        _active.Detail = string.IsNullOrEmpty(r.LastError)
                            ? "restic exited with code " + r.ExitCode
                            : r.LastError;
                        Log(_active, "Failed", r.DataAdded, r.SnapshotId, _active.Detail);
                    }
                    _active = null;
                }

                if (r.Cancelled)
                {
                    _running = false;
                    StartBtn.IsEnabled = true;
                    StopBtn.IsEnabled = false;
                    StatusText.Text = "Stopped";
                }
                else
                {
                    StartNext();
                }
            }));
        }

        private static string Short(string id)
        {
            return string.IsNullOrEmpty(id) ? "" : (id.Length >= 8 ? id.Substring(0, 8) : id);
        }

        private static void Log(QueueItem item, string status, long bytes, string snapshot, string error)
        {
            HistoryStore.Append(HistoryStore.Entry(
                AppState.Active.Name, "Manual", item.Path, item.Name,
                status, bytes, snapshot, error));
        }
    }
}
