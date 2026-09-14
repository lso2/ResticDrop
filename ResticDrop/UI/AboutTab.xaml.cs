using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// What the app is, and where the rest of the software is.
    ///
    /// The version is read from the assembly so the page cannot disagree with
    /// the build it is part of.
    /// </summary>
    public partial class AboutTab : UserControl
    {
        public AboutTab()
        {
            InitializeComponent();

            var version = Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = "Version " + version.Major + "." + version.Minor + "." + version.Build;
        }

        private void Site_Click(object sender, RoutedEventArgs e)
        {
            Open(WebLink.Site);
        }

        private void QuickPane_Click(object sender, RoutedEventArgs e)
        {
            Open(WebLink.QuickPane);
        }

        private void MultiDesk_Click(object sender, RoutedEventArgs e)
        {
            Open(WebLink.MultiDesk);
        }

        private void Open(string url)
        {
            LinkStatus.Text = WebLink.Open(url);
        }
    }
}
