using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ResticDrop.Services
{
    /// <summary>
    /// Freezes and thaws another process.
    ///
    /// restic has no pause command, so a pause here suspends every thread in the
    /// restic process. The open sockets, the repository lock and the work
    /// already done all survive, and resuming continues the same run rather than
    /// restarting it. A pause long enough for the repository lock to go stale is
    /// the one case this does not cover, which is why the caller reports how
    /// long the pause has lasted instead of hiding it.
    /// </summary>
    public static class ProcessControl
    {
        [DllImport("ntdll.dll", SetLastError = true)]
        private static extern int NtSuspendProcess(IntPtr handle);

        [DllImport("ntdll.dll", SetLastError = true)]
        private static extern int NtResumeProcess(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetProcessIoCounters(IntPtr handle, out IoCounters counters);

        /// <summary>
        /// Bytes this process has moved over anything that is neither a file
        /// read nor a file write, which for restic is the network. It is the
        /// only per-process count of what actually reached the server, because
        /// restic reports bytes read from the source rather than bytes sent.
        /// </summary>
        public static long NetworkBytes(Process p)
        {
            if (p == null) return 0;
            try
            {
                IoCounters c;
                if (!GetProcessIoCounters(p.Handle, out c)) return 0;
                return (long)c.OtherTransferCount;
            }
            catch { return 0; }
        }

        /// <summary>Bytes this process has read from disk.</summary>
        public static long ReadBytes(Process p)
        {
            if (p == null) return 0;
            try
            {
                IoCounters c;
                if (!GetProcessIoCounters(p.Handle, out c)) return 0;
                return (long)c.ReadTransferCount;
            }
            catch { return 0; }
        }

        /// <summary>True when the whole process was suspended.</summary>
        public static bool Suspend(Process p)
        {
            if (p == null) return false;
            try { return NtSuspendProcess(p.Handle) == 0; }
            catch { return false; }
        }

        /// <summary>True when the process was allowed to run again.</summary>
        public static bool Resume(Process p)
        {
            if (p == null) return false;
            try { return NtResumeProcess(p.Handle) == 0; }
            catch { return false; }
        }
    }
}
