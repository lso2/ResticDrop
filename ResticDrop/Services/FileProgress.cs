using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ResticDrop.Services
{
    /// <summary>
    /// How far into a file another process has read.
    ///
    /// restic reports the files it has open but never how far into one it has
    /// got, and with two readers running there is no way to divide its total
    /// against them. Windows already knows: every open file has a read position,
    /// so this asks the operating system for the real offset rather than
    /// estimating one.
    /// </summary>
    public static class FileProgress
    {
        private const int SystemExtendedHandleInformation = 0x40;
        private const int FilePositionInformation = 14;
        private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
        private const int DuplicateSameAccess = 0x00000002;
        private const int FileTypeDisk = 0x0001;
        private const int VolumeNameDos = 0x0000;

        [StructLayout(LayoutKind.Sequential)]
        private struct HandleEntry
        {
            public IntPtr Object;
            public IntPtr UniqueProcessId;
            public IntPtr HandleValue;
            public uint GrantedAccess;
            public ushort CreatorBackTraceIndex;
            public ushort ObjectTypeIndex;
            public uint HandleAttributes;
            public uint Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoStatusBlock
        {
            public IntPtr Status;
            public IntPtr Information;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQuerySystemInformation(int cls, IntPtr buffer, int length, out int needed);

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationFile(IntPtr handle, out IoStatusBlock iosb,
            out long position, int length, int cls);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DuplicateHandle(IntPtr source, IntPtr handle, IntPtr target,
            out IntPtr duplicate, uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern int GetFileType(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int GetFinalPathNameByHandle(IntPtr handle, StringBuilder path,
            int length, int flags);

        /// <summary>
        /// The read offset of each named path the process has open. A file
        /// opened but not yet read reports zero, which is a real position; a
        /// path the call cannot resolve is absent instead, so the caller can
        /// tell the two apart.
        /// </summary>
        public static Dictionary<string, long> Offsets(int processId, ICollection<string> paths)
        {
            var found = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (paths == null || paths.Count == 0) return found;

            var self = GetCurrentProcessHandle();
            var source = OpenSource(processId);
            if (source == IntPtr.Zero) return found;

            var buffer = IntPtr.Zero;
            try
            {
                var entries = Enumerate(processId, ref buffer);
                var name = new StringBuilder(600);

                foreach (var e in entries)
                {
                    if (found.Count == paths.Count) break;

                    IntPtr dup;
                    if (!DuplicateHandle(source, e.HandleValue, self, out dup, 0, false, DuplicateSameAccess))
                        continue;

                    try
                    {
                        if (GetFileType(dup) != FileTypeDisk) continue;

                        name.Length = 0;
                        if (GetFinalPathNameByHandle(dup, name, name.Capacity, VolumeNameDos) == 0) continue;

                        var full = Trim(name.ToString());
                        if (!paths.Contains(full)) continue;

                        IoStatusBlock iosb;
                        long position;
                        if (NtQueryInformationFile(dup, out iosb, out position, sizeof(long),
                                FilePositionInformation) != 0) continue;

                        // restic can hold the same file open twice, so the
                        // furthest of the two positions is the real one.
                        long best;
                        if (!found.TryGetValue(full, out best) || position > best)
                        {
                            found[full] = position;
                        }
                    }
                    finally { CloseHandle(dup); }
                }
            }
            catch { }
            finally
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                CloseHandle(source);
            }
            return found;
        }

        private static string Trim(string path)
        {
            return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path.Substring(4) : path;
        }

        private static List<HandleEntry> Enumerate(int processId, ref IntPtr buffer)
        {
            var list = new List<HandleEntry>();
            var size = 1 << 20;

            for (var attempt = 0; attempt < 8; attempt++)
            {
                buffer = Marshal.AllocHGlobal(size);
                int needed;
                var status = NtQuerySystemInformation(SystemExtendedHandleInformation, buffer, size, out needed);

                if (status == StatusInfoLengthMismatch)
                {
                    Marshal.FreeHGlobal(buffer);
                    buffer = IntPtr.Zero;
                    size = Math.Max(needed + (1 << 16), size * 2);
                    continue;
                }
                if (status != 0) return list;

                var count = Marshal.ReadIntPtr(buffer).ToInt64();
                var stride = Marshal.SizeOf(typeof(HandleEntry));
                var first = buffer.ToInt64() + IntPtr.Size * 2;

                // A busy machine holds well over a hundred thousand handles, so
                // the owning process id is read straight out of each entry and
                // only the matches are marshalled into a structure.
                for (long i = 0; i < count; i++)
                {
                    var at = new IntPtr(first + i * stride);
                    if (Marshal.ReadIntPtr(at, IntPtr.Size).ToInt64() != processId) continue;

                    list.Add((HandleEntry)Marshal.PtrToStructure(at, typeof(HandleEntry)));
                }
                return list;
            }
            return list;
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

        private static IntPtr GetCurrentProcessHandle() { return GetCurrentProcess(); }

        private static IntPtr OpenSource(int processId)
        {
            const uint ProcessDupHandle = 0x0040;
            return OpenProcess(ProcessDupHandle, false, processId);
        }
    }
}
