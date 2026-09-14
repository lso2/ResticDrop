using System.Windows;
using System.Windows.Controls;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// Every run the app has made, manual or scheduled, newest first.
    ///
    /// The repository records snapshots, so it has nothing to say about a run
    /// that failed before writing one. A scheduled backup that could not reach
    /// the server appears here and nowhere else.
    /// </summary>
    public partial class HistoryTab : UserControl
    {
        public HistoryTab()
        {
            InitializeComponent();
        }

        public void Refresh()
        {
            var all = HistoryStore.Load();
            LogGrid.ItemsSource = all;
            HistoryStatus.Text = all.Count == 0
                ? "No runs recorded yet"
                : all.Count + (all.Count == 1 ? " run" : " runs");
        }

        private void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            Refresh();
        }

        private void ClearBtn_Click(object sender, RoutedEventArgs e)
        {
            var answer = MessageBox.Show(
                "Clear the run log? Snapshots in the repository are untouched.",
                "ResticDrop", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            HistoryStore.Clear();
            Refresh();
        }
    }
}
