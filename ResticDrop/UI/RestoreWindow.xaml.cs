using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>What the restore dialog came back with.</summary>
    public class RestoreChoice
    {
        public string Target;
        public bool CopyAside;
        public string AsideFolder;
        public List<string> Existing = new List<string>();
    }

    /// <summary>
    /// The confirmation ahead of a restore, showing where each item will land
    /// and what is already there.
    ///
    /// restic overwrites a destination without asking. The copy aside turns an
    /// unwanted restore into something reversible.
    /// </summary>
    public partial class RestoreWindow : Window
    {
        private List<string> _paths;
        private List<string> _existing = new List<string>();

        public RestoreWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Shows the dialog and returns the choice, or null when cancelled. A
        /// null path list means the whole snapshot.
        /// </summary>
        public static RestoreChoice Ask(Window owner, string label, List<string> paths)
        {
            var w = new RestoreWindow { Owner = owner };
            w._paths = paths;
            w.HeadText.Text = "Restore " + label;

            w.ItemList.ItemsSource = paths ?? new List<string> { "Every path in the snapshot" };
            w.TargetBox.Text = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Restored");

            w.TargetBox.Focus();
            w.TargetBox.CaretIndex = w.TargetBox.Text.Length;

            if (w.ShowDialog() != true) return null;

            return new RestoreChoice
            {
                Target = w.TargetBox.Text.Trim(),
                CopyAside = w.CopyAsideBox.IsChecked == true,
                AsideFolder = RestorePlan.AsideFolder(w.TargetBox.Text.Trim()),
                Existing = w._existing
            };
        }

        private void TargetBox_Changed(object sender, TextChangedEventArgs e)
        {
            Recheck();
        }

        /// <summary>Looks at the destination and reports what is already there.</summary>
        private void Recheck()
        {
            var target = TargetBox.Text.Trim();
            _existing = new List<string>();

            if (target.Length == 0 || !Directory.Exists(target))
            {
                CollisionText.Text = "Nothing is at that path yet. The folder is created by the restore.";
                CopyAsideBox.IsEnabled = false;
                AsideText.Text = "";
                return;
            }

            try
            {
                _existing = _paths == null
                    ? RestorePlan.ExistingInFolder(target)
                    : RestorePlan.ExistingAt(target, _paths);
            }
            catch (Exception ex)
            {
                CollisionText.Text = ex.Message;
                CopyAsideBox.IsEnabled = false;
                return;
            }

            if (_existing.Count == 0)
            {
                CollisionText.Text = "That folder holds nothing the restore would overwrite.";
                CopyAsideBox.IsEnabled = false;
                AsideText.Text = "";
                return;
            }

            CollisionText.Text = _existing.Count
                + (_existing.Count == 1 ? " item at that destination will be overwritten."
                                        : " items at that destination will be overwritten.");
            CopyAsideBox.IsEnabled = true;
            AsideText.Text = RestorePlan.AsideFolder(target);
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Choose the folder to restore into.";
                dlg.ShowNewFolderButton = true;
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                TargetBox.Text = dlg.SelectedPath;
            }
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (TargetBox.Text.Trim().Length == 0) return;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Recheck();
        }
    }
}
