using System;
using ResticDrop.Models;

namespace ResticDrop.Services
{
    /// <summary>
    /// The one copy of settings the window and every tab read from.
    ///
    /// Six tabs each loading their own copy would disagree the moment one of
    /// them saved, so the load happens once here and a change raises Changed for
    /// whoever is listening.
    /// </summary>
    public static class AppState
    {
        private static AppSettings _settings;

        public static event Action Changed;

        public static AppSettings Settings
        {
            get { return _settings ?? (_settings = SettingsStore.Load()); }
        }

        public static Profile Active { get { return Settings.Active(); } }

        public static void Save()
        {
            SettingsStore.Save(Settings);
            Raise();
        }

        public static void Reload()
        {
            _settings = SettingsStore.Load();
            Raise();
        }

        public static void SetActive(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (Settings.ByName(name) == null) return;
            if (Settings.ActiveProfile == name) return;

            Settings.ActiveProfile = name;
            Save();
        }

        public static void Raise()
        {
            var h = Changed;
            if (h != null) h();
        }

        /// <summary>Bytes in the unit that keeps the number short.</summary>
        public static string Bytes(long n)
        {
            if (n >= 1099511627776) return (n / 1099511627776.0).ToString("N2") + " TB";
            if (n >= 1073741824) return (n / 1073741824.0).ToString("N1") + " GB";
            if (n >= 1048576) return (n / 1048576.0).ToString("N1") + " MB";
            return (n / 1024.0).ToString("N0") + " KB";
        }
    }
}
