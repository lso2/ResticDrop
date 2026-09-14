using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ResticDrop.Models;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// The connection editor, one profile at a time.
    ///
    /// Selecting a different profile writes the form back into the profile it
    /// was showing before loading the new one, so a half typed change is not
    /// lost by switching.
    /// </summary>
    public partial class SettingsTab : UserControl
    {
        private bool _loading = true;
        private Profile _shown;

        public SettingsTab()
        {
            InitializeComponent();
            Loaded += (s, e) => ReloadProfiles();
        }

        // ------------------------------------------------------------- profiles

        public void ReloadProfiles()
        {
            _loading = true;

            CbProfile.ItemsSource = null;
            CbProfile.ItemsSource = AppState.Settings.Profiles;
            CbProfile.SelectedItem = AppState.Active;

            _shown = AppState.Active;
            PushToForm(_shown);
            DeleteProfileBtn.IsEnabled = AppState.Settings.Profiles.Count > 1;

            _loading = false;
        }

        private void CbProfile_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;

            var chosen = CbProfile.SelectedItem as Profile;
            if (chosen == null || chosen == _shown) return;

            PullFromForm(_shown);
            AppState.Settings.ActiveProfile = chosen.Name;
            AppState.Save();

            _shown = chosen;
            _loading = true;
            PushToForm(_shown);
            _loading = false;

            TestResult.Text = "";
        }

        private void NewProfile_Click(object sender, RoutedEventArgs e)
        {
            var name = PromptWindow.Ask(Window.GetWindow(this), "New profile",
                "Name for the new repository profile.", "", NameError);
            if (name == null) return;

            PullFromForm(_shown);

            var p = Profile.Create(name);
            AppState.Settings.Profiles.Add(p);
            AppState.Settings.ActiveProfile = name;
            AppState.Save();
            ReloadProfiles();
        }

        private void RenameProfile_Click(object sender, RoutedEventArgs e)
        {
            var current = _shown;
            if (current == null) return;

            var name = PromptWindow.Ask(Window.GetWindow(this), "Rename profile",
                "New name for this profile.", current.Name,
                v => v == current.Name ? null : NameError(v));
            if (name == null) return;

            current.Name = name;
            AppState.Settings.ActiveProfile = name;
            AppState.Save();
            ReloadProfiles();
        }

        private void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            var current = _shown;
            if (current == null || AppState.Settings.Profiles.Count <= 1) return;

            var answer = MessageBox.Show(
                "Remove the profile " + current.Name + "? The repository itself is untouched.",
                "ResticDrop", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            AppState.Settings.Profiles.Remove(current);
            AppState.Settings.ActiveProfile = AppState.Settings.Profiles[0].Name;
            AppState.Save();
            ReloadProfiles();
        }

        private static string NameError(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "A profile needs a name.";
            if (AppState.Settings.ByName(value) != null) return "That name is already in use.";
            return null;
        }

        // ----------------------------------------------------------------- form

        private void PushToForm(Profile p)
        {
            if (p == null) return;

            TbServer.Text = p.Server;
            TbPort.Text = p.Port;
            TbUser.Text = p.HttpUser;
            PbHttp.Password = SettingsStore.Unprotect(p.HttpPassEnc);
            PbRepo.Password = SettingsStore.Unprotect(p.RepoPassEnc);
            TbUri.Text = SettingsStore.Unprotect(p.RepoUriEnc);
            TbLimit.Text = p.LimitKiB.ToString();
            TbHost.Text = p.HostTag;

            ModeUri.IsChecked = p.UseUri;
            ModeFields.IsChecked = !p.UseUri;
            ApplyMode(p.UseUri);
        }

        private void PullFromForm(Profile p)
        {
            if (p == null) return;

            p.UseUri = ModeUri.IsChecked == true;
            p.RepoUriEnc = SettingsStore.Protect(TbUri.Text.Trim());

            p.Server = TbServer.Text.Trim();
            p.Port = TbPort.Text.Trim();
            p.HttpUser = TbUser.Text.Trim();
            p.HttpPassEnc = SettingsStore.Protect(PbHttp.Password);

            p.RepoPassEnc = SettingsStore.Protect(PbRepo.Password);
            p.HostTag = TbHost.Text.Trim();

            int limit;
            p.LimitKiB = int.TryParse(TbLimit.Text.Trim(), out limit) && limit > 0 ? limit : 0;
        }

        /// <summary>
        /// Switching mode carries the values across, so the fields are filled
        /// from a pasted URI and a URI is composed from the fields. Retyping the
        /// same connection twice is the thing this avoids.
        /// </summary>
        private void Mode_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;

            var toUri = ModeUri.IsChecked == true;
            if (toUri)
            {
                if (string.IsNullOrWhiteSpace(TbUri.Text) && !string.IsNullOrWhiteSpace(TbServer.Text))
                {
                    TbUri.Text = SettingsStore.ComposeUri(
                        TbUser.Text.Trim(), PbHttp.Password, TbServer.Text.Trim(), TbPort.Text.Trim());
                }
            }
            else
            {
                string u, pw, srv, port;
                if (SettingsStore.TryParseUri(TbUri.Text, out u, out pw, out srv, out port))
                {
                    TbServer.Text = srv;
                    TbPort.Text = port;
                    TbUser.Text = u;
                    if (!string.IsNullOrEmpty(pw)) PbHttp.Password = pw;
                }
            }
            ApplyMode(toUri);
        }

        private void ApplyMode(bool useUri)
        {
            FieldsPanel.Visibility = useUri ? Visibility.Collapsed : Visibility.Visible;
            UriPanel.Visibility = useUri ? Visibility.Visible : Visibility.Collapsed;
        }

        // --------------------------------------------------------- save and test

        private void SaveBtn_Click(object sender, RoutedEventArgs e)
        {
            PullFromForm(_shown);
            AppState.Save();
            TestResult.Foreground = (Brush)FindResource("TextSecondary");
            TestResult.Text = "Saved to " + SettingsStore.FilePath;
        }

        private void TestBtn_Click(object sender, RoutedEventArgs e)
        {
            PullFromForm(_shown);
            TestBtn.IsEnabled = false;
            TestResult.Foreground = (Brush)FindResource("TextSecondary");
            TestResult.Text = "Testing...";

            var profile = _shown;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    var status = ResticRunner.TestConnection(profile);
                    Dispatcher.Invoke(new Action(() =>
                    {
                        TestResult.Foreground = (Brush)FindResource("DoneColor");
                        TestResult.Text = status.Text
                            + Environment.NewLine + "restic: " + ResticPath.Exe();
                        TestBtn.IsEnabled = true;
                    }));
                }
                catch (Exception ex)
                {
                    var msg = ex.Message;
                    Dispatcher.Invoke(new Action(() =>
                    {
                        TestResult.Foreground = (Brush)FindResource("FailColor");
                        TestResult.Text = "Failed: " + msg;
                        TestBtn.IsEnabled = true;
                    }));
                }
            });
        }
    }
}
