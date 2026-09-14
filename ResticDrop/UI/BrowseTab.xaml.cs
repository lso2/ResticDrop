using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ResticDrop.Models;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// Snapshots and the files inside the selected one, as a file manager that
    /// opens one directory at a time.
    ///
    /// The whole snapshot is listed once and indexed by path, and the listing is
    /// cached on disk against the snapshot id. Opening a folder afterward
    /// touches no network.
    /// </summary>
    public partial class BrowseTab : UserControl
    {
        private List<SnapshotInfo> _snapshots = new List<SnapshotInfo>();
        private SnapshotInfo _snapshot;
        private SnapshotIndex _index;
        private string _path = SnapshotIndex.Root;

        private readonly List<string> _history = new List<string>();
        private int _historyAt = -1;

        private string _wantSnapshotId;
        private string _wantPath;

        /// <summary>Which page one pane mode is showing.</summary>
        private bool _showFiles;

        public BrowseTab()
        {
            InitializeComponent();
            FileGrid.SelectionChanged += (s, e) => UpdateButtons();
            ApplyView();
        }

        // ============================================================== layout

        private void View_Changed(object sender, RoutedEventArgs e)
        {
            if (PaneHost == null) return;
            ApplyView();
        }

        /// <summary>
        /// Places the two panes for the chosen view. One pane shows a single
        /// page at a time, stacked puts snapshots over files, side by side puts
        /// them in two columns.
        /// </summary>
        private void ApplyView()
        {
            var single = ViewFull.IsChecked == true;
            var side = ViewSide.IsChecked == true;

            ToSnapshotsBtn.Visibility = single ? Visibility.Visible : Visibility.Collapsed;

            if (side)
            {
                TopRow.Height = new GridLength(1, GridUnitType.Star);
                GapRow.Height = new GridLength(0);
                BottomRow.Height = new GridLength(0);
                LeftColumn.Width = new GridLength(420);
                GapColumn.Width = new GridLength(14);
                RightColumn.Width = new GridLength(1, GridUnitType.Star);

                Place(SnapPane, 0, 0, 1);
                Place(FilePane, 0, 2, 1);
                SnapPane.Visibility = Visibility.Visible;
                FilePane.Visibility = Visibility.Visible;
                return;
            }

            LeftColumn.Width = new GridLength(1, GridUnitType.Star);
            GapColumn.Width = new GridLength(0);
            RightColumn.Width = new GridLength(0);

            if (single)
            {
                TopRow.Height = new GridLength(1, GridUnitType.Star);
                GapRow.Height = new GridLength(0);
                BottomRow.Height = new GridLength(0);

                Place(SnapPane, 0, 0, 3);
                Place(FilePane, 0, 0, 3);

                SnapPane.Visibility = _showFiles ? Visibility.Collapsed : Visibility.Visible;
                FilePane.Visibility = _showFiles ? Visibility.Visible : Visibility.Collapsed;
                return;
            }

            TopRow.Height = new GridLength(168);
            GapRow.Height = new GridLength(14);
            BottomRow.Height = new GridLength(1, GridUnitType.Star);

            Place(SnapPane, 0, 0, 3);
            Place(FilePane, 2, 0, 3);
            SnapPane.Visibility = Visibility.Visible;
            FilePane.Visibility = Visibility.Visible;
        }

        private static void Place(UIElement element, int row, int column, int columnSpan)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            Grid.SetColumnSpan(element, columnSpan);
        }

        private void ToSnapshots_Click(object sender, RoutedEventArgs e)
        {
            _showFiles = false;
            ApplyView();
            SnapGrid.Focus();
        }

        // ============================================================ snapshots

        /// <summary>
        /// Reads the snapshot list. The selected snapshot and the open folder
        /// are remembered and restored once the list comes back.
        /// </summary>
        public void Refresh()
        {
            _wantSnapshotId = _snapshot == null ? _wantSnapshotId : _snapshot.Id;
            _wantPath = _path;

            var profile = AppState.Active;
            if (string.IsNullOrWhiteSpace(SettingsStore.BuildRepoUri(profile)))
            {
                Status("Configure the repository first.", "TextSecondary");
                return;
            }

            RefreshBtn.IsEnabled = false;
            Status("Reading snapshots...", "TextSecondary");

            Task.Factory.StartNew(() =>
            {
                try
                {
                    var list = ResticQuery.Snapshots(profile);
                    Dispatcher.Invoke(new Action(() =>
                    {
                        _snapshots = list;
                        ApplyFilter();
                        RefreshBtn.IsEnabled = true;
                        SnapCount.Text = list.Count + (list.Count == 1 ? " snapshot" : " snapshots");
                        Status(list.Count == 0
                            ? "No snapshots yet. One is written when a backup finishes."
                            : "", "TextSecondary");
                        Reselect();
                    }));
                    Prefetch(profile, list);
                }
                catch (Exception ex)
                {
                    var msg = ex.Message;
                    Dispatcher.Invoke(new Action(() =>
                    {
                        RefreshBtn.IsEnabled = true;
                        Status(msg, "FailColor");
                    }));
                }
            });
        }

        /// <summary>
        /// Lists the newest snapshot in the background so the first click on it
        /// reads the cache. A snapshot already cached costs nothing here.
        /// </summary>
        private static void Prefetch(Profile profile, List<SnapshotInfo> list)
        {
            if (list.Count == 0) return;
            var newest = list[0].Id;
            if (ListingCache.Has(newest)) return;

            try { ResticQuery.ListSnapshot(profile, newest); }
            catch { /* the click path reports its own failure */ }
        }

        private void Reselect()
        {
            if (_wantSnapshotId != null)
            {
                foreach (SnapshotInfo s in SnapGrid.Items)
                {
                    if (s.Id == _wantSnapshotId) { SnapGrid.SelectedItem = s; return; }
                }
            }
            if (SnapGrid.Items.Count > 0) SnapGrid.SelectedIndex = 0;
        }

        private void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            Refresh();
        }

        private void SnapSearch_Changed(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = SnapSearch.Text.Length == 0
                ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            var term = SnapSearch.Text.Trim();
            var shown = term.Length == 0
                ? _snapshots
                : _snapshots.Where(s => Matches(s, term)).ToList();

            SnapGrid.ItemsSource = null;
            SnapGrid.ItemsSource = shown;
        }

        private static bool Matches(SnapshotInfo s, string term)
        {
            return Contains(s.TimeLocal, term) || Contains(s.ShortId, term)
                || Contains(s.Host, term) || Contains(s.Tags, term) || Contains(s.Paths, term);
        }

        private static bool Contains(string value, string term)
        {
            return (value ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void SnapGrid_RightDown(object sender, MouseButtonEventArgs e)
        {
            var row = ItemsControl.ContainerFromElement(SnapGrid, e.OriginalSource as DependencyObject) as DataGridRow;
            if (row != null) row.IsSelected = true;
        }

        /// <summary>
        /// Opens the files of the double clicked snapshot, the way a folder
        /// opens. Selection alone never switches the page, so the pane cannot
        /// collapse between the two clicks of this gesture.
        /// </summary>
        private void SnapGrid_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SnapGrid.SelectedItem == null) return;
            if (ViewFull.IsChecked != true) return;

            _showFiles = true;
            ApplyView();
            FileGrid.Focus();
        }

        private void SnapMenu_Details(object sender, RoutedEventArgs e)
        {
            var snapshot = SnapGrid.SelectedItem as SnapshotInfo;
            if (snapshot == null) return;

            var entries = _snapshot != null && _snapshot.Id == snapshot.Id && _index != null
                ? _index.Count : 0;
            SnapshotWindow.Show(Window.GetWindow(this), snapshot, entries);
        }

        private void SnapMenu_CopyId(object sender, RoutedEventArgs e)
        {
            var snapshot = SnapGrid.SelectedItem as SnapshotInfo;
            if (snapshot == null) return;
            try { Clipboard.SetText(snapshot.Id); Status("Copied " + snapshot.ShortId, "TextSecondary"); }
            catch (Exception ex) { Status(ex.Message, "FailColor"); }
        }

        // ================================================================= files

        private void SnapGrid_Changed(object sender, SelectionChangedEventArgs e)
        {
            _snapshot = SnapGrid.SelectedItem as SnapshotInfo;
            _index = null;
            _history.Clear();
            _historyAt = -1;
            FileGrid.ItemsSource = null;
            UpdateButtons();
            if (_snapshot == null) return;

            var profile = AppState.Active;
            var id = _snapshot.Id;
            var cached = ListingCache.Has(id);
            Status(cached
                ? "Opening " + _snapshot.ShortId + "..."
                : "Listing " + _snapshot.ShortId + " for the first time...", "TextSecondary");

            Task.Factory.StartNew(() =>
            {
                try
                {
                    var index = ResticQuery.ListSnapshot(profile, id);
                    Dispatcher.Invoke(new Action(() =>
                    {
                        if (_snapshot == null || _snapshot.Id != id) return;   // selection moved on
                        _index = index;
                        GoTo(_wantPath ?? SnapshotIndex.Root);
                        _wantPath = null;
                        Status(index.Count.ToString("N0") + " entries"
                             + (cached ? ", from cache" : "")
                             + (ViewFull.IsChecked == true && !_showFiles
                                ? ". Double click the snapshot to open it." : ""),
                             "TextSecondary");
                    }));
                }
                catch (Exception ex)
                {
                    var msg = ex.Message;
                    Dispatcher.Invoke(new Action(() => Status(msg, "FailColor")));
                }
            });
        }

        /// <summary>Opens a folder and records it in the history.</summary>
        private void GoTo(string path)
        {
            var target = Normalize(path);
            if (_historyAt >= 0 && _historyAt < _history.Count && _history[_historyAt] == target)
            {
                Navigate(target);
                return;
            }

            if (_historyAt < _history.Count - 1)
            {
                _history.RemoveRange(_historyAt + 1, _history.Count - _historyAt - 1);
            }
            _history.Add(target);
            _historyAt = _history.Count - 1;
            Navigate(target);
        }

        private string Normalize(string path)
        {
            var target = SnapshotIndex.Normalize(path);
            return _index != null && _index.Has(target) ? target : SnapshotIndex.Root;
        }

        /// <summary>Shows a folder without touching the history.</summary>
        private void Navigate(string path)
        {
            if (_index == null) return;

            _path = Normalize(path);
            PathText.Text = "Current path: " + _path;
            UpBtn.IsEnabled = _path != SnapshotIndex.Root;
            BackBtn.IsEnabled = _historyAt > 0;
            ForwardBtn.IsEnabled = _historyAt >= 0 && _historyAt < _history.Count - 1;

            ShowRows();
        }

        private void ShowRows()
        {
            if (_index == null) return;

            var rows = _index.Children(_path);
            var term = FileFilter.Text.Trim();
            if (term.Length > 0)
            {
                rows = rows.Where(n => Contains(n.Name, term)).ToList();
            }

            FileGrid.ItemsSource = null;
            FileGrid.ItemsSource = rows;
            if (FileGrid.Items.Count > 0) FileGrid.ScrollIntoView(FileGrid.Items[0]);
            UpdateButtons();
        }

        private void FileFilter_Changed(object sender, TextChangedEventArgs e)
        {
            FilterHint.Visibility = FileFilter.Text.Length == 0
                ? Visibility.Visible : Visibility.Collapsed;
            ShowRows();
        }

        private void UpBtn_Click(object sender, RoutedEventArgs e)
        {
            GoTo(SnapshotIndex.ParentOf(_path));
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (_historyAt <= 0) return;
            _historyAt--;
            Navigate(_history[_historyAt]);
        }

        private void Forward_Click(object sender, RoutedEventArgs e)
        {
            if (_historyAt >= _history.Count - 1) return;
            _historyAt++;
            Navigate(_history[_historyAt]);
        }

        private void FileGrid_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var node = FileGrid.SelectedItem as FileNode;
            if (node == null) return;

            if (node.IsDirectory) GoTo(node.Path);
            else Menu_Preview(sender, e);
        }

        /// <summary>Right click selects the row under the cursor first.</summary>
        private void FileGrid_RightDown(object sender, MouseButtonEventArgs e)
        {
            var row = ItemsControl.ContainerFromElement(FileGrid, e.OriginalSource as DependencyObject) as DataGridRow;
            if (row != null) row.IsSelected = true;
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var node in Rows()) node.IsChecked = true;
            UpdateButtons();
        }

        private void ClearSel_Click(object sender, RoutedEventArgs e)
        {
            if (_index == null) return;
            foreach (var node in _index.Children(SnapshotIndex.Root)) Uncheck(node);
            UpdateButtons();
        }

        private void Uncheck(FileNode node)
        {
            node.IsChecked = false;
            foreach (var child in _index.Children(node.Path)) Uncheck(child);
        }

        private List<FileNode> Rows()
        {
            return FileGrid.ItemsSource as List<FileNode> ?? new List<FileNode>();
        }

        private List<FileNode> Checked()
        {
            var found = new List<FileNode>();
            if (_index == null) return found;
            Collect(SnapshotIndex.Root, found);
            return found;
        }

        private void Collect(string path, List<FileNode> into)
        {
            foreach (var node in _index.Children(path))
            {
                if (node.IsChecked) into.Add(node);
                if (node.IsDirectory) Collect(node.Path, into);
            }
        }

        private void UpdateButtons()
        {
            var node = FileGrid.SelectedItem as FileNode;
            var isFile = node != null && !node.IsDirectory;

            PreviewBtn.IsEnabled = isFile;
            CompareBtn.IsEnabled = isFile;
            RestoreAllBtn.IsEnabled = _snapshot != null && _index != null;
            RestoreSelBtn.IsEnabled = _index != null && Checked().Count > 0;
        }

        // =============================================== preview and compare

        private void Menu_Open(object sender, RoutedEventArgs e)
        {
            var node = FileGrid.SelectedItem as FileNode;
            if (node == null) return;
            if (node.IsDirectory) GoTo(node.Path);
            else Menu_Preview(sender, e);
        }

        private void Menu_Preview(object sender, RoutedEventArgs e)
        {
            Extract(false);
        }

        private void Menu_Compare(object sender, RoutedEventArgs e)
        {
            Extract(true);
        }

        /// <summary>
        /// Pulls one file out of the snapshot into a temp folder, then hands it
        /// to Windows or to the compare window. The progress window owns the
        /// dump and stops it on request.
        /// </summary>
        private void Extract(bool compare)
        {
            var node = FileGrid.SelectedItem as FileNode;
            if (node == null || node.IsDirectory || _snapshot == null) return;

            var profile = AppState.Active;
            var id = _snapshot.Id;
            var path = node.Path;
            var temp = TempFileFor(id, node.Name);
            var job = new DumpJob();

            string produced;
            try
            {
                produced = ProgressWindow.Execute(Window.GetWindow(this), node.Name, node.Size, job,
                    () => job.Run(profile, id, path, temp));
            }
            catch (Exception ex)
            {
                Status(ex.Message, "FailColor");
                return;
            }

            if (produced == null)
            {
                Status("Stopped. The partial copy was removed.", "TextSecondary");
                return;
            }

            if (compare)
            {
                Status("", "TextSecondary");
                PreviewWindow.Show(Window.GetWindow(this), path, produced, true);
                return;
            }

            OpenNatively(produced);
        }

        /// <summary>Hands the extracted copy to whatever Windows opens it with.</summary>
        private void OpenNatively(string file)
        {
            try
            {
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                Status("Opened " + Path.GetFileName(file) + " from " + Path.GetDirectoryName(file),
                       "TextSecondary");
            }
            catch (Exception ex)
            {
                Status(ex.Message, "FailColor");
            }
        }

        private static string TempFileFor(string snapshotId, string name)
        {
            var folder = Path.Combine(Path.GetTempPath(), "ResticDrop", snapshotId.Substring(0, 8));
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, name);
        }

        private void Menu_CopyPath(object sender, RoutedEventArgs e)
        {
            var node = FileGrid.SelectedItem as FileNode;
            if (node == null) return;
            try { Clipboard.SetText(node.Path); Status("Copied " + node.Path, "TextSecondary"); }
            catch (Exception ex) { Status(ex.Message, "FailColor"); }
        }

        // =============================================================== restore

        private void Menu_RestoreOne(object sender, RoutedEventArgs e)
        {
            var node = FileGrid.SelectedItem as FileNode;
            if (node == null) return;
            StartRestore(new List<string> { node.Path }, node.Name);
        }

        private void RestoreChecked_Click(object sender, RoutedEventArgs e)
        {
            var picked = Checked().Select(n => n.Path).ToList();
            if (picked.Count == 0) return;
            StartRestore(picked, picked.Count + (picked.Count == 1 ? " item" : " items"));
        }

        private void RestoreAll_Click(object sender, RoutedEventArgs e)
        {
            StartRestore(null, "the whole snapshot");
        }

        private void StartRestore(List<string> paths, string label)
        {
            if (_snapshot == null) return;

            var plan = RestoreWindow.Ask(Window.GetWindow(this), label, paths);
            if (plan == null) return;

            var profile = AppState.Active;
            var id = _snapshot.Id;

            RestoreSelBtn.IsEnabled = false;
            RestoreAllBtn.IsEnabled = false;
            Status("Restoring into " + plan.Target + "...", "TextSecondary");

            Task.Factory.StartNew(() =>
            {
                var note = "";
                try
                {
                    if (plan.CopyAside && plan.Existing.Count > 0)
                    {
                        var copied = RestorePlan.CopyAside(plan.Target, plan.Existing, plan.AsideFolder);
                        note = copied + " existing files copied to " + plan.AsideFolder + ". ";
                    }

                    ResticQuery.Restore(profile, id, paths, plan.Target);
                    var done = note + "restic reported the restore into " + plan.Target + " complete.";
                    Dispatcher.Invoke(new Action(() =>
                    {
                        UpdateButtons();
                        Status(done, "DoneColor");
                    }));
                }
                catch (Exception ex)
                {
                    var msg = note + ex.Message;
                    Dispatcher.Invoke(new Action(() =>
                    {
                        UpdateButtons();
                        Status(msg, "FailColor");
                    }));
                }
            });
        }

        private void Status(string text, string brushKey)
        {
            BrowseStatus.Text = text;
            BrowseStatus.ToolTip = string.IsNullOrEmpty(text) ? null : text;
            BrowseStatus.Foreground = (Brush)FindResource(brushKey);
        }
    }
}
