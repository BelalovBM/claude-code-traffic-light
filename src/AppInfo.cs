using System.Reflection;

[assembly: AssemblyTitle("Claude Code Traffic Light")]
[assembly: AssemblyProduct("Claude Code Traffic Light")]
[assembly: AssemblyDescription("Tray traffic light for Claude Code: status, notifications and answers from the phone")]
[assembly: AssemblyCompany("BelalovBM")]
[assembly: AssemblyCopyright("Copyright © 2026 BelalovBM")]
[assembly: AssemblyVersion("0.9.17.0")]
[assembly: AssemblyFileVersion("0.9.17.0")]
[assembly: AssemblyInformationalVersion("0.9.17-beta")]
// The unit tests (tests\, run by tools\run-tests.ps1 and on every GitHub build) check the logic of internal classes.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ClaudeCodeTrafficLight.Tests")]

namespace Semaphore
{
    static class AppInfo
    {
        public const string Author = "BelalovBM";
        public const string Year = "2026";
        public const string LicenseUrl = "https://www.gnu.org/licenses/gpl-3.0.html";
        // Source code, new versions and problem reports.
        public const string RepoUrl = "https://github.com/BelalovBM/claude-code-traffic-light";
        // TRON network address for donations.
        public const string Wallet = "TUKeo9zL3YwwmBdh2pr2HfetANm32UtD4x";

        public static string Version
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); }
        }

        // The package in the Windows Package Manager catalog.
        public const string WingetId = "BelalovBM.ClaudeCodeTrafficLight";
        public const string WingetUpgrade = "winget upgrade --id " + WingetId;

        // winget puts a portable package in a folder of its own, ...\WinGet\Packages\<id>_<source>\ (under the
        // user's local application data, or under Program Files for a machine-wide install). A copy there is
        // updated by winget, which cannot replace the file while the program runs.
        public static bool InstalledByWinget { get { return FromWinget(AppPaths.ExePath); } }

        // The program's file as released: the copy from GitHub is replaced by the file of this name in the release.
        public const string ExeName = "ClaudeCodeTrafficLight.exe";

        // Installed by winget for all users (under Program Files): updating it needs an administrator, which the
        // button cannot be; the command is offered instead.
        public static bool WingetMachineWide { get { return InstalledByWinget && UnderProgramFiles(AppPaths.ExePath); } }

        internal static bool UnderProgramFiles(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            foreach (var folder in new[] { System.Environment.SpecialFolder.ProgramFiles, System.Environment.SpecialFolder.ProgramFilesX86 })
            {
                string root = System.Environment.GetFolderPath(folder);
                if (root.Length > 0 && exePath.StartsWith(root.TrimEnd('\\') + "\\", System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        internal static bool FromWinget(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            string p = exePath.Replace('/', '\\');
            return p.IndexOf(@"\WinGet\Packages\" + WingetId + "_", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
