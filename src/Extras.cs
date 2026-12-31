// Two projects as tabs, building for phones, going back to the last working code, and checks before sharing.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PitCrew
{
    partial class Main
    {
        // ---- tabs: the second project is a second copy of this screen inside the same window
        readonly Main host; Main second; Panel body; Control first; Btn tabOne, tabTwo;

        static string SecondHome { get { return Path.Combine(Sys.Home, "Second"); } }
        Main Other { get { return host != null ? host : second; } }

        void OpenSecond(bool asked)
        {
            if (second != null) { ShowTab(true); return; }
            // both versions usually have the same name, so an update found by itself could land in the wrong one
            if (set.Flag("addAuto", false))
            {
                set.Flag("addAuto", (object)false);
                foreach (var c in Boxes(this).Where(c => c.Text == "Add what it finds without asking")) c.Checked = false;
                Info("\"Add what it finds without asking\" is now off, so an update for one version can't land in the other by itself. Drop each update on the tab it belongs to.");
            }
            try { Sys.SeedSecond(Sys.Home, SecondHome); } catch (Exception x) { Warn("The second tab couldn't be set up.\n\n" + x.Message); return; }
            Log.Write("Open second project");
            second = new Main(this) { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.Fill };
            var strip = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Ui.S(40), Padding = new Padding(Ui.S(22), Ui.S(6), 0, 0), WrapContents = false };
            tabOne = new Btn("Project 1", false, () => ShowTab(false)); tabTwo = new Btn("Project 2", false, () => ShowTab(true));
            strip.Controls.Add(tabOne); strip.Controls.Add(tabTwo);
            body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            first = Controls[0]; Controls.Remove(first); body.Controls.Add(first); body.Controls.Add(second); Controls.Add(body); Controls.Add(strip);
            if (WindowState == FormWindowState.Normal) Height = Math.Min(Height + strip.Height, Screen.FromControl(this).WorkingArea.Height);
            second.Show();                    // gives it a window of its own, so its background work can report back
            set.Flag("tab2", (object)true); ShowTab(asked);
        }

        void ShowTab(bool two)
        {
            second.Visible = two; first.Visible = !two; (two ? (Control)second : first).BringToFront();
            tabOne.Main = !two; tabTwo.Main = two; NameTabs(); tabOne.Invalidate(); tabTwo.Invalidate();
        }

        void NameTabs()
        {
            if (second == null) return;
            foreach (var t in new[] { Tuple.Create(tabOne, this, "Project 1"), Tuple.Create(tabTwo, second, "Project 2") })
            {
                var m = t.Item2; string s = m.p == null ? t.Item3 : m.p.Name + (m.builder != null ? "  (compiling)" : m.last != null && !m.last.Ok ? "  (problem)" : "");
                if (t.Item1.Text != s) { t.Item1.Text = s; t.Item1.Fit(); }
            }
        }

        void CloseSecond()
        {
            if (second == null || second.busy || second.builder != null || second.sharing != null || second.poster != null || second.itch != null) { Warn("That tab is still working. Close it when it's finished."); return; }
            var strip = tabOne.Parent; second.clock.Stop(); body.Controls.Remove(second); second.Dispose(); second = null;
            body.Controls.Remove(first); Controls.Remove(body); Controls.Remove(strip); Controls.Add(first); first.Visible = true; body.Dispose(); strip.Dispose();
            set.Flag("tab2", (object)false); Log.Write("Closed second project");
        }

        // ---- a phone build

        void BuildPhone()
        {
            if (p == null || busy || builder != null || sharing != null || Missing() || !NeedEngine()) return;
            if (Engine.IsRunning()) { Warn("Close Unreal first. It can't pack your game while it's open."); return; }
            string uat = Path.Combine(engine, "Engine", "Build", "BatchFiles", "RunUAT.bat");
            if (!File.Exists(uat)) { Warn("Unreal's packaging tool isn't at " + uat); return; }
            string args = "BuildCookRun -project=\"" + p.File + "\" -platform=Android -cookflavor=ASTC -clientconfig=Development -build -cook -stage -pak -package -archive -archivedirectory=\"" + Path.Combine(p.Dir, "Saved", "Phone") + "\" -unattended -utf8output";
            var b = new Builder(p, engine); var q = p; var from = DateTime.UtcNow;
            b.Line += s => { lock (pending) pending.Append(s).Append("\r\n"); };
            b.Progress += (n, of) => Post(() => { if (of > 0) bar.Value = tree.Part = (double)n / of; });
            errors.Items.Clear(); log.Clear(); lock (pending) pending.Clear(); last = null; bar.Value = 0; tree.Part = -1; started = DateTime.Now; builder = b;
            Log.Write("Building for Android: " + args); Say(Light.Busy, "Building for your phone", "The first time takes a long while"); Tab(true); empty.Text = "Building. Problems show up here if there are any."; Buttons();
            buildThread = new System.Threading.Thread(() =>
            {
                Result r; try { r = b.RunPhone(uat, args); } catch (Exception x) { r = new Result { What = "phone build", Help = "The phone build couldn't start. " + x.Message }; }
                Post(() => PhoneDone(r, q, from));
            }) { IsBackground = true }; buildThread.Start();
        }

        void PhoneDone(Result r, Project q, DateTime from)
        {
            builder = null; byClaude = false; if (exiting) return; Flush(); fp = null; held = "*"; tree.Part = -1; bar.Value = 0;
            string dir = Path.Combine(q.Dir, "Saved", "Phone");
            bool made = r.Ok && Directory.Exists(dir) && Directory.GetFiles(dir, "*.apk", SearchOption.AllDirectories).Any(f => File.GetLastWriteTimeUtc(f) >= from.AddSeconds(-2));
            r.Ok = made; last = made ? null : r; foreach (var e in r.Problems) errors.Items.Add(e);
            Log.Write(made ? "Phone build made" : r.Stopped ? "Phone build stopped" : "No phone build was made" + string.Concat(r.Problems.Select(x => "\n" + x).ToArray()));
            Remember(q, (made ? "Phone APK built" : r.Stopped ? "Phone build stopped" : "Phone build failed") + " after " + Since(r.Took)); Tab(!made && r.Problems.Count > 0 ? false : showLog); Buttons();
            if (made) Say(Light.Green, "Phone build ready", "The APK is in Saved\\Phone. It took " + Since(r.Took) + "."); else Failed();
            if (!r.Stopped) { if (set.Flag("sound", true)) Sound.Play(made); Notify(q.Name + (made ? " APK is ready" : " APK wasn't built"), made ? "It's in Saved\\Phone." : "Click to see why.", made ? ToolTipIcon.Info : ToolTipIcon.Error); }
            if (made) try { Process.Start("explorer.exe", "\"" + dir + "\""); } catch (Exception) { }
        }

        // ---- back to the code that last compiled

        void BackToGood()
        {
            if (p == null || busy || builder != null || sharing != null || Missing()) return;
            if (Engine.IsRunning()) { Warn("Close Unreal first."); return; }
            Plan plan; try { plan = LastGood.Back(p); } catch (Exception x) { Warn(x.Message); return; }
            if (plan.Copies.Count + plan.Removes.Count == 0) { Info("Your code and settings are the same as when it last compiled."); return; }
            if (!Ask("Put the code and settings back to how they were when it last compiled?\n\n" + N(plan.Copies.Count) + " put back, " + N(plan.Removes.Count) + " removed. Game content isn't touched, and you can undo this.")) return;
            busy = true; Buttons(); Do(plan, new string[0], p);
        }

        void KeepGood(Project q, string built)
        {
            // only if nothing changed while it compiled, or the copy would hold code that was never built
            try { if (q.Fingerprint() == built) LastGood.Save(q); } catch (Exception x) { Log.Write("Couldn't keep a copy of the working code: " + x.Message); }
        }

        // ---- before packing

        bool ReadyToShare()
        {
            var no = new List<string>();
            if (Engine.IsRunning()) no.Add("Unreal is still open. Packing can fail, or miss changes you haven't saved.");
            try { var d = new DriveInfo(Path.GetPathRoot(p.Dir)); if (d.AvailableFreeSpace < 10L << 30) no.Add("Only " + (d.AvailableFreeSpace >> 30) + " GB is free on drive " + d.Name + " and packing needs a lot of room."); }
            catch (ArgumentException) { }
            catch (IOException) { }
            return no.Count == 0 || Ask(string.Join("\n\n", no.ToArray()) + "\n\nShare anyway?");
        }
    }
}
