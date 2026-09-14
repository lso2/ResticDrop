using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// The snapshot copy of a file, on its own or beside the copy on disk.
    ///
    /// The snapshot copy arrives as a temp file written by restic dump. The disk
    /// copy is read from the path the snapshot recorded, translated back to a
    /// Windows path. Scrolling one pane moves the other, and matching lines sit
    /// on the same row.
    /// </summary>
    public partial class PreviewWindow : Window
    {
        private const int BinaryProbe = 8192;
        private bool _syncing;

        public PreviewWindow()
        {
            InitializeComponent();
        }

        public static void Show(Window owner, string snapshotPath, string dumpedFile, bool compare)
        {
            var w = new PreviewWindow { Owner = owner };
            w.Title = compare ? "Compare" : "Preview";
            w.PathText.Text = snapshotPath;
            w.Load(snapshotPath, dumpedFile, compare);
            w.ShowDialog();
        }

        private void Load(string snapshotPath, string dumpedFile, bool compare)
        {
            var size = new FileInfo(dumpedFile).Length;

            if (IsBinary(dumpedFile))
            {
                LeftLines.ItemsSource = TextDiff.Plain(
                    "This file is not text." + Environment.NewLine +
                    size.ToString("N0") + " bytes." + Environment.NewLine +
                    "The snapshot copy was written to " + dumpedFile);
                ShowSinglePane();
                SummaryText.Text = "Binary file, " + size.ToString("N0") + " bytes";
                return;
            }

            var snapshotText = File.ReadAllText(dumpedFile);

            if (!compare)
            {
                LeftLines.ItemsSource = TextDiff.Plain(snapshotText);
                ShowSinglePane();
                SummaryText.Text = TextDiff.Split(snapshotText).Length + " lines, "
                                 + size.ToString("N0") + " bytes";
                return;
            }

            var local = LocalPathOf(snapshotPath);
            RightHeader.Text = "On disk now: " + local;

            if (!File.Exists(local))
            {
                LeftLines.ItemsSource = TextDiff.Plain(snapshotText);
                RightLines.ItemsSource = TextDiff.Plain("No file at " + local);
                SummaryText.Text = "Nothing on disk at that path";
                return;
            }

            var diskText = File.ReadAllText(local);

            if (TextDiff.TooLong(snapshotText, diskText))
            {
                LeftLines.ItemsSource = TextDiff.Plain(snapshotText);
                RightLines.ItemsSource = TextDiff.Plain(diskText);
                SummaryText.Text = "Both sides shown without line marking. One side passes "
                                 + TextDiff.MaxLines + " lines.";
                return;
            }

            List<DiffLine> left, right;
            TextDiff.Compare(snapshotText, diskText, out left, out right);
            LeftLines.ItemsSource = left;
            RightLines.ItemsSource = right;

            var changed = 0;
            foreach (var line in left) { if (line.State != "Same") changed++; }
            foreach (var line in right) { if (line.State == "Added") changed++; }

            SummaryText.Text = changed == 0
                ? "The two copies are identical"
                : changed + " differing lines";
        }

        private void ShowSinglePane()
        {
            RightPane.Visibility = Visibility.Collapsed;
            RightHeader.Visibility = Visibility.Collapsed;
            RightColumn.Width = new GridLength(0);
        }

        /// <summary>
        /// Turns a snapshot path back into a Windows path. restic records
        /// D:\Projects\x.txt as /D/Projects/x.txt, so the first segment is the
        /// drive letter.
        /// </summary>
        public static string LocalPathOf(string snapshotPath)
        {
            var p = (snapshotPath ?? "").Replace('/', '\\').TrimStart('\\');
            if (p.Length >= 2 && char.IsLetter(p[0]) && (p.Length == 1 || p[1] == '\\'))
            {
                return p[0] + ":" + p.Substring(1);
            }
            return p;
        }

        private static bool IsBinary(string file)
        {
            try
            {
                using (var stream = File.OpenRead(file))
                {
                    var buffer = new byte[BinaryProbe];
                    var read = stream.Read(buffer, 0, buffer.Length);
                    for (var i = 0; i < read; i++)
                    {
                        if (buffer[i] == 0) return true;
                    }
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        // Scrolling one pane moves the other, so matching rows stay aligned.

        private void LeftScroll_Changed(object sender, ScrollChangedEventArgs e)
        {
            if (_syncing) return;
            _syncing = true;
            RightScroll.ScrollToVerticalOffset(LeftScroll.VerticalOffset);
            RightScroll.ScrollToHorizontalOffset(LeftScroll.HorizontalOffset);
            _syncing = false;
        }

        private void RightScroll_Changed(object sender, ScrollChangedEventArgs e)
        {
            if (_syncing) return;
            _syncing = true;
            LeftScroll.ScrollToVerticalOffset(RightScroll.VerticalOffset);
            LeftScroll.ScrollToHorizontalOffset(RightScroll.HorizontalOffset);
            _syncing = false;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
