using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ResticDrop.UI
{
    /// <summary>
    /// The setup document, with a section list that jumps to a heading.
    ///
    /// The jump sets the scroll offset directly rather than calling
    /// BringIntoView, which scrolls only far enough to expose an element and so
    /// lands on the bottom of any section taller than the viewport.
    ///
    /// Scrolling moves the selection to whichever heading has reached the top,
    /// so the list always says where you are.
    /// </summary>
    public partial class SetupTab : UserControl
    {
        private const double TopGap = 8;

        /// <summary>Pixels moved per unit of wheel delta. 120 delta is one notch.</summary>
        private const double WheelFactor = 0.135;

        private readonly List<StackPanel> _sections;
        private bool _syncing;

        public SetupTab()
        {
            InitializeComponent();

            _sections = new List<StackPanel>
            {
                SecOverview, SecTailscale, SecServer, SecRestic,
                SecRepository, SecApp, SecSchedules, SecPruning
            };

            // Selecting the first section without scrolling, because a jump
            // during construction lands before layout settles and hides the
            // heading it was aiming at.
            _syncing = true;
            Nav.SelectedIndex = 0;
            _syncing = false;

            Doc.ScrollChanged += Doc_ScrollChanged;
        }

        private void Nav_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_syncing) return;

            var index = Nav.SelectedIndex;
            if (index < 0 || index >= _sections.Count) return;

            ScrollTo(_sections[index]);
        }

        /// <summary>
        /// Puts the section's own top at the top of the viewport. The offset is
        /// measured against the scroll viewer rather than the inner panel, so
        /// the panel's margins need no accounting for.
        /// </summary>
        private void ScrollTo(FrameworkElement section)
        {
            try
            {
                Doc.UpdateLayout();
                var y = section.TranslatePoint(new Point(0, 0), Doc).Y;

                _syncing = true;
                Doc.ScrollToVerticalOffset(Math.Max(0, Doc.VerticalOffset + y - TopGap));

                // The scroll raises ScrollChanged, and letting that move the
                // selection would undo the click that caused it.
                Dispatcher.BeginInvoke(new Action(() => _syncing = false),
                    DispatcherPriority.Background);
            }
            catch
            {
                _syncing = false;
            }
        }

        /// <summary>
        /// One wheel notch moves a third of what WPF does by default, which is
        /// 48 device independent pixels and skips two lines of body text.
        /// </summary>
        private void Doc_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            Doc.ScrollToVerticalOffset(Doc.VerticalOffset - e.Delta * WheelFactor);
            e.Handled = true;
        }

        private void Doc_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_syncing) return;
            if (e.VerticalChange == 0 && e.ExtentHeightChange == 0) return;

            var top = 0;
            try
            {
                for (var i = 0; i < _sections.Count; i++)
                {
                    var offset = _sections[i].TranslatePoint(new Point(0, 0), Doc).Y;
                    if (offset <= TopGap + 4) top = i;
                }
            }
            catch
            {
                // A section not yet laid out has no position to compare.
                return;
            }

            if (Nav.SelectedIndex == top) return;

            _syncing = true;
            Nav.SelectedIndex = top;
            _syncing = false;
        }
    }
}
