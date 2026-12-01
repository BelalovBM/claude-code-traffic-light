using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Semaphore
{
    // Updating from the button of a newer version, the way this copy came.
    //
    // A copy from GitHub replaces itself: it downloads the program's file of the release next to itself, checks it
    // against the release's SHA256SUMS.txt (nothing else vouches for it: a file the program writes itself carries no
    // mark of the internet, so SmartScreen does not look at it), and swaps the files by renaming them. Windows lets a
    // running program's file be renamed, not replaced: the program becomes ".old", the new file takes its name, and the
    // path stays the same, so the hooks of Claude Code, autostart and shortcuts go on pointing at it. A hook started a
    // moment before runs on to its end from the old file; the next one starts the new.
    //
    // A copy from winget is updated by winget, which keeps account of the file it installed (a file replaced behind its
    // back would leave "winget list" showing the old version and "winget uninstall" refusing it). winget cannot replace
    // the file of a running program, so the program hands over to a PowerShell window and exits: the window says what
    // happens in the program's language, shows winget's own progress, tries again while a hook holds the file, and
    // always starts the program again.
    static class SelfUpdate
    {
        // Set by --after-update: the version this one replaced, for the notice after the start.
        public static string UpdatedFrom;

        internal static string TempFile(string name)
        {
            return Path.Combine(Path.GetTempPath(), "ClaudeCodeTrafficLight" + AppPaths.InstanceSuffix + "-" + name);
        }

        internal static string MarkerPath { get { return TempFile("update.json"); } }
        internal static string ResultPath { get { return TempFile("update-result.json"); } }
        internal static string ScriptPath { get { return TempFile("update.ps1"); } }

        // ---- the copy from GitHub ----

        // Downloads, checks and swaps, with a small window for the progress; restart is called once the new file is in
        // place and started, failed with the reason when nothing was changed.
        public static void FromGitHub(Updates.Result r, Icon icon, Action restart, Action<string> failed)
        {
            string exe = AppPaths.ExePath, fresh = exe + ".new";
            string exeUrl = r.ExeUrl ?? AppInfo.RepoUrl + "/releases/download/v" + r.Latest + "/" + AppInfo.ExeName;
            string sumsUrl = r.SumsUrl ?? AppInfo.RepoUrl + "/releases/download/v" + r.Latest + "/SHA256SUMS.txt";
            var form = new UpdateForm(Loc.T("update.progress.title", r.Latest), icon);
            form.Step(Loc.T("update.progress.download", r.Latest), 0);
            form.Show();
            SynchronizationContext ui = SynchronizationContext.Current;
            Log.Write("Update: downloading " + exeUrl);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string error = null;
                try
                {
                    try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
                    catch { }
                    string sums;
                    using (var wc = Client()) sums = wc.DownloadString(sumsUrl);
                    string want = Updates.ParseSum(sums, AppInfo.ExeName);
                    if (want == null) throw new InvalidDataException(Loc.T("update.failed.nosum"));
                    using (var wc = Client())
                    {
                        wc.DownloadProgressChanged += (s, e) => ui.Post(__ => form.Step(Loc.T("update.progress.download", r.Latest), e.ProgressPercentage), null);
                        wc.DownloadFileTaskAsync(new Uri(exeUrl), fresh).Wait();
                    }
                    ui.Post(__ => form.Step(Loc.T("update.progress.check"), 100), null);
                    string got = Sha256(fresh);
                    if (got != want)
                    {
                        Log.Write("Update: the downloaded file is " + got + ", the release gives " + want);
                        throw new InvalidDataException(Loc.T("update.failed.sum"));
                    }
                }
                catch (Exception ex)
                {
                    Exception inner = ex is AggregateException && ex.InnerException != null ? ex.InnerException : ex;
                    error = inner.Message;
                    TryDelete(fresh);
                }
                ui.Post(__ =>
                {
                    form.Close();
                    if (error == null) error = Swap(exe, fresh);
                    if (error == null)
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo(exe, "--after-update " + Process.GetCurrentProcess().Id + " " + AppInfo.Version)
                            {
                                UseShellExecute = false,
                                WorkingDirectory = Path.GetDirectoryName(exe),
                            });
                        }
                        catch (Exception ex)
                        {
                            error = ex.Message;
                            Undo(exe);
                        }
                    }
                    if (error != null)
                    {
                        Log.Write("Update failed, nothing changed: " + error);
                        failed(error);
                        return;
                    }
                    Log.Write("Update: version " + r.Latest + " is in place and started, this one exits");
                    restart();
                }, null);
            });
        }

        static WebClient Client()
        {
            var wc = new WebClient { Encoding = Encoding.UTF8 };
            wc.Headers[HttpRequestHeader.UserAgent] = "ClaudeCodeTrafficLight";
            return wc;
        }

        internal static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        // The running program's file becomes ".old" and the new one takes its name; null when done, otherwise why
        // not, with everything as it was.
        internal static string Swap(string exe, string fresh)
        {
            string old = exe + ".old";
            try
            {
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);
            }
            catch (Exception ex)
            {
                TryDelete(fresh);
                return ex.Message;
            }
            try
            {
                File.Move(fresh, exe);
                return null;
            }
            catch (Exception ex)
            {
                try { File.Move(old, exe); } catch { }
                TryDelete(fresh);
                return ex.Message;
            }
        }

        // The new file could not be started: the old one goes back.
        static void Undo(string exe)
        {
            try
            {
                File.Delete(exe);
                File.Move(exe + ".old", exe);
            }
            catch (Exception ex) { Log.Write("Update: could not put the old file back: " + ex.Message); }
        }

        // After a start: the file of the replaced version, once its process is gone, and a download left half-way.
        public static void CleanUp()
        {
            string exe = AppPaths.ExePath;
            if (string.IsNullOrEmpty(exe)) return;
            TryDelete(exe + ".old");
            TryDelete(exe + ".new");
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }

        // ---- the copy from winget ----

        // Writes the script, opens its window and notes that an update runs; the caller exits right after.
        public static void StartWinget(string from, string to)
        {
            TryDelete(ResultPath);
            string script = Script(Process.GetCurrentProcess().Id, AppPaths.ExePath, from, to);
            // PowerShell 5 reads a script without a byte order mark in the ANSI code page: the mark keeps the texts.
            File.WriteAllText(ScriptPath, script, new UTF8Encoding(true));
            Process p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + ScriptPath + "\"")
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetTempPath(),
            });
            File.WriteAllText(MarkerPath, "{\"pid\":" + p.Id + ",\"from\":\"" + from + "\",\"to\":\"" + to + "\"}", new UTF8Encoding(false));
            Log.Write("Update: winget upgrade " + from + " -> " + to + " handed over to PowerShell (" + p.Id + ")");
        }

        // winget's code for "no newer version applies" (APPINSTALLER_CLI_ERROR_UPDATE_NOT_APPLICABLE): trying again is
        // of no use.
        internal const int NotApplicable = -1978335189;
        internal const int Attempts = 5;

        // The script of the window. Texts in single quotes, with every kind of single quote PowerShell knows doubled.
        internal static string Script(int pid, string exe, string from, string to)
        {
            var b = new StringBuilder();
            b.AppendLine("$ErrorActionPreference = 'Continue'");
            b.AppendLine("try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }");
            b.AppendLine("$Host.UI.RawUI.WindowTitle = " + Q(Loc.T("ps.title", from, to)));
            b.AppendLine("Write-Host " + Q(Loc.T("ps.title", from, to)) + " -ForegroundColor Cyan");
            b.AppendLine("Write-Host " + Q(Loc.T("ps.keep")));
            b.AppendLine("Write-Host ''");
            b.AppendLine("Write-Host -NoNewline (" + Q(Loc.T("ps.wait")) + " + ' ')");
            b.AppendLine("$p = Get-Process -Id " + pid + " -ErrorAction SilentlyContinue");
            b.AppendLine("if ($p) { $null = $p.WaitForExit(30000) }");
            b.AppendLine("Write-Host " + Q(Loc.T("ps.done")));
            b.AppendLine("$code = 1");
            b.AppendLine("for ($i = 1; $i -le " + Attempts + "; $i++) {");
            b.AppendLine("  if ($i -eq 1) { Write-Host " + Q(Loc.T("ps.run")) + " }");
            b.AppendLine("  else { Write-Host (" + Q(Loc.T("ps.retry", "{0}", "{1}")) + " -f $i, " + Attempts + ") -ForegroundColor Yellow; Start-Sleep -Seconds 2 }");
            b.AppendLine("  & winget upgrade --id " + AppInfo.WingetId + " --exact --source winget --silent --accept-source-agreements --accept-package-agreements --disable-interactivity");
            b.AppendLine("  $code = $LASTEXITCODE");
            b.AppendLine("  if ($code -eq 0 -or $code -eq " + NotApplicable + ") { break }");
            b.AppendLine("}");
            b.AppendLine("Set-Content -LiteralPath " + Q(ResultPath) + " -Value ('{\"code\":' + $code + ',\"from\":\"" + from + "\",\"to\":\"" + to + "\"}') -Encoding UTF8");
            b.AppendLine("Remove-Item -LiteralPath " + Q(MarkerPath) + " -ErrorAction SilentlyContinue");
            b.AppendLine("Start-Process -FilePath " + Q(exe));
            b.AppendLine("if ($code -eq 0) { Write-Host " + Q(Loc.T("ps.ok", to)) + " -ForegroundColor Green; Start-Sleep -Seconds 3 }");
            b.AppendLine("else {");
            b.AppendLine("  Write-Host (" + Q(Loc.T("ps.fail", "{0}")) + " -f ('0x{0:X8}' -f $code)) -ForegroundColor Yellow");
            b.AppendLine("  Write-Host " + Q(Loc.T("ps.key")));
            // winget leaves events in the console's input: without emptying it first, the wait ends at once and the
            // window closes before the reason can be read.
            b.AppendLine("  Start-Sleep -Milliseconds 300; $Host.UI.RawUI.FlushInputBuffer()");
            b.AppendLine("  $null = $Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown')");
            b.AppendLine("}");
            return b.ToString();
        }

        internal static string Q(string s)
        {
            var b = new StringBuilder("'");
            foreach (char c in s ?? "")
            {
                b.Append(c);
                if (c == '\'' || c == '‘' || c == '’' || c == '‚' || c == '‛') b.Append(c);
            }
            return b.Append('\'').ToString();
        }

        // A start while the window of an update is open would hold the file winget is about to replace.
        public static bool WingetRunning()
        {
            try
            {
                if (!File.Exists(MarkerPath)) return false;
                int pid;
                var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(MarkerPath), "\"pid\":(\\d+)");
                if (!m.Success || !int.TryParse(m.Groups[1].Value, out pid)) return false;
                using (Process p = Process.GetProcessById(pid))
                    return p.ProcessName.Equals("powershell", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        // What came of an update, for one notice after the start: { title, text }, or null when there was none.
        public static string[] TakeResult()
        {
            try
            {
                if (UpdatedFrom != null)
                    return new[] { Loc.T("update.done.title", AppInfo.Version), Loc.T("update.done.text", UpdatedFrom) };
                if (File.Exists(ResultPath))
                {
                    string text = File.ReadAllText(ResultPath);
                    TryDelete(ResultPath);
                    TryDelete(ScriptPath);
                    var code = System.Text.RegularExpressions.Regex.Match(text, "\"code\":(-?\\d+)");
                    var from = System.Text.RegularExpressions.Regex.Match(text, "\"from\":\"([^\"]*)\"");
                    var to = System.Text.RegularExpressions.Regex.Match(text, "\"to\":\"([^\"]*)\"");
                    int c = code.Success ? int.Parse(code.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 1;
                    Log.Write("Update through winget ended with code " + c + ", running " + AppInfo.Version);
                    return Outcome(c, from.Success ? from.Groups[1].Value : "?", to.Success ? to.Groups[1].Value : "?", AppInfo.Version);
                }
                if (File.Exists(MarkerPath) && !WingetRunning())
                {
                    TryDelete(MarkerPath);
                    TryDelete(ScriptPath);
                    Log.Write("Update through winget did not finish (its window was closed)");
                    return new[] { Loc.T("update.failed.title"), Loc.T("update.interrupted", AppInfo.Version) };
                }
            }
            catch (Exception ex) { Log.Write("Update result could not be read: " + ex.Message); }
            return null;
        }

        // The version now running is what counts: winget's code alone could say "done" for an older one.
        internal static string[] Outcome(int code, string from, string to, string running)
        {
            if (code == 0 && !Updates.IsNewer(to, running))
                return new[] { Loc.T("update.done.title", running), Loc.T("update.done.text", from) };
            return new[] { Loc.T("update.failed.title"), Loc.T("update.failed.winget", "0x" + code.ToString("X8"), running) };
        }
    }

    // The progress of a download from GitHub: a line of text and a bar, nothing to press.
    sealed class UpdateForm : Form
    {
        readonly Label text = new Label();
        readonly ProgressBar bar = new ProgressBar();

        public UpdateForm(string title, Icon icon)
        {
            Text = title;
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Ui.S(380), Ui.S(84));
            Font = Ui.Font(9f);
            text.Left = Ui.S(16); text.Top = Ui.S(14); text.Width = Ui.S(348); text.Height = Ui.S(22);
            bar.Left = Ui.S(16); bar.Top = Ui.S(44); bar.Width = Ui.S(348); bar.Height = Ui.S(20);
            bar.Minimum = 0; bar.Maximum = 100;
            Controls.AddRange(new Control[] { text, bar });
            Theme.Apply(this);
        }

        public void Step(string what, int percent)
        {
            if (IsDisposed) return;
            text.Text = what;
            bar.Value = Math.Max(0, Math.Min(100, percent));
        }
    }
}
