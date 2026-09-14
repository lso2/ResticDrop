using System;
using System.Windows;
using System.Windows.Controls;
using ResticDrop.Models;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// The shell around the six tabs.
    ///
    /// The header carries the repository line and the profile selector, because
    /// every tab acts on the selected profile and burying that choice inside
    /// Settings would hide which repository a transfer is about to write to.
    /// </summary>
    public partial class MainWindow : Window
    {
        private bool _loading = true;

        public MainWindow()
        {
            InitializeComponent();

            TabTransfer.RequestTab += index => Tabs.SelectedIndex = index;
            AppState.Changed += OnStateChanged;

            RefreshHeader();
            _loading = false;

            // A first run has nothing to connect to, so open where the work is.
            if (string.IsNullOrWhiteSpace(SettingsStore.BuildRepoUri(AppState.Active)))
            {
                Tabs.SelectedIndex = 5;
            }
        }

        private void OnStateChanged()
        {
            RefreshHeader();
        }

        private void RefreshHeader()
        {
            var wasLoading = _loading;
            _loading = true;

            CbProfile.ItemsSource = null;
            CbProfile.ItemsSource = AppState.Settings.Profiles;
            CbProfile.SelectedItem = AppState.Active;
            RepoLabel.Text = SettingsStore.DisplayUri(AppState.Active);

            _loading = wasLoading;
        }

        private void CbProfile_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;

            var chosen = CbProfile.SelectedItem as Profile;
            if (chosen == null || chosen.Name == AppState.Settings.ActiveProfile) return;

            AppState.SetActive(chosen.Name);
            TabSettings.ReloadProfiles();
            RefreshCurrentTab();
        }

        private void Tabs_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(e.OriginalSource, Tabs)) return;   // inner lists raise this too
            RefreshCurrentTab();
        }

        /// <summary>
        /// Each tab reads restic or disk when it comes forward, so a snapshot
        /// written since the app opened shows without a manual refresh.
        /// </summary>
        private void RefreshCurrentTab()
        {
            switch (Tabs.SelectedIndex)
            {
                case 1: TabBrowse.Refresh(); break;
                case 2: TabSchedule.Refresh(); break;
                case 3: TabHistory.Refresh(); break;
                case 4: TabSettings.ReloadProfiles(); break;
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (TabTransfer.IsRunning)
            {
                var answer = MessageBox.Show(
                    "A transfer is running. Close it?\r\n\r\n"
                    + "Every chunk already uploaded stays in the repository, and the "
                    + "queue is saved, so reopening ResticDrop offers to continue this "
                    + "item from where it stopped rather than starting it over.",
                    "ResticDrop", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer == MessageBoxResult.No) { e.Cancel = true; return; }

                // Saved before the cancel, so the row is still marked running.
                TabTransfer.SaveState();
                TabTransfer.CancelAll();
            }
            else
            {
                TabTransfer.SaveState();
            }

            AppState.Changed -= OnStateChanged;
            base.OnClosing(e);
        }
    }
}
