using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Semaphore
{
    // New versions: looked for once a day when that is switched on (or when asked from the About page), where this
    // copy came from (see Updates). A newer one gets an entry at the top of the menu and one notice, both with
    // "Update" (see SelfUpdate); nothing is downloaded or installed until the user asks. The prices of the models from
    // LiteLLM come on the same daily round.
    sealed partial class TrayApp
    {
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer { Interval = 60 * 1000 };
        string newVersion, newVersionUrl;
        Updates.Result newVersionFound;
        bool updating;

        void StartUpdates()
        {
            // What came of an update just made, once; and the file of the replaced version, gone now.
            SelfUpdate.CleanUp();
            string[] done = SelfUpdate.TakeResult();
            if (done != null)
            {
                // A few seconds after the start, once the icon is in the tray.
                var later = new System.Windows.Forms.Timer { Interval = 3000 };
                later.Tick += (s, e) => { later.Stop(); later.Dispose(); Balloon(done[0], done[1], Level.Idle, 10000); };
                later.Start();
            }
            // The first look a minute after the start, then every hour whether a day has passed.
            updateTimer.Tick += (s, e) =>
            {
                updateTimer.Interval = 60 * 60 * 1000;
                if (AppPaths.IsSandbox) return;
                // The prices of the models from LiteLLM, on the same daily round.
                if (Config.PricesAuto && DateTime.Now.Ticks - Config.PricesTriedTicks >= TimeSpan.FromHours(23).Ticks)
                    LoadPricesNow(null);
                if (!Config.CheckUpdates) return;
                if (DateTime.Now.Ticks - Config.UpdateCheckedTicks < TimeSpan.FromHours(23).Ticks) return;
                CheckUpdatesNow(null);
            };
            updateTimer.Start();
        }

        // Loads LiteLLM's prices and applies them; also for the button in the settings. done gets the number of prices
        // that changed, or the error, on the UI thread.
        public void LoadPricesNow(Action<int, string> done)
        {
            ApiPrices.LoadLiteLlm((prices, error, fetched) => ui.Post(_ =>
            {
                int changed = 0;
                // The next try a day later once the file came, even if it held nothing to use (no reason to fetch
                // its 3 MB again within the day); an hour later when the network failed.
                Config.PricesTriedTicks = fetched ? DateTime.Now.Ticks : DateTime.Now.AddHours(-22).Ticks;
                if (error == null)
                {
                    changed = ApiPrices.Compare(prices).Count;
                    List<string> skipped = ApiPrices.Apply(prices, DateTime.Now);
                    changed = Math.Max(0, changed - skipped.Count);
                    Config.PricesLoadedTicks = DateTime.Now.Ticks;
                    Log.Write("Prices from LiteLLM applied, " + changed + " changed" + (skipped.Count > 0 ? ", left out: " + string.Join(", ", skipped) : ""));
                }
                Config.Save();
                if (done != null) done(changed, error);
            }, null));
        }

        // How current the prices are: the day they last came from LiteLLM, or the day the built-in ones were checked.
        internal DateTime PricesAsOf
        {
            get
            {
                DateTime loaded = Config.PricesLoadedTicks > 0 ? new DateTime(Config.PricesLoadedTicks) : DateTime.MinValue;
                return loaded > ApiPrices.BuiltInDate ? loaded.Date : ApiPrices.BuiltInDate;
            }
        }

        // Also for the About page; onResult runs on the UI thread.
        public void CheckUpdatesNow(Action<Updates.Result> onResult)
        {
            Updates.Check(r => ui.Post(_ =>
            {
                if (r.Error == null)
                {
                    Config.UpdateCheckedTicks = DateTime.Now.Ticks;
                    if (r.Newer)
                    {
                        newVersion = r.Latest;
                        newVersionFound = r;
                        newVersionUrl = string.IsNullOrEmpty(r.Url) ? AppInfo.RepoUrl + "/releases/latest" : r.Url;
                        if (Config.UpdateNotifiedVersion != r.Latest)
                        {
                            Config.UpdateNotifiedVersion = r.Latest;
                            if (!Paused)
                            {
                                if (AppInfo.WingetMachineWide)
                                    Balloon(Loc.T("update.title", r.Latest), Loc.T("update.text.winget", AppInfo.Version, AppInfo.WingetUpgrade),
                                        Level.Idle, 10000, Loc.T("btn.update.copy"), CopyUpgrade);
                                else
                                    Balloon(Loc.T("update.title", r.Latest), Loc.T("update.text", AppInfo.Version), Level.Idle, 10000, Loc.T("btn.update.now"), UpdateNow);
                            }
                        }
                    }
                    else { newVersion = null; newVersionFound = null; }
                    Config.Save();
                    BuildMenu();
                }
                if (onResult != null) onResult(r);
            }, null));
        }

        void OpenNewVersion()
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(newVersionUrl ?? AppInfo.RepoUrl + "/releases/latest") { UseShellExecute = true }); }
            catch { }
        }

        // "Update": the copy from GitHub replaces itself, the copy from winget hands over to winget; one installed by
        // winget for all users gets the command instead (it needs an administrator). Also for the About page.
        public void UpdateNow()
        {
            if (newVersionFound == null || updating) return;
            if (AppInfo.WingetMachineWide) { CopyUpgrade(); return; }
            updating = true;
            if (AppInfo.InstalledByWinget)
            {
                try
                {
                    SelfUpdate.StartWinget(AppInfo.Version, newVersion);
                    Quit();
                }
                catch (Exception ex)
                {
                    updating = false;
                    Log.Write("Update through winget could not start: " + ex.Message);
                    Balloon(Loc.T("update.failed.title"), Loc.T("update.failed.text", ex.Message), Level.Idle, 15000, Loc.T("btn.update.copy"), CopyUpgrade);
                }
                return;
            }
            SelfUpdate.FromGitHub(newVersionFound, icons[Level.Idle], Quit, error =>
            {
                updating = false;
                Balloon(Loc.T("update.failed.title"), Loc.T("update.failed.text", error), Level.Idle, 15000, Loc.T("toast.btn.download"), OpenNewVersion);
            });
        }

        // --update: looks for a newer version, and updates to it when there is one.
        void UpdateFromCommand()
        {
            Log.Write("Update asked from the command line");
            CheckUpdatesNow(r =>
            {
                if (r.Error == null && r.Newer) UpdateNow();
                else Log.Write("Update from the command line: " + (r.Error ?? "no newer version"));
            });
        }

        // A copy installed by winget for all users is updated by an administrator: the command goes to the clipboard,
        // with what to do first, since winget fails on the file of a running program.
        void CopyUpgrade()
        {
            try { Clipboard.SetText(AppInfo.WingetUpgrade); }
            catch (Exception ex) { Log.Write("Could not copy the winget command: " + ex.Message); }
            Log.Write("The winget command to update was copied");
            Balloon(Loc.T("update.copied.title"), Loc.T("update.copied.text", AppInfo.WingetUpgrade), Level.Idle, 15000,
                Loc.T("btn.update.notes"), OpenNewVersion);
        }

        void AddUpdateToMenu(ToolStripItemCollection items)
        {
            if (newVersion == null) return;
            bool command = AppInfo.WingetMachineWide;
            var item = new GuardedItem(Loc.T(command ? "menu.update.winget" : "menu.update", newVersion));
            item.ForeColor = Theme.Fore;
            item.Font = new Font(item.Font, FontStyle.Bold);
            if (command) item.Click += (o, e) => CopyUpgrade();
            else item.Click += (o, e) => UpdateNow();
            items.Add(item);
            items.Add(new ToolStripSeparator());
        }
    }
}
