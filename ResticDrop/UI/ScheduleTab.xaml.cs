using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ResticDrop.Models;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// Recurring backups, mirrored into Windows Task Scheduler.
    ///
    /// The list on the left is what the app knows, and Save pushes the selected
    /// one into Windows. Task status asks Windows what it holds, which is how a
    /// task deleted outside the app is caught.
    /// </summary>
    public partial class ScheduleTab : UserControl
    {
        private List<Schedule> _schedules = new List<Schedule>();
        private Schedule _current;
        private bool _loading;

        public ScheduleTab()
        {
            InitializeComponent();
            Loaded += (s, e) => Refresh();
        }

        public void Refresh()
        {
            _schedules = ScheduleStore.Load();

            var selectedName = _current == null ? null : _current.Name;
            ScheduleList.ItemsSource = null;
            ScheduleList.ItemsSource = _schedules;

            CbProfile.ItemsSource = null;
            CbProfile.ItemsSource = AppState.Settings.Profiles;

            if (selectedName != null)
            {
                ScheduleList.SelectedItem = _schedules.FirstOrDefault(s => s.Name == selectedName);
            }
            if (ScheduleList.SelectedItem == null && _schedules.Count > 0)
            {
                ScheduleList.SelectedIndex = 0;
            }
            if (_schedules.Count == 0)
            {
                _current = null;
                Editor.IsEnabled = false;
                DeleteBtn.IsEnabled = false;
            }
        }

        private void ScheduleList_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;

            _current = ScheduleList.SelectedItem as Schedule;
            Editor.IsEnabled = _current != null;
            DeleteBtn.IsEnabled = _current != null;
            ScheduleStatus.Text = "";
            if (_current == null) return;

            _loading = true;

            CbProfile.SelectedItem = AppState.Settings.ByName(_current.ProfileName) ?? AppState.Active;

            PathList.ItemsSource = null;
            PathList.ItemsSource = new List<string>(_current.Paths ?? new List<string>());

            TbExcludes.Text = string.Join(Environment.NewLine, _current.Excludes ?? new List<string>());

            SelectFrequency(_current.Frequency);
            TbEvery.Text = _current.Every.ToString();
            TbTime.Text = _current.TimeOfDay;
            CbEnabled.IsChecked = _current.Enabled;

            _loading = false;
            ApplyFrequencyFields();
        }

        private void SelectFrequency(string frequency)
        {
            foreach (ComboBoxItem item in CbFrequency.Items)
            {
                if ((string)item.Content == frequency)
                {
                    CbFrequency.SelectedItem = item;
                    return;
                }
            }
            CbFrequency.SelectedIndex = 0;
        }

        private string SelectedFrequency()
        {
            var item = CbFrequency.SelectedItem as ComboBoxItem;
            return item == null ? "Daily" : (string)item.Content;
        }

        private void CbFrequency_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            ApplyFrequencyFields();
        }

        private void ApplyFrequencyFields()
        {
            var f = SelectedFrequency();
            TbEvery.IsEnabled = f != "Daily";
            TbTime.IsEnabled = f == "Daily";
        }

        // ------------------------------------------------------------ list edits

        private void New_Click(object sender, RoutedEventArgs e)
        {
            var name = PromptWindow.Ask(Window.GetWindow(this), "New schedule",
                "Name for this schedule. It becomes the Windows task name and the snapshot tag.",
                "", NameError);
            if (name == null) return;

            var s = Schedule.Create(name, AppState.Active.Name);
            _schedules.Add(s);
            ScheduleStore.Save(_schedules);

            _current = s;
            Refresh();
            ScheduleList.SelectedItem = _schedules.FirstOrDefault(x => x.Name == name);
        }

        private string NameError(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "A schedule needs a name.";
            if (value.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
                return "Windows task names cannot contain \\ / : * ? \" < > or |.";
            if (_schedules.Any(s => s.Name == value)) return "That name is already in use.";
            return null;
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;

            var answer = MessageBox.Show(
                "Delete the schedule " + _current.Name + " and its Windows task?",
                "ResticDrop", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            bool ok;
            var output = ScheduleStore.Unregister(_current, out ok);

            _schedules.Remove(_current);
            ScheduleStore.Save(_schedules);
            _current = null;
            Refresh();
            Status(output, ok ? "TextSecondary" : "FailColor");
        }

        // ------------------------------------------------------------ path edits

        private void AddFolder_Click(object sender, RoutedEventArgs e)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Choose a folder for this schedule to back up.";
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                AddPaths(new[] { dlg.SelectedPath });
            }
        }

        private void AddFiles_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Multiselect = true,
                Title = "Choose files for this schedule to back up."
            };
            if (dlg.ShowDialog() != true) return;
            AddPaths(dlg.FileNames);
        }

        private void AddPaths(IEnumerable<string> paths)
        {
            var current = PathList.ItemsSource as List<string> ?? new List<string>();
            foreach (var p in paths)
            {
                if (!current.Contains(p)) current.Add(p);
            }
            PathList.ItemsSource = null;
            PathList.ItemsSource = current;
        }

        private void RemovePath_Click(object sender, RoutedEventArgs e)
        {
            var current = PathList.ItemsSource as List<string>;
            if (current == null) return;

            foreach (var p in PathList.SelectedItems.Cast<string>().ToList()) current.Remove(p);

            PathList.ItemsSource = null;
            PathList.ItemsSource = current;
        }

        // ----------------------------------------------------------- save and run

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;

            var profile = CbProfile.SelectedItem as Profile;
            _current.ProfileName = profile == null ? AppState.Active.Name : profile.Name;
            _current.Paths = new List<string>(PathList.ItemsSource as List<string> ?? new List<string>());
            _current.Excludes = TbExcludes.Text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            _current.Frequency = SelectedFrequency();
            _current.TimeOfDay = TbTime.Text.Trim();
            _current.Enabled = CbEnabled.IsChecked == true;

            int every;
            _current.Every = int.TryParse(TbEvery.Text.Trim(), out every) && every > 0 ? every : 15;
            TbEvery.Text = _current.Every.ToString();

            if (_current.Paths.Count == 0)
            {
                Status("Add at least one path before registering the task.", "FailColor");
                return;
            }

            ScheduleStore.Save(_schedules);

            bool ok;
            var output = ScheduleStore.Register(_current, out ok);
            if (ok)
            {
                bool okEnable;
                output += Environment.NewLine
                        + ScheduleStore.SetEnabled(_current, _current.Enabled, out okEnable);
            }

            Refresh();
            Status(output, ok ? "DoneColor" : "FailColor");
        }

        private void RunNow_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            bool ok;
            var output = ScheduleStore.RunNow(_current, out ok);
            Status(output, ok ? "DoneColor" : "FailColor");
        }

        private void Query_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            bool ok;
            var output = ScheduleStore.Query(_current, out ok);
            Status(output, ok ? "TextSecondary" : "FailColor");
        }

        private void Status(string text, string brushKey)
        {
            ScheduleStatus.Text = text;
            ScheduleStatus.Foreground = (Brush)FindResource(brushKey);
        }
    }
}
