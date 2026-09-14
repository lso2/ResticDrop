using System;
using System.Diagnostics;
using System.IO;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>
    /// Writes one file out of a snapshot to a local path, reporting bytes as it
    /// goes and stopping on request.
    ///
    /// restic dump streams the file to standard output with no progress of its
    /// own, and the copy loop here is where the byte count comes from. Cancel
    /// kills the process and removes the partial file.
    /// </summary>
    public class DumpJob
    {
        private const int Buffer = 262144;

        private Process _proc;
        private volatile bool _cancelled;

        /// <summary>Bytes written so far.</summary>
        public event Action<long> Progress;

        public bool Cancelled { get { return _cancelled; } }

        public void Cancel()
        {
            _cancelled = true;
            try { if (_proc != null && !_proc.HasExited) _proc.Kill(); }
            catch { /* already gone between the check and the kill */ }
        }

        /// <summary>
        /// Runs to completion and returns the target path. Blocks, so callers
        /// run it off the UI thread. Throws with restic's own message on
        /// failure, and returns null once cancelled.
        /// </summary>
        public string Run(Profile profile, string snapshotId, string snapshotPath, string targetFile)
        {
            var psi = new ProcessStartInfo
            {
                FileName = ResticPath.Exe(),
                Arguments = "dump " + snapshotId + " \"" + snapshotPath + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.EnvironmentVariables["RESTIC_REPOSITORY"] = SettingsStore.BuildRepoUri(profile);
            psi.EnvironmentVariables["RESTIC_PASSWORD"] = SettingsStore.Unprotect(profile.RepoPassEnc);

            try
            {
                _proc = Process.Start(psi);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new Exception(ResticRunner.Explain(ex));
            }

            var error = "";
            var reader = new System.Threading.Thread(() =>
            {
                try { error = _proc.StandardError.ReadToEnd(); } catch { }
            });
            reader.IsBackground = true;
            reader.Start();

            long written = 0;
            var buffer = new byte[Buffer];

            using (var file = File.Create(targetFile))
            {
                var stream = _proc.StandardOutput.BaseStream;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (_cancelled) break;
                    file.Write(buffer, 0, read);
                    written += read;

                    var handler = Progress;
                    if (handler != null) handler(written);
                }
            }

            _proc.WaitForExit();
            reader.Join(2000);

            if (_cancelled)
            {
                try { File.Delete(targetFile); } catch { }
                return null;
            }

            if (_proc.ExitCode != 0)
            {
                try { File.Delete(targetFile); } catch { }
                var parts = (error ?? "").Trim().Split('\n');
                throw new Exception(parts.Length > 0 && parts[parts.Length - 1].Trim().Length > 0
                    ? parts[parts.Length - 1].Trim()
                    : "restic exited with code " + _proc.ExitCode);
            }

            return targetFile;
        }
    }
}
