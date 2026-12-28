// The Plugins window: what's in the library, and what GitHub has.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PitCrew
{
    partial class Main
    {
        string PluginFolder { get { return set["pluginLib"] != "" ? set["pluginLib"] : Path.Combine(Sys.Home, "Plugins"); } }

        void RemovePlugin(PluginInfo one, Project q)
        {
            if (busy || builder != null || sharing != null) { Warn("Pit Crew is busy right now. Try again when it's finished."); return; }
            if (Engine.IsRunning()) { Warn("Close Unreal first, then remove it."); return; }
            busy = true; Buttons(); Log.Write("Removing plugin " + one.Name);
            var plan = new Plan { What = "Removed " + one.Name };
            try { plan.Removes.AddRange(Sys.Files(one.Dir, true)); } catch (Exception x) { Finish(plan); Warn(x.Message); return; }
            Do(plan, new string[0], q);
        }

        void PluginsWindow()
        {
            var q = p; string add = null; PluginInfo drop = null;
            string engineVersion = q == null ? "" : engine != null ? Engine.Version(engine) : q.Association;
            using (var w = new Form { Text = q == null ? "Plugins" : "Plugins for " + q.Name + " (Unreal " + engineVersion + ")", BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(720), Ui.S(520)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog, AllowDrop = true })
            {
                Func<ListBox> box = () => new ListBox { Dock = DockStyle.Fill, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.None, IntegralHeight = false, HorizontalScrollbar = true, Margin = new Padding(0, 0, 0, Ui.S(8)) };
                var mine = box(); var online = box();
                var words = new TextBox { Width = Ui.S(430), BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10) };
                var status = Style(new Label(), 9, Ui.Dim, false);
                var mineList = new List<PluginInfo>(); var onlineList = new List<Found>(); bool working = false;
                Action fill = () =>
                {
                    mine.Items.Clear();
                    try { mineList = PluginLib.List(PluginFolder); } catch (Exception x) { mineList = new List<PluginInfo>(); status.Text = x.Message; }
                    foreach (var i in mineList)
                    {
                        bool has = q != null && Directory.Exists(Path.Combine(q.Dir, "Plugins", i.Name));
                        mine.Items.Add(i.Name + (i.Version != "" ? " " + i.Version : "") + "   -   " + PluginLib.Check(i, engineVersion, !i.HasSource && i.HasBinaries).Text + (has ? "   (in this project)" : ""));
                    }
                    if (mineList.Count == 0) mine.Items.Add("Nothing here yet. Drop a plugin zip or folder on this window, or find one below.");
                };
                Action<string[]> import = paths =>
                {
                    int n = 0; try { Directory.CreateDirectory(PluginFolder); foreach (var f in paths) n += PluginLib.Import(f, PluginFolder); } catch (Exception x) { Warn(x.Message); }
                    if (n > 0) Log.Write("Added " + n + " plugin(s) to the library"); fill();
                };
                // network work runs on the side; the window may be closed before it answers
                Action<string, Func<object>, Action<object>> run = (say, work, then) =>
                {
                    if (working) return; working = true; status.Text = say;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        object got = null; string err = null; try { got = work(); } catch (Exception x) { err = x.Message; }
                        try { w.BeginInvoke((Action)(() => { working = false; if (err != null) { status.Text = ""; Log.Write("Plugins: " + err); Warn(err); } else then(got); })); }
                        catch (InvalidOperationException) { }
                    });
                };
                Action search = () =>
                {
                    string text = words.Text; Log.Write("Searching GitHub for plugins: " + text);
                    run("Searching GitHub and checking versions...", () => PluginLib.Search(text, engineVersion), got =>
                    {
                        onlineList = (List<Found>)got; online.Items.Clear();
                        foreach (var f in onlineList) online.Items.Add(f.Fit.Text + "   -   " + f.Repo + "   (" + f.Stars + " stars)   " + f.About);
                        status.Text = onlineList.Count == 0 ? "No plugins found. Try other words." : "Best matches first. The version check is what each plugin says about itself.";
                    });
                };

                var addIt = new Btn("Add to this project", true, () =>
                {
                    int n = mine.SelectedIndex; if (n < 0 || n >= mineList.Count) return;
                    if (q == null) { Warn("Choose your project first."); return; }
                    var fit = PluginLib.Check(mineList[n], engineVersion, !mineList[n].HasSource && mineList[n].HasBinaries);
                    if (fit.Rank == 2 && !Ask(mineList[n].Name + ": " + fit.Text + ".\n\nAdd it anyway? You can undo it.")) return;
                    add = mineList[n].Dir; w.Close();
                });
                var file = new Btn("Add a zip...", false, () => { using (var d = new OpenFileDialog { Filter = "Plugin zips|*.zip", Multiselect = true }) if (d.ShowDialog(w) == DialogResult.OK) import(d.FileNames); });
                var openLib = new Btn("Open library", false, () => { try { Directory.CreateDirectory(PluginFolder); System.Diagnostics.Process.Start(PluginFolder); } catch (Exception x) { Warn(x.Message); } });
                var move = new Btn("Library folder...", false, () => { using (var d = new FolderBrowserDialog { Description = "Choose where your plugins are kept", SelectedPath = PluginFolder }) if (d.ShowDialog(w) == DialogResult.OK) { set["pluginLib"] = d.SelectedPath; fill(); } });
                Btn take = null;
                take = new Btn("Remove from project...", false, () =>
                {
                    if (q == null) { Warn("Choose your project first."); return; }
                    var inside = PluginLib.List(Path.Combine(q.Dir, "Plugins"));
                    if (inside.Count == 0) { Warn(q.Name + " has no plugins of its own."); return; }
                    var menu = new ContextMenuStrip();
                    foreach (var i in inside)
                    {
                        var one = i;
                        menu.Items.Add(one.Name, null, (s, e) =>
                        {
                            bool listed = false; try { listed = File.ReadAllText(q.File).Contains("\"" + one.Name + "\""); } catch (IOException) { }
                            if (!Ask("Remove " + one.Name + " from " + q.Name + "?\n\nIts files are backed up, so you can undo it." + (listed ? "\n\nYour project file also lists it. Turn it off in Unreal's Plugins window first, or Unreal will say it's missing." : ""))) return;
                            drop = one; w.Close();
                        });
                    }
                    menu.Show(take, new Point(0, take.Height));
                });
                var find = new Btn("Find plugins", false, search);
                var get = new Btn("Download to library", false, () =>
                {
                    int n = online.SelectedIndex; if (n < 0 || n >= onlineList.Count) return;
                    var f = onlineList[n];
                    if (!Ask("Download " + f.Info.Name + " from github.com/" + f.Repo + "?\n\nLicense: " + (f.License == "" || f.License == "NOASSERTION" ? "not stated, check before you use it" : f.License) + "\n\nA plugin is code that runs on your PC when it compiles and when Unreal opens. Anyone can post one, so only download from people you trust.")) return;
                    string lib = PluginFolder;
                    run("Downloading " + f.Info.Name + "...", () => { Directory.CreateDirectory(lib); return PluginLib.Download(f, lib); }, got => { Log.Write("Downloaded plugin " + f.Repo); status.Text = f.Info.Name + " is in your library. Pick it above and press Add to this project."; fill(); });
                });
                var page = new Btn("View page", false, () => { int n = online.SelectedIndex; if (n >= 0 && n < onlineList.Count) Web("https://github.com/" + onlineList[n].Repo, "https://github.com/" + onlineList[n].Repo); });
                var fab = new Btn("Search Fab", false, () => { string u = "https://www.fab.com/search?q=" + Uri.EscapeDataString(words.Text.Trim()); Web(u, u); });

                var t = Table(24, 0, 40, 30, 34, 0, 24, 40); t.Padding = new Padding(Ui.S(20), Ui.S(12), Ui.S(20), Ui.S(12));
                var h1 = Style(new Label(), 10, Ui.Text, true); h1.Text = "Your library";
                var h2 = Style(new Label(), 10, Ui.Text, true); h2.Text = "Find more";
                t.Controls.Add(h1, 0, 0); t.Controls.Add(mine, 0, 1); t.Controls.Add(Flow(addIt, take, file, openLib, move), 0, 2); t.Controls.Add(h2, 0, 3);
                t.Controls.Add(Flow(words, find, fab), 0, 4); t.Controls.Add(online, 0, 5); t.Controls.Add(status, 0, 6); t.Controls.Add(Flow(get, page), 0, 7);
                words.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; search(); } };
                w.DragEnter += (s, e) => e.Effect = Dropped(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
                w.DragDrop += (s, e) => { var d = Dropped(e); if (d != null) import(d); };
                w.Controls.Add(t); fill(); w.ShowDialog(this);
            }
            // the usual way in: it asks first, keeps a backup, copies into Plugins and compiles
            if (add != null) Take(new[] { add });
            if (drop != null) RemovePlugin(drop, q);
        }
    }
}
