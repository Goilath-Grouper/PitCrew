// What happens in Pit Crew when the Claude app uses it, and the window that connects the two.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PitCrew
{
    partial class Main
    {
        static bool listening;
        DateTime claudeHold = DateTime.MinValue;    // Claude is part way through its changes: don't compile yet
        bool byClaude, shareClaude, sharePost;
        string mute, question;                      // mute: collects what a box would have said, while nobody may be there to press it

        bool ClaudePosts { get { return (host ?? this).set.Flag("claudePost", false); } }
        bool Working { get { return builder != null || sharing != null || busy || poster != null || itch != null || forced; } }

        void ClaudeStart()
        {
            if (!set.Flag("claude", false)) return;
            try { ClaudeRegister(); } catch (Exception x) { Log.Write("Claude connection: " + x.Message); }
            if (!listening) { listening = true; Mcp.Listen(Handle); }
        }

        /// <summary>Also run at every start, so it follows Pit Crew when that was updated or moved.</summary>
        bool ClaudeRegister()
        {
            var at = Mcp.Configs(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            if (at.Length == 0) throw new Oops("The Claude app isn't installed on this PC. Get it from claude.ai/download, open it once, then try again.");
            string b = Mcp.Bridge(Application.ExecutablePath); bool any = false; foreach (var f in at) any |= Mcp.Register(f, b, Application.ExecutablePath); return any;
        }

        void ClaudePage()
        {
            using (var w = new Form { Text = "Claude", BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(620), Ui.S(300)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            {
                var t = Table(120, 34, 0, 40); t.Padding = new Padding(Ui.S(20), Ui.S(12), Ui.S(20), Ui.S(14));
                var why = Style(new Label(), 10, Ui.Dim, false); why.AutoEllipsis = false; why.TextAlign = ContentAlignment.TopLeft;
                why.Text = "Connect the Claude app on this PC, and Claude can use Pit Crew: read and change your project's code, compile, read the errors, pack the game, build the APK and post to players.\n\nPit Crew has to be running on this PC. Changes Claude makes are backed up, so you can undo them.";
                var may = Opt("Let Claude post to players without asking me each time", "claudePost", false, on => Log.Write("Claude posts without asking: " + (on ? "on" : "off"))); may.Width = Ui.S(560);
                var now = Style(new Label(), 10, Ui.Text, true); now.AutoEllipsis = false;
                Btn link = null; Action show = () => { bool on = set.Flag("claude", false); now.Text = on ? "Connected. If Claude doesn't show Pit Crew, quit Claude completely (right-click its icon by the clock) and open it again." : "Not connected."; link.Text = on ? "Disconnect" : "Connect"; link.Fit(); };
                link = new Btn("Connect", true, () =>
                {
                    bool on = !set.Flag("claude", false);
                    try
                    {
                        if (on) { ClaudeRegister(); set.Flag("claude", (object)true); if (!listening) { listening = true; Mcp.Listen(Handle); } }
                        else
                        {
                            foreach (var f in Mcp.Configs(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))) if (File.Exists(f)) Mcp.Register(f, null, null);
                            set.Flag("claude", (object)false);
                        }
                        Log.Write(on ? "Claude connected" : "Claude disconnected");
                    }
                    catch (Exception x) { Warn(x.Message); }
                    show();
                });
                var no = new Btn("Close", false, () => w.DialogResult = DialogResult.Cancel); show();
                t.Controls.Add(why, 0, 0); t.Controls.Add(may, 0, 1); t.Controls.Add(now, 0, 2); t.Controls.Add(Flow(link, no), 0, 3); w.Controls.Add(t); w.CancelButton = no; w.ShowDialog(this);
            }
        }

        // ---- requests, on their own thread

        KeyValuePair<bool, string> Handle(string name, Dictionary<string, object> args)
        {
            if (name == "wait")
            {
                // two quiet looks in a row, because packing hands over to posting
                int quiet = 0; for (int i = 0; i < 45 && quiet < 2; i++) { bool on = true; if (!Here(m => { on = m.Working && m.question == null && question == null; return ""; }, args).Key) break; quiet = on ? 0 : quiet + 1; Thread.Sleep(1000); }
                name = "status";
            }
            var r = Here(m => m.Use(name, args), args); if (r.Key && (name == "compile" || name == "undo_last_change")) Log.Write("Claude used " + name); return r;
        }

        /// <summary>Runs one thing in the window, on the tab that was meant.</summary>
        KeyValuePair<bool, string> Here(Func<Main, string> what, Dictionary<string, object> args)
        {
            string said = null; bool ok = false; var done = new ManualResetEvent(false);
            Post(() =>
            {
                try
                {
                    if (!set.Flag("claude", false)) throw new Oops("Claude is disconnected in Pit Crew. The user can connect it again with the Claude button there.");
                    object n; args.TryGetValue("project", out n); var m = Convert.ToString(n) == "2" ? second : this; if (m == null) throw new Oops("There is no second project open in Pit Crew.");
                    said = what(m); ok = true;
                }
                catch (Exception x) { said = x.Message; }
                finally { done.Set(); }
            });
            return done.WaitOne(60000) ? new KeyValuePair<bool, string>(ok, said) : new KeyValuePair<bool, string>(false, "Pit Crew didn't answer in time.");
        }

        static string Arg(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : null; }

        /// <summary>Does something that may want to show a box, and turns the box into an answer.</summary>
        void Quietly(Action a) { mute = ""; string said; try { a(); } finally { said = mute; mute = null; } if (said != "") throw new Oops(said); }

        void Free()
        {
            if (p == null) throw new Oops("No project is open in this tab of Pit Crew. The user has to choose one there.");
            if (Missing()) throw new Oops("The project's files are missing from " + p.Dir);
            if (question != null) throw new Oops("Pit Crew is waiting for the user to answer this on the PC: " + question);
            if (asking > 0 || (host ?? this).asking > 0) throw new Oops("A window is open in Pit Crew. The user has to close it first.");
            if (Working && !(forced && builder == null && !busy)) throw new Oops("Pit Crew is still working: " + head.Text + ". Call wait or stop first.");
        }
        void NoUnreal() { if (Engine.IsRunning()) throw new Oops("Unreal is open on the PC. Ask the user to save and close it first."); }

        string Use(string name, Dictionary<string, object> a)
        {
            switch (name)
            {
                case "status": return Status();
                case "compile":
                    Free(); NoUnreal(); if (!Engine.Valid(engine)) throw new Oops("Pit Crew doesn't know where Unreal " + p.Association + " is installed. The user has to press Compile now once and pick the folder.");
                    claudeHold = DateTime.MinValue; ForgetTries(); byClaude = true; try { Quietly(() => Start(true)); } catch { byClaude = false; throw; }
                    return "Compiling " + p.Name + ". Call wait for the result.";
                case "stop": if (builder == null && poster == null && itch == null && !thinking) throw new Oops(sharing != null ? "That runs in its own window. The user has to close it." : "Nothing is running."); CompileOrStop(); return "Stopping.";
                case "read_log": return ReadLog(Arg(a, "which") ?? "compile");
                case "list_files":
                    if (p == null) Free(); string has = Arg(a, "contains") ?? "";
                    var l = new[] { "Source", "Config", "Plugins" }.SelectMany(d => Sys.Files(Path.Combine(p.Dir, d))).Where(f => Sys.IsCode(f) || f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".uplugin", StringComparison.OrdinalIgnoreCase)).Select(f => Sys.Rel(p.Dir, f).Replace('\\', '/')).Where(f => f.IndexOf(has, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
                    return l.Length == 0 ? "No files." : string.Join("\n", l.Take(500).ToArray()) + (l.Length > 500 ? "\n...and " + (l.Length - 500) + " more. Use contains." : "");
                case "read_file":
                    if (p == null) Free(); string rf = Mcp.Inside(p.Dir, Arg(a, "path")); if (!File.Exists(rf)) throw new Oops("There is no such file."); if (new FileInfo(rf).Length > 400000) throw new Oops("That file is too big to read here."); return File.ReadAllText(rf);
                case "change_file": Free(); NoUnreal(); return ChangeFile(a);
                case "undo_last_change":
                    Free(); NoUnreal(); string b = Intake.LastBackup(p); if (b == null) throw new Oops("There is nothing to undo.");
                    string was = Intake.Restore(b, p); fp = null; claudeHold = DateTime.UtcNow.AddMinutes(3); p.Refresh(); Buttons(); return "Undone: " + was;
                case "build_phone_apk": Free(); NoUnreal(); if (!Engine.Valid(engine)) throw new Oops("Pit Crew doesn't know where Unreal is installed yet."); byClaude = true; try { Quietly(BuildPhone); } catch { byClaude = false; throw; } return "Building the APK. This can take a long time. Call wait.";
                case "package_game": Free(); NoUnreal(); return Package(a);
                case "post_to_players": Free(); CanPostNow(); Poster.Read(p.Dir, p.Name); string v = Builds.VersionIn(Path.Combine(p.Dir, "Saved", "Share")); Log.Write("Claude asked to post " + v); Post(() => PostGame(true));
                    return ClaudePosts ? "Posting version " + v + ". Call wait." : "Pit Crew now asks the user on the PC whether to post version " + v + ". Call wait. (They can allow posting without this question with the Claude button in Pit Crew.)";
            }
            throw new Oops("Pit Crew can't do that: " + name);
        }

        void CanPostNow()
        {
            if (Poster.RepoOf(p.Dir) == null) throw new Oops("This project doesn't say which GitHub page its players use (Updater\\Share\\repo.txt).");
            if (!GitHub.CanPost) throw new Oops("Pit Crew isn't signed in for posting. The user has to press Post to players once and sign in.");
        }

        string ChangeFile(Dictionary<string, object> a)
        {
            string path = Mcp.Inside(p.Dir, Arg(a, "path")), rel = Sys.Rel(p.Dir, path), was = File.Exists(path) ? File.ReadAllText(path) : null, now = Mcp.Changed(was, Arg(a, "old_text"), Arg(a, "new_text"), Arg(a, "content"));
            if (now == was) return "Nothing had to change.";
            // keep the marker some Windows files start with
            bool bom = false; if (was != null) using (var s = File.OpenRead(path)) bom = s.ReadByte() == 0xEF && s.ReadByte() == 0xBB;
            string tmp = Path.GetTempFileName();
            try { File.WriteAllText(tmp, now, new UTF8Encoding(bom)); var plan = new Plan { What = "Claude: " + Path.GetFileName(path) }; plan.Copies.Add(new Copy { From = tmp, To = path, Replaces = was != null }); Intake.Apply(plan, p); }
            finally { File.Delete(tmp); }
            fp = null; forced = false; claudeHold = DateTime.UtcNow.AddMinutes(3); p.Refresh(); Log.Write("Claude changed " + rel); Say(Light.Staged, "Claude changed " + Path.GetFileName(path), "It compiles when Claude is done, or press Compile now."); Buttons();
            return (was == null ? "Created " : "Changed ") + rel.Replace('\\', '/') + ". Call compile when all changes are in.";
        }

        string Package(Dictionary<string, object> a)
        {
            string v = (Arg(a, "version") ?? "").Trim(), notes = (Arg(a, "notes") ?? "").Trim(); bool post = (Arg(a, "post") ?? "").ToLowerInvariant() == "true";
            if (!File.Exists(ShareBat)) throw new Oops("This project has no Share Game.bat.");
            if (!SkipsQuestions(p.Dir) || Poster.RepoOf(p.Dir) == null) throw new Oops("This project's Share Game.bat asks questions in its own window, so the user has to run it.");
            if (!Regex.IsMatch(v, @"^\d{1,5}\.\d{1,5}\.\d{1,5}$")) throw new Oops("The version needs three numbers, like 1.2.0."); if (notes == "") throw new Oops("Write what's new for players in notes.");
            string packed = Builds.VersionIn(Path.Combine(p.Dir, "Saved", "Share")); if (packed != "" && new Version(v) <= new Version(packed)) throw new Oops("Version " + packed + " is already packed. Use a higher number.");
            if (post) CanPostNow(); Quietly(() => ReadyToShare());
            File.WriteAllText(Path.Combine(p.Dir, "Version.txt"), v + "\r\n"); File.WriteAllText(Path.Combine(p.Dir, "NOTES.txt"), notes.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n");
            shareClaude = true; sharePost = post; Log.Write("Claude is packing version " + v + (post ? " and posts it after" : ""));
            try { Quietly(() => Batch(ShareBat)); } catch { shareClaude = false; throw; }
            return "Packing version " + v + ". This can take a long time. Call wait." + (!post ? "" : ClaudePosts ? " It goes to players when it is done." : " When it is done, Pit Crew asks the user on the PC before it posts.");
        }

        string ReadLog(string which)
        {
            if (p == null) Free();
            string f = which == "package" ? Path.Combine(p.Dir, "Saved", "Share", "build.log") : Path.Combine(Sys.Home, "Logs", p.Name + (which == "phone" ? "-phone.log" : "-last.log"));
            if (!File.Exists(f)) throw new Oops("There is no such log yet.");
            return "Written " + File.GetLastWriteTime(f).ToString("g") + "\n" + LmStudio.Digest(File.ReadAllLines(f));
        }

        string Status()
        {
            var o = new StringBuilder("Pit Crew " + Updater.Current + "\n"); var top = host ?? this;
            foreach (var m in new[] { top, top.second }.Where(m => m != null))
            {
                o.Append("\nProject " + (m == top ? 1 : 2) + ": " + (m.p == null ? "none chosen" : m.p.Name + " at " + m.p.Dir) + "\nNow: " + m.head.Text + (m.info.Text == "" ? "" : ". " + m.info.Text) + (m.Working ? " (still working)" : "") + "\n");
                if (m.question != null) o.Append("Waiting for the user to answer this on the PC: " + m.question + "\n");
                if (m.p == null) continue;
                string v = VersionOf(m.p.Dir), packed = Builds.VersionIn(Path.Combine(m.p.Dir, "Saved", "Share")), repo = Poster.RepoOf(m.p.Dir);
                if (v != null) o.Append("Version: " + v + (packed == "" ? "" : ", last packed: " + packed) + "\n");
                if (repo != null) o.Append("Players' page: github.com/" + repo + (GitHub.CanPost ? "" : " (not signed in for posting)") + "\n");
                if (m.last == null || m.last.Ok) continue;
                o.Append("The last " + (m.last.What == "" ? "compile" : m.last.What) + (m.last.Stopped ? " was stopped.\n" : " failed." + (m.last.Help == "" ? "" : " " + m.last.Help) + "\n"));
                foreach (var e in m.last.Problems.Take(40)) o.Append("- " + e.ToString().Replace(m.p.Dir + Path.DirectorySeparatorChar, "") + "\n");
                if (m.last.Problems.Count == 0 && !m.last.Stopped) o.Append("No single error was found. Use read_log.\n");
            }
            o.Append("\nPosting to players: " + (ClaudePosts ? "allowed without asking the user." : "the user confirms each time on the PC.")); return o.ToString();
        }
    }
}
