using System;
using System.Collections.Generic;
using System.Threading;

namespace ResticDrop.Services
{
    /// <summary>
    /// Keeps a recent read position for each file another process has open.
    ///
    /// Asking Windows where a process has read to means walking every handle on
    /// the machine, which measured forty milliseconds against a hundred and
    /// sixty thousand of them, so a status line that asked for it directly would
    /// stall the window once a second. The sample runs on a pool thread instead
    /// and the caller reads whatever the last one produced, which is at most one
    /// interval behind and costs nothing to read.
    /// </summary>
    public class OffsetWatch
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(700);

        private readonly object _gate = new object();
        private Dictionary<string, long> _offsets = Empty();
        private DateTime _sampledAt = DateTime.MinValue;
        private int _busy;

        /// <summary>True once a sample has come back, so an absent path means
        /// the position could not be read rather than that nothing has run.</summary>
        public bool Ready { get; private set; }

        public void Clear()
        {
            lock (_gate) { _offsets = Empty(); }
            _sampledAt = DateTime.MinValue;
            Ready = false;
        }

        /// <summary>
        /// The positions from the last completed sample, and a fresh sample
        /// started in the background when the previous one has aged out.
        /// </summary>
        public Dictionary<string, long> Read(int processId, ICollection<string> paths)
        {
            if (processId > 0 && paths != null && paths.Count > 0) Start(processId, paths);

            lock (_gate) { return _offsets; }
        }

        private void Start(int processId, ICollection<string> paths)
        {
            if (DateTime.UtcNow - _sampledAt < Interval) return;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;

            // Copied because the caller keeps editing its own list between
            // status lines and the sample reads this on another thread.
            var wanted = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var found = FileProgress.Offsets(processId, wanted);
                    lock (_gate) { _offsets = found; }
                    Ready = true;
                }
                catch
                {
                    // A process that exits mid-sample is the ordinary case, and
                    // the previous positions stay on screen until the next run.
                }
                finally
                {
                    // Timed from the end, so a slow machine samples less often
                    // rather than queueing samples behind each other.
                    _sampledAt = DateTime.UtcNow;
                    Interlocked.Exchange(ref _busy, 0);
                }
            });
        }

        private static Dictionary<string, long> Empty()
        {
            return new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
