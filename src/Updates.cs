using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace Semaphore
{
    // Whether a newer version is out, asked where this copy came from. A copy downloaded from GitHub asks GitHub: one
    // anonymous request for the latest release of this repository. A copy installed by winget asks winget, which
    // reads the same catalog its upgrade installs from: a version on GitHub reaches winget days later, and until then
    // telling of it would send the user to a "winget upgrade" that finds nothing. Off until switched on (or asked for
    // from the About page); nothing about the user or the computer is sent.
    static class Updates
    {
        const string LatestApi = "https://api.github.com/repos/BelalovBM/claude-code-traffic-light/releases/latest";

        public sealed class Result
        {
            public string Error;      // null when the check worked
            public string Latest;     // "0.9.6"
            public string Url;        // the release page
            public bool Newer;        // newer than this program
            public bool FromWinget;   // asked winget, not GitHub
            public string ExeUrl;     // the program's file in the release (GitHub only)
            public string SumsUrl;    // its SHA256SUMS.txt
        }

        // On a pool thread; done is called there with the result.
        public static void Check(Action<Result> done)
        {
            if (SelfCheckSetup.Active) { done(new Result { Error = "self-check" }); return; }
            if (AppInfo.InstalledByWinget) { ThreadPool.QueueUserWorkItem(_ => done(CheckWinget())); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var r = new Result();
                try
                {
                    try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
                    catch { }
                    var req = (HttpWebRequest)WebRequest.Create(LatestApi);
                    req.UserAgent = "ClaudeCodeTrafficLight";
                    req.Accept = "application/vnd.github+json";
                    req.Timeout = 15000;
                    req.ReadWriteTimeout = 15000;
                    string text;
                    using (var resp = req.GetResponse())
                    using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        text = reader.ReadToEnd();
                    var d = Json.Parse(text) as IDictionary<string, object>;
                    string tag = d != null && d.ContainsKey("tag_name") ? d["tag_name"] as string : null;
                    r.Url = d != null && d.ContainsKey("html_url") ? d["html_url"] as string : null;
                    r.Latest = tag == null ? null : tag.TrimStart('v', 'V');
                    if (r.Latest == null) r.Error = "no version in the answer";
                    else r.Newer = IsNewer(r.Latest, AppInfo.Version);
                    r.ExeUrl = Asset(d, AppInfo.ExeName);
                    r.SumsUrl = Asset(d, "SHA256SUMS.txt");
                }
                catch (Exception ex) { r.Error = ex.Message; }
                Log.Write(r.Error == null ? "Update check: latest " + r.Latest + (r.Newer ? ", newer than " + AppInfo.Version : ", this is current") : "Update check failed: " + r.Error);
                done(r);
            });
        }

        // The download address of a file of the release, or null.
        static string Asset(IDictionary<string, object> release, string name)
        {
            var assets = release != null && release.ContainsKey("assets") ? release["assets"] as System.Collections.IEnumerable : null;
            if (assets == null) return null;
            foreach (object o in assets)
            {
                var a = o as IDictionary<string, object>;
                if (a != null && a.ContainsKey("name") && string.Equals(a["name"] as string, name, StringComparison.OrdinalIgnoreCase))
                    return a.ContainsKey("browser_download_url") ? a["browser_download_url"] as string : null;
            }
            return null;
        }

        // "winget show" of this package, run hidden: the version winget would install now.
        static Result CheckWinget()
        {
            var r = new Result { FromWinget = true, Url = AppInfo.RepoUrl + "/releases" };
            try
            {
                string output = Winget("show --id " + AppInfo.WingetId + " --exact --source winget --disable-interactivity --accept-source-agreements", 60000);
                r.Latest = ParseWingetVersion(output);
                if (r.Latest == null) r.Error = "winget gave no version: " + Short(output);
                else
                {
                    r.Newer = IsNewer(r.Latest, AppInfo.Version);
                    r.Url = AppInfo.RepoUrl + "/releases/tag/v" + r.Latest;
                }
            }
            catch (Exception ex) { r.Error = "winget: " + ex.Message; }
            Log.Write(r.Error == null ? "Update check (winget): " + r.Latest + (r.Newer ? ", newer than " + AppInfo.Version : ", this is current") : "Update check (winget) failed: " + r.Error);
            return r;
        }

        static string Short(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > 200 ? s.Substring(0, 200) + "..." : s;
        }

        // Runs winget hidden and returns what it printed. winget is reached through the alias Windows puts on the PATH.
        static string Winget(string args, int timeout)
        {
            var psi = new System.Diagnostics.ProcessStartInfo("winget", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                var output = p.StandardOutput.ReadToEndAsync();
                var errors = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeout))
                {
                    try { p.Kill(); } catch { }
                    throw new TimeoutException("no answer in " + timeout / 1000 + " s");
                }
                return output.Result + "\n" + errors.Result;
            }
        }

        // The version in what "winget show" printed. Its labels are in the language of Windows ("Version:", "Версия:"),
        // so the value is taken by its look: the first "label: 1.2.3" just after the line naming the package.
        internal static string ParseWingetVersion(string output)
        {
            if (string.IsNullOrEmpty(output)) return null;
            string[] lines = output.Replace("\r", "").Split('\n');
            int start = Array.FindIndex(lines, l => l.IndexOf("[" + AppInfo.WingetId + "]", StringComparison.OrdinalIgnoreCase) >= 0);
            if (start < 0) return null;
            for (int i = start + 1; i < lines.Length && i <= start + 4; i++)
            {
                var m = System.Text.RegularExpressions.Regex.Match(lines[i], @"^[^:]{1,40}:\s*v?(\d+(?:\.\d+){1,3})\s*$");
                if (m.Success) return m.Groups[1].Value;
            }
            return null;
        }

        // The checksum given for a file in a SHA256SUMS.txt ("<hash>  <name>" per line), in lower case, or null.
        internal static string ParseSum(string sums, string name)
        {
            if (sums == null) return null;
            foreach (string raw in sums.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length < 66 || line[64] != ' ') continue;
                string file = line.Substring(64).Trim().TrimStart('*');
                if (string.Equals(file, name, StringComparison.OrdinalIgnoreCase)) return line.Substring(0, 64).ToLowerInvariant();
            }
            return null;
        }

        // "0.10.0" is newer than "0.9.5": the numbers compare, not the text. A "-beta" ending is ignored.
        internal static bool IsNewer(string latest, string current)
        {
            Version a, b;
            return Version.TryParse(Numbers(latest), out a) && Version.TryParse(Numbers(current), out b) && a > b;
        }

        static string Numbers(string v)
        {
            int dash = v.IndexOf('-');
            if (dash >= 0) v = v.Substring(0, dash);
            return v.Split('.').Length == 1 ? v + ".0" : v;
        }
    }
}
