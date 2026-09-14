using System;
using System.Threading.Tasks;
using System.Windows;
using ResticDrop.Services;

namespace ResticDrop.UI
{
    /// <summary>
    /// The byte counter shown while a file comes out of the snapshot.
    ///
    /// A large file over a slow link takes minutes, and Stop kills restic and
    /// removes the partial copy. The work starts once the window is up, so a
    /// fast job cannot finish before there is a window to close.
    /// </summary>
    public partial class ProgressWindow : Window
    {
        private DumpJob _job;
        private long _total;
        private bool _finished;

        public ProgressWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Shows the window, runs work on a background thread, and returns what
        /// work returned. A stopped job returns null, and a failed one throws
        /// the exception work threw.
        /// </summary>
        public static string Execute(Window owner, string name, long totalBytes,
                                     DumpJob job, Func<string> work)
        {
            var w = new ProgressWindow
            {
                Owner = owner,
                _job = job,
                _total = totalBytes
            };
            w.FileText.Text = name;
            w.SizeText.Text = totalBytes > 0 ? AppState.Bytes(totalBytes) : "Size unknown";
            w.Bar.IsIndeterminate = totalBytes <= 0;
            w.CountText.Text = "Starting restic...";

            string result = null;
            Exception failure = null;

            job.Progress += written =>
                w.Dispatcher.BeginInvoke(new Action(() => w.Report(written)));

            w.Loaded += (s, e) => Task.Factory.StartNew(() =>
            {
                try { result = work(); }
                catch (Exception ex) { failure = ex; }
                w.Dispatcher.BeginInvoke(new Action(w.Finish));
            });

            w.ShowDialog();

            if (failure != null) throw failure;
            return result;
        }

        private void Report(long written)
        {
            if (_total > 0)
            {
                Bar.Value = Math.Min(100.0, written * 100.0 / _total);
                CountText.Text = AppState.Bytes(written) + " of " + AppState.Bytes(_total);
            }
            else
            {
                CountText.Text = AppState.Bytes(written) + " read";
            }
        }

        private void Finish()
        {
            _finished = true;
            Close();
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            StopBtn.IsEnabled = false;
            CountText.Text = "Stopping...";
            _job.Cancel();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Closing the window with the job still running cancels it.
            if (!_finished) _job.Cancel();
            base.OnClosing(e);
        }
    }
}
