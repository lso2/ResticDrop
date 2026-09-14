using System;
using System.Windows;
using ResticDrop.Models;

namespace ResticDrop.UI
{
    /// <summary>
    /// Everything one snapshot records, with its paths as a list.
    ///
    /// A snapshot of six source folders puts six absolute paths in one grid
    /// cell, and that cell truncates. The list here shows all of them.
    /// </summary>
    public partial class SnapshotWindow : Window
    {
        private SnapshotInfo _snapshot;

        public SnapshotWindow()
        {
            InitializeComponent();
        }

        /// <summary>Opens the details for one snapshot. entries is the indexed file count, or zero.</summary>
        public static void Show(Window owner, SnapshotInfo snapshot, int entries)
        {
            if (snapshot == null) return;

            var w = new SnapshotWindow { Owner = owner, _snapshot = snapshot };
            w.HeadText.Text = "Snapshot " + snapshot.ShortId;
            w.TimeText.Text = snapshot.Time.ToLocalTime().ToString("dddd, d MMMM yyyy, HH:mm:ss");
            w.IdText.Text = snapshot.Id;
            w.HostText.Text = snapshot.Host;
            w.TagsText.Text = snapshot.TagList.Count == 0 ? "None" : snapshot.Tags;
            w.EntryText.Text = entries > 0 ? entries.ToString("N0") + " files and directories" : "Not listed yet";
            w.PathHeader.Text = "Paths, " + snapshot.PathCount;
            w.PathList.ItemsSource = snapshot.PathList;
            w.ShowDialog();
        }

        private void CopyId_Click(object sender, RoutedEventArgs e)
        {
            Copy(_snapshot.Id);
        }

        private void CopyPaths_Click(object sender, RoutedEventArgs e)
        {
            Copy(string.Join(Environment.NewLine, _snapshot.PathList));
        }

        private static void Copy(string text)
        {
            try { Clipboard.SetText(text ?? ""); }
            catch { /* another process holds the clipboard */ }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
