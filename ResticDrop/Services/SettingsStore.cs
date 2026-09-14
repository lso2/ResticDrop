using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>
    /// Reads and writes %APPDATA%\ResticDrop\settings.json, and turns a profile
    /// into the URI restic is given.
    ///
    /// Passwords are encrypted with DPAPI under the current user, so the file is
    /// unreadable to any other Windows account and on any other machine. Storing
    /// them in plain text would put a repository password in a folder that roams
    /// and gets backed up.
    /// </summary>
    public static class SettingsStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ResticDrop.v1");

        public static string Folder
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ResticDrop");
            }
        }

        public static string FilePath { get { return Path.Combine(Folder, "settings.json"); } }

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            var bytes = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(bytes);
        }

        public static string Unprotect(string cipher)
        {
            if (string.IsNullOrEmpty(cipher)) return "";
            try
            {
                var bytes = ProtectedData.Unprotect(
                    Convert.FromBase64String(cipher), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                // Written by a different Windows account, or copied from another
                // machine. Treat it as unset so the user retypes it.
                return "";
            }
        }

        /// <summary>
        /// Reads settings.json in either shape. A file written before profiles
        /// existed has its single repository at the top level, so it is read a
        /// second time as that shape and carried into one profile rather than
        /// discarded.
        /// </summary>
        public static AppSettings Load()
        {
            byte[] bytes;
            try
            {
                if (!File.Exists(FilePath)) return AppSettings.Default();
                bytes = File.ReadAllBytes(FilePath);
            }
            catch
            {
                return AppSettings.Default();
            }

            var settings = Read<AppSettings>(bytes);
            if (settings != null && settings.Profiles != null && settings.Profiles.Count > 0)
            {
                foreach (var p in settings.Profiles)
                {
                    if (string.IsNullOrEmpty(p.HostTag)) p.HostTag = Environment.MachineName;
                    if (string.IsNullOrEmpty(p.Port)) p.Port = "8000";
                }
                return settings;
            }

            var legacy = Read<LegacySettings>(bytes);
            if (legacy != null && legacy.HasRepository)
            {
                var migrated = new AppSettings
                {
                    ActiveProfile = "Default",
                    Profiles = new System.Collections.Generic.List<Profile> { legacy.ToProfile() }
                };
                Save(migrated);
                return migrated;
            }

            return AppSettings.Default();
        }

        private static T Read<T>(byte[] bytes) where T : class
        {
            try
            {
                using (var ms = new MemoryStream(bytes))
                {
                    var ser = new DataContractJsonSerializer(typeof(T));
                    return ser.ReadObject(ms) as T;
                }
            }
            catch
            {
                return null;
            }
        }

        public static void Save(AppSettings s)
        {
            Directory.CreateDirectory(Folder);
            using (var fs = File.Create(FilePath))
            {
                var ser = new DataContractJsonSerializer(typeof(AppSettings));
                ser.WriteObject(fs, s);
            }
        }

        /// <summary>The URI handed to restic.</summary>
        public static string BuildRepoUri(Profile p)
        {
            if (p == null) return "";
            if (p.UseUri) return Unprotect(p.RepoUriEnc);
            if (string.IsNullOrEmpty(p.Server)) return "";
            return ComposeUri(p.HttpUser, Unprotect(p.HttpPassEnc), p.Server, p.Port);
        }

        /// <summary>
        /// Assembles a rest: URI with the credentials percent-encoded, so a
        /// password containing @ : / or # needs no escaping by the user.
        /// </summary>
        public static string ComposeUri(string user, string pass, string server, string port)
        {
            return string.Format("rest:http://{0}:{1}@{2}:{3}/",
                Uri.EscapeDataString(user ?? ""),
                Uri.EscapeDataString(pass ?? ""),
                server ?? "",
                port ?? "");
        }

        /// <summary>
        /// Splits a rest: URI back into its parts so the fields can be filled when
        /// switching modes. Returns false for anything it cannot read, which
        /// leaves whatever the fields already hold untouched.
        /// </summary>
        public static bool TryParseUri(string uri, out string user, out string pass,
                                       out string server, out string port)
        {
            user = pass = server = port = "";
            if (string.IsNullOrEmpty(uri)) return false;

            var s = uri.Trim();
            if (s.StartsWith("rest:", StringComparison.OrdinalIgnoreCase)) s = s.Substring(5);

            Uri parsed;
            if (!Uri.TryCreate(s, UriKind.Absolute, out parsed)) return false;

            server = parsed.Host;
            port = parsed.Port > 0 ? parsed.Port.ToString() : "8000";

            var info = parsed.UserInfo ?? "";
            if (info.Length > 0)
            {
                var colon = info.IndexOf(':');
                if (colon >= 0)
                {
                    user = Uri.UnescapeDataString(info.Substring(0, colon));
                    pass = Uri.UnescapeDataString(info.Substring(colon + 1));
                }
                else
                {
                    user = Uri.UnescapeDataString(info);
                }
            }
            return !string.IsNullOrEmpty(server);
        }

        /// <summary>The URI with the password masked, for the header line.</summary>
        public static string DisplayUri(Profile p)
        {
            var raw = BuildRepoUri(p);
            if (string.IsNullOrEmpty(raw)) return "No repository configured. Open the Settings tab.";

            var at = raw.LastIndexOf('@');
            var scheme = raw.IndexOf("//", StringComparison.Ordinal);
            if (at < 0 || scheme < 0 || at < scheme) return raw;

            var credentials = raw.Substring(scheme + 2, at - scheme - 2);
            var colon = credentials.IndexOf(':');
            var user = colon >= 0 ? credentials.Substring(0, colon) : credentials;
            return raw.Substring(0, scheme + 2) + user + ":***" + raw.Substring(at);
        }
    }
}
