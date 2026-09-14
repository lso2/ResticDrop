using System.Windows;
using System.Windows.Controls;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// The support link, drawn as a cup and a label.
    ///
    /// Placed twice, on the Transfer tab and at the end of the setup document,
    /// so the markup lives in one control instead of two copies.
    /// </summary>
    public partial class DonateLink : UserControl
    {
        public DonateLink()
        {
            InitializeComponent();
        }

        private void Root_Click(object sender, RoutedEventArgs e)
        {
            var failure = WebLink.Open(WebLink.Donate);
            if (failure.Length > 0) Root.ToolTip = failure;
        }
    }
}
