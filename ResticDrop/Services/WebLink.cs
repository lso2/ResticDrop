using System.Diagnostics;

namespace ResticDrop.Services
{
    /// <summary>
    /// Opens a web address in whatever browser Windows is set to use.
    ///
    /// UseShellExecute is required. Without it .NET treats the address as an
    /// executable path and the call fails.
    /// </summary>
    public static class WebLink
    {
        public const string Site = "https://plexpixel.com";
        public const string Donate = "https://plexpixel.com/donate";
        public const string QuickPane = "https://plexpixel.com/apps/quickpane";
        public const string MultiDesk = "https://plexpixel.com/apps/multidesk";

        /// <summary>Returns the message Windows gave on failure, or an empty string.</summary>
        public static string Open(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return "";
            }
            catch (System.Exception ex)
            {
                return ex.Message;
            }
        }
    }
}
