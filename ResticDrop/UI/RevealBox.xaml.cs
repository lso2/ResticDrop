using System;
using System.Windows;
using System.Windows.Controls;

namespace ResticDrop.UI
{
    /// <summary>
    /// A password field with an eye that shows what was typed.
    ///
    /// WPF gives no way to unmask a PasswordBox, so the control holds both a
    /// PasswordBox and a TextBox in the same cell and swaps which one is
    /// visible. The two are kept in step by Password, and _syncing stops the
    /// change event of one from writing back into the other.
    ///
    /// A permanently masked field means retyping a long repository password
    /// blind, and no way to see which of two similar passwords was pasted.
    /// </summary>
    public partial class RevealBox : UserControl
    {
        private bool _syncing;

        public RevealBox()
        {
            InitializeComponent();
        }

        /// <summary>Raised on every keystroke in whichever box is visible.</summary>
        public event EventHandler PasswordChanged;

        public string Password
        {
            get { return Toggle.IsChecked == true ? Shown.Text : Hidden.Password; }
            set
            {
                _syncing = true;
                Hidden.Password = value ?? "";
                Shown.Text = value ?? "";
                _syncing = false;
            }
        }

        private void Hidden_Changed(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _syncing = true;
            Shown.Text = Hidden.Password;
            _syncing = false;
            Raise();
        }

        private void Shown_Changed(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            _syncing = true;
            Hidden.Password = Shown.Text;
            _syncing = false;
            Raise();
        }

        private void Toggle_Changed(object sender, RoutedEventArgs e)
        {
            var reveal = Toggle.IsChecked == true;

            Shown.Visibility = reveal ? Visibility.Visible : Visibility.Collapsed;
            Hidden.Visibility = reveal ? Visibility.Collapsed : Visibility.Visible;
            Slash.Visibility = reveal ? Visibility.Collapsed : Visibility.Visible;
            Toggle.ToolTip = reveal ? "Hide the password" : "Show the password";

            // The caret belongs in the box the user can now see.
            if (reveal) { Shown.Focus(); Shown.CaretIndex = Shown.Text.Length; }
            else Hidden.Focus();
        }

        private void Raise()
        {
            var h = PasswordChanged;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
