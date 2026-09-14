using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>Progress from one restic status line.</summary>
    public class ResticProgress
    {
        public double PercentDone;
        public long BytesDone;
        public long TotalBytes;
        public long FilesDone;
        public long TotalFiles;

        /// <summary>The paths restic has open right now, newest first.</summary>
        public List<string> CurrentFiles = new List<string>();

        public long SecondsElapsed;

        /// <summary>restic's own estimate, zero until it has one.</summary>
        public long SecondsRemaining;
    }

    /// <summary>One file restic finished, from a verbose status line.</summary>
    public class ResticItem
    {
        public string Path = "";
        public string Action = "";
        public long Bytes;

        /// <summary>True for a path restic found unchanged and did not re-upload.</summary>
        public bool Unchanged { get { return Action == "unchanged"; } }
    }

    /// <summary>Result of one finished backup.</summary>
    public class ResticResult
    {
        public int ExitCode;
        public string SnapshotId = "";
        public long DataAdded;
        public string LastError = "";
        public bool Cancelled;
    }

    /// <summary>What the repository holds at the moment it was asked.</summary>
    public class RepoStatus
    {
        public int Snapshots;
        public int Locks;

        /// <summary>
        /// A snapshot object is written as the final step of a backup, so a run
        /// that is still uploading shows zero snapshots and a held lock.
        /// </summary>
        public string Text
        {
            get
            {
                var s = Snapshots + (Snapshots == 1 ? " snapshot" : " snapshots");
                if (Locks <= 0) return "Connected. " + s + ".";
                return "Connected. " + s + ". " + Locks + (Locks == 1 ? " lock is" : " locks are")
                     + " held, which means a run is in progress.";
            }
        }
    }

    /// <summary>
    /// Runs one restic backup and reports progress.
    ///
    /// restic emits one JSON object per line under --json. The fields used here
    /// are few and flat, so they are read with targeted regular expressions. A
    /// full JSON deserializer would pull in a package reference for six numbers
    /// and one string.
    ///
    /// Output is read on background threads and handed to the caller through
    /// events, so the UI thread is never blocked by a slow upload.
    /// </summary>
    public class ResticRunner
    {
        private Process _proc;
        private readonly StringBuilder _stderr = new StringBuilder();
        private string _snapshotId = "";
        private long _dataAdded;
        private bool _cancelled;

        public event Action<ResticProgress> Progress;
        public event Action<ResticResult> Finished;

        /// <summary>Raised once per file restic finishes, from --verbose.</summary>
        public event Action<ResticItem> Item;

        public bool IsRunning { get { return _proc != null && !_proc.HasExited; } }

        public void Start(string path, string tag, Profile profile)
        {
            Start(new[] { path }, tag, profile, null);
        }

        public void Start(IEnumerable<string> paths, string tag, Profile profile, IEnumerable<string> excludes)
        {
            _stderr.Length = 0;
            _snapshotId = "";
            _dataAdded = 0;
            _cancelled = false;

            var args = new List<string> { "backup" };
            foreach (var p in paths) args.Add(p);

            args.Add("--json");

            // --verbose turns on one verbose_status object per finished file,
            // which is the only place restic names what it just stored.
            args.Add("--verbose");

            args.Add("--tag");
            args.Add(tag);
            args.Add("--host");
            args.Add(profile.HostTag);

            if (excludes != null)
            {
                foreach (var x in excludes)
                {
                    if (string.IsNullOrWhiteSpace(x)) continue;
                    args.Add("--exclude");
                    args.Add(x.Trim());
                }
            }

            if (profile.LimitKiB > 0)
            {
                args.Add("--limit-upload");
                args.Add(profile.LimitKiB.ToString(CultureInfo.InvariantCulture));
            }

            var psi = Psi(profile, Quote(args));

            _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _proc.OutputDataReceived += (s, e) => { if (e.Data != null) ReadLine(e.Data); };
            _proc.ErrorDataReceived += (s, e) => { if (e.Data != null) _stderr.AppendLine(e.Data); };
            _proc.Exited += (s, e) => RaiseFinished();

            try
            {
                _proc.Start();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new Exception(Explain(ex));
            }

            _proc.BeginOutputReadLine();
            _proc.BeginErrorReadLine();
        }

        public void Cancel()
        {
            _cancelled = true;
            Resume();   // a suspended process cannot process its own kill
            try { if (IsRunning) _proc.Kill(); }
            catch { /* already gone between the check and the kill */ }
        }

        // ---------------------------------------------------------------- pause

        private DateTime _pausedAt;

        public bool IsPaused { get; private set; }

        /// <summary>
        /// Bytes restic has sent and received over the network so far.
        ///
        /// restic's own progress counts bytes read from the source, which runs
        /// far ahead of the upload whenever content is already stored and
        /// deduplicates to nothing. This is the count of what actually crossed
        /// the wire.
        /// </summary>
        public long NetworkBytes
        {
            get { return IsRunning ? ProcessControl.NetworkBytes(_proc) : 0; }
        }

        /// <summary>The restic process id, or zero when nothing is running.</summary>
        public int ProcessId
        {
            get { try { return IsRunning ? _proc.Id : 0; } catch { return 0; } }
        }

        /// <summary>How long the current pause has lasted, zero when running.</summary>
        public TimeSpan PausedFor
        {
            get { return IsPaused ? DateTime.UtcNow - _pausedAt : TimeSpan.Zero; }
        }

        /// <summary>Freezes restic where it stands. Returns false if it could not.</summary>
        public bool Pause()
        {
            if (IsPaused || !IsRunning) return false;
            if (!ProcessControl.Suspend(_proc)) return false;

            _pausedAt = DateTime.UtcNow;
            IsPaused = true;
            return true;
        }

        public bool Resume()
        {
            if (!IsPaused) return false;

            IsPaused = false;
            return IsRunning && ProcessControl.Resume(_proc);
        }

        /// <summary>
        /// Turns a process start failure into the name of what is missing.
        /// Windows reports a missing executable as error 2 with the text "The
        /// system cannot find the file specified", which names no file.
        /// </summary>
        internal static string Explain(System.ComponentModel.Win32Exception ex)
        {
            if (ex.NativeErrorCode != 2) return ex.Message;

            return "restic.exe was not found. Searched "
                 + ResticPath.Searched().Count
                 + " locations including PATH, the registry copies of PATH, and "
                 + Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                 + "\\bin. Open the Setup tab, section restic on Windows.";
        }

        private static ProcessStartInfo Psi(Profile profile, string arguments)
        {
            var psi = new ProcessStartInfo
            {
                FileName = ResticPath.Exe(),
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["RESTIC_REPOSITORY"] = SettingsStore.BuildRepoUri(profile);
            psi.EnvironmentVariables["RESTIC_PASSWORD"] = SettingsStore.Unprotect(profile.RepoPassEnc);
            return psi;
        }

        /// <summary>
        /// Joins arguments for a Windows command line. Trailing backslashes are
        /// doubled inside quotes, because a drop of D:\ would otherwise end the
        /// argument with an escaped quote and swallow everything after it.
        /// </summary>
        public static string Quote(List<string> args)
        {
            var sb = new StringBuilder();
            foreach (var a in args)
            {
                if (sb.Length > 0) sb.Append(' ');

                if (a.IndexOf(' ') < 0 && a.IndexOf('"') < 0)
                {
                    sb.Append(a);
                    continue;
                }

                sb.Append('"');
                var trailing = 0;
                foreach (var c in a)
                {
                    if (c == '\\') { trailing++; }
                    else { trailing = 0; }
                    sb.Append(c);
                }
                sb.Append('\\', trailing);
                sb.Append('"');
            }
            return sb.ToString();
        }

        private static readonly Regex RxType = new Regex("\"message_type\":\"([a-z_]+)\"", RegexOptions.Compiled);
        private static readonly Regex RxPct = new Regex("\"percent_done\":([0-9.eE+-]+)", RegexOptions.Compiled);
        private static readonly Regex RxBytesDone = new Regex("\"bytes_done\":([0-9]+)", RegexOptions.Compiled);
        private static readonly Regex RxTotalBytes = new Regex("\"total_bytes\":([0-9]+)", RegexOptions.Compiled);
        private static readonly Regex RxFilesDone = new Regex("\"files_done\":([0-9]+)", RegexOptions.Compiled);
        private static readonly Regex RxTotalFiles = new Regex("\"total_files\":([0-9]+)", RegexOptions.Compiled);
        private static readonly Regex RxSnapshot = new Regex("\"snapshot_id\":\"([0-9a-f]+)\"", RegexOptions.Compiled);
        private static readonly Regex RxDataAdded = new Regex("\"data_added\":([0-9]+)", RegexOptions.Compiled);
        private static readonly Regex RxElapsed = new Regex("\"seconds_elapsed\":([0-9]+)", RegexOptions.Compiled);
        private static readonly Regex RxRemaining = new Regex("\"seconds_remaining\":([0-9]+)", RegexOptions.Compiled);
        private static readonly Regex RxCurrent = new Regex("\"current_files\":\\[(.*?)\\]", RegexOptions.Compiled);
        private static readonly Regex RxQuoted = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);
        private static readonly Regex RxAction = new Regex("\"action\":\"([a-z]+)\"", RegexOptions.Compiled);
        private static readonly Regex RxItem = new Regex("\"item\":\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);
        private static readonly Regex RxDataSize = new Regex("\"data_size\":([0-9]+)", RegexOptions.Compiled);

        private void ReadLine(string line)
        {
            var t = RxType.Match(line);
            if (!t.Success) return;

            if (t.Groups[1].Value == "status")
            {
                var h = Progress;
                if (h == null) return;
                h(new ResticProgress
                {
                    PercentDone = Num(RxPct, line),
                    BytesDone = (long)Num(RxBytesDone, line),
                    TotalBytes = (long)Num(RxTotalBytes, line),
                    FilesDone = (long)Num(RxFilesDone, line),
                    TotalFiles = (long)Num(RxTotalFiles, line),
                    SecondsElapsed = (long)Num(RxElapsed, line),
                    SecondsRemaining = (long)Num(RxRemaining, line),
                    CurrentFiles = CurrentFiles(line)
                });
            }
            else if (t.Groups[1].Value == "verbose_status")
            {
                var h = Item;
                if (h == null) return;

                var path = RxItem.Match(line);
                if (!path.Success) return;

                h(new ResticItem
                {
                    Path = Unescape(path.Groups[1].Value),
                    Action = RxAction.Match(line).Groups[1].Value,
                    Bytes = (long)Num(RxDataSize, line)
                });
            }
            else if (t.Groups[1].Value == "summary")
            {
                var m = RxSnapshot.Match(line);
                if (m.Success) _snapshotId = m.Groups[1].Value;
                _dataAdded = (long)Num(RxDataAdded, line);
            }
        }

        private static double Num(Regex rx, string line)
        {
            var m = rx.Match(line);
            if (!m.Success) return 0;
            double v;
            return double.TryParse(m.Groups[1].Value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        /// <summary>
        /// Reads the current_files array out of a status line. The array holds
        /// only strings, so the quoted spans inside it are the whole contents.
        /// </summary>
        private static List<string> CurrentFiles(string line)
        {
            var files = new List<string>();

            var m = RxCurrent.Match(line);
            if (!m.Success) return files;

            foreach (Match q in RxQuoted.Matches(m.Groups[1].Value))
            {
                var s = Unescape(q.Groups[1].Value);
                if (s.Length > 0) files.Add(s);
            }
            return files;
        }

        /// <summary>
        /// Undoes the escaping restic applies to a path inside JSON. Only the
        /// escapes a Windows path can produce are handled, which is a backslash
        /// separator and the quote a file name may legally contain.
        /// </summary>
        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;

            var sb = new StringBuilder(s.Length);
            for (var i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i]); continue; }

                i++;
                switch (s[i])
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'u':
                        int code;
                        if (i + 4 < s.Length && int.TryParse(s.Substring(i + 1, 4),
                                NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: sb.Append(s[i]); break;   // \\ and \" land here
                }
            }
            return sb.ToString();
        }

        private void RaiseFinished()
        {
            var h = Finished;
            if (h == null) return;

            var err = _stderr.ToString().Trim();
            var lines = err.Split('\n');
            var last = lines.Length > 0 ? lines[lines.Length - 1].Trim() : "";

            h(new ResticResult
            {
                ExitCode = SafeExitCode(),
                SnapshotId = _snapshotId,
                DataAdded = _dataAdded,
                LastError = last,
                Cancelled = _cancelled
            });
        }

        private int SafeExitCode()
        {
            try { return _proc.ExitCode; }
            catch { return -1; }
        }

        // ================================================================ status

        /// <summary>
        /// Counts the objects at the top level of a JSON array by tracking brace
        /// depth outside of strings. Matching on a field name breaks whenever
        /// restic renames one.
        /// </summary>
        public static int CountTopLevelObjects(string json)
        {
            if (string.IsNullOrEmpty(json)) return 0;

            int count = 0, depth = 0;
            bool inString = false, escaped = false;

            foreach (var c in json)
            {
                if (escaped) { escaped = false; continue; }
                if (c == '\\' && inString) { escaped = true; continue; }
                if (c == '"') { inString = !inString; continue; }
                if (inString) continue;

                if (c == '{')
                {
                    depth++;
                    if (depth == 1) count++;
                }
                else if (c == '}')
                {
                    depth--;
                }
            }
            return count;
        }

        private static readonly Regex RxHexLine = new Regex("^[0-9a-f]{8,}$", RegexOptions.Compiled);

        /// <summary>Counts the hex ids restic list prints, one per line.</summary>
        public static int CountIds(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var n = 0;
            foreach (var line in text.Split('\n'))
            {
                if (RxHexLine.IsMatch(line.Trim())) n++;
            }
            return n;
        }

        /// <summary>
        /// Asks the repository what it holds. Throws with the message restic
        /// printed when the repository cannot be opened, which is what the Test
        /// button reports as a failure.
        /// </summary>
        public static RepoStatus TestConnection(Profile profile)
        {
            var status = new RepoStatus();
            status.Snapshots = CountTopLevelObjects(Capture(profile, "snapshots --json"));

            // Locks are a second call because a repository with none still
            // returns success with no output.
            try { status.Locks = CountIds(Capture(profile, "list locks")); }
            catch { status.Locks = 0; }

            return status;
        }

        private static string Capture(Profile profile, string arguments)
        {
            Process started;
            try
            {
                started = Process.Start(Psi(profile, arguments));
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new Exception(Explain(ex));
            }

            using (var p = started)
            {
                var stdout = p.StandardOutput.ReadToEnd();
                var stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();

                if (p.ExitCode != 0)
                {
                    var err = (stderr + stdout).Trim();
                    var parts = err.Split('\n');
                    throw new Exception(parts.Length > 0
                        ? parts[parts.Length - 1].Trim()
                        : "restic exited with code " + p.ExitCode);
                }
                return stdout;
            }
        }
    }
}
