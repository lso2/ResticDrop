using System;
using System.Windows;
using System.Windows.Input;

namespace ResticDrop.UI
{
    /// <summary>
    /// A one field prompt, used for naming profiles and schedules.
    ///
    /// WPF ships no input dialog, and the alternatives are an unstyled Visual
    /// Basic InputBox or a free text field with no validation. This carries the
    /// app theme and rejects an empty or duplicate name before closing.
    /// </summary>
    public partial class PromptWindow : Window
    {
        private Func<string, string> _validate;

        public PromptWindow()
        {
            InitializeComponent();
        }

        public string Value { get { return Input.Text.Trim(); } }

        /// <summary>
        /// Shows the prompt and returns the typed value, or null when cancelled.
        /// validate returns an error message for a value it rejects, or null to
        /// accept it.
        /// </summary>
        public static string Ask(Window owner, string title, string message,
                                 string initial, Func<string, string> validate)
        {
            var w = new PromptWindow
            {
                Owner = owner,
                Title = title,
                _validate = validate
            };
            w.MessageText.Text = message;
            w.Input.Text = initial ?? "";
            w.Input.SelectAll();
            w.Input.Focus();

            return w.ShowDialog() == true ? w.Value : null;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            Accept();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Input_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Accept();
        }

        private void Accept()
        {
            var error = _validate == null ? null : _validate(Value);
            if (string.IsNullOrEmpty(error))
            {
                DialogResult = true;
                return;
            }
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
