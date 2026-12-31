// Everything else a model in LM Studio does here: fixing by itself, checking new code, notes, questions, and the window with its settings.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PitCrew
{
    partial class Main
    {
        const int MostTries = 3;
        bool thinking, thinkStop; HttpWebRequest thinkAsk;                                  // the model is working on something in the main window
        int tries; Result firstBad; readonly List<string> fixBacks = new List<string>(); readonly Dictionary<string, string> wrote = new Dictionary<string, string>();

        Main Boss { get { return host ?? this; } }
        string LmAt { get { return Boss.set["lm"] == "" ? LmStudio.Default : Boss.set["lm"].TrimEnd('/'); } }

        /// <summary>Runs work with the chosen model on the side, unloads the model if asked to, then reports back here.</summary>
        void WithModel<T>(Func<string, string, T> work, Action<T, string> done)
        {
            string at = LmAt, model = Boss.set["lmModel"]; bool unload = Boss.set.Flag("lmUnload", false);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                T got = default(T); string err = null;
                try
                {
                    var all = LmStudio.Models(at); if (all.Length == 0) throw new Oops("LM Studio has no chat model. Download one in LM Studio first.");
                    if (!all.Contains(model)) model = all[0];
                    try { got = work(at, model); } finally { if (unload && LmStudio.Unload(at, model)) Log.Write("Unloaded " + model + " from LM Studio"); }
                }
                catch (OperationCanceledException) { err = "Stopped."; } catch (Exception x) { err = x.Message; Log.Write("LM Studio: " + x.Message); }
                Post(() => done(got, err));
            });
        }

        void Think(string h, string i) { thinking = busy = true; thinkStop = false; thinkAsk = null; bar.Value = 0; tree.Part = -1; Say(Light.Busy, h, i); Buttons(); }
        void Thought() { thinking = busy = false; thinkAsk = null; Buttons(); }
        void StopThinking() { thinkStop = true; compile.Enabled = false; var r = thinkAsk; if (r != null) r.Abort(); }
        Action<HttpWebRequest> Thinks { get { return r => { thinkAsk = r; if (thinkStop) throw new OperationCanceledException(); }; } }

        // ---- fixing by itself

        void ForgetTries() { tries = 0; firstBad = null; fixBacks.Clear(); wrote.Clear(); }

        /// <summary>After a failed compile: ask for a fix, put it in and compile again. False when there is nothing it can do.</summary>
        bool TryFix(Result r, Project q)
        {
            if (tries == 0) { ForgetTries(); firstBad = r; }
            if (tries >= MostTries) { GiveUp("LM Studio tried " + MostTries + " times and it still doesn't compile."); return true; }
            Dictionary<string, string> sent; try { sent = LmStudio.Sources(q.Dir, r.Problems); } catch (IOException) { sent = new Dictionary<string, string>(); }
            if (sent.Count == 0) { if (tries == 0) return false; GiveUp("LM Studio's last change left an error it can't fix."); return true; }
            tries++; string n = "Try " + tries + " of " + MostTries + ". You can press Stop."; Log.Write("LM Studio is fixing it, try " + tries); Think("LM Studio is fixing it", n);
            WithModel((at, model) =>
            {
                bool cut; string a = LmStudio.Ask(at, model, "", r.Problems, sent, "", Thinks, out cut); Log.Write("LM Studio says:\n" + a);
                if (cut) throw new Oops("The answer ran out of room. Give the model a longer context in LM Studio.");
                var fix = LmStudio.Files(a, sent); if (fix.Count == 0) throw new Oops("LM Studio didn't have a fix.");
                if (fix.Any(f => f.Value.Length < sent[f.Key].Length * 0.6)) throw new Oops("LM Studio left parts of a file out, so its fix wasn't used.");
                foreach (var f in fix) if (File.ReadAllText(Path.Combine(q.Dir, f.Key)) != sent[f.Key]) throw new Oops("Your files changed meanwhile, so the fix wasn't used.");
                if (Engine.IsRunning()) throw new Oops("Unreal was opened, so the fix wasn't used.");
                var plan = new Plan { What = "LM Studio fix, try " + tries, Temp = Path.Combine(Path.GetTempPath(), "PitCrew-lm-" + Guid.NewGuid().ToString("N")) };
                try
                {
                    foreach (var f in fix)
                    {
                        string from = Path.Combine(plan.Temp, f.Key); Directory.CreateDirectory(Path.GetDirectoryName(from)); File.WriteAllText(from, f.Value, new UTF8Encoding(false));
                        plan.Copies.Add(new Copy { From = from, To = Path.Combine(q.Dir, f.Key.Replace('/', Path.DirectorySeparatorChar)), Replaces = true });
                    }
                    if (thinkStop) throw new OperationCanceledException();
                    Intake.Apply(plan, q);
                }
                finally { plan.Clean(); }
                return Tuple.Create(Intake.LastBackup(q), fix);
            }, (got, err) =>
            {
                Thought(); if (exiting) return;
                if (err != null) { GiveUp(err); return; }
                fixBacks.Add(got.Item1); foreach (var f in got.Item2) wrote[f.Key] = f.Value;
                try { q.Refresh(); } catch (Exception) { }
                forced = true; Say(Light.Staged, "Fix added", "Compiling again.");
            });
            return true;
        }

        /// <summary>Puts the files back as they were before the first try, with the first errors showing.</summary>
        void GiveUp(string why)
        {
            var bad = firstBad; bool back = false; var q = p;
            if (fixBacks.Count > 0)
                try
                {
                    if (wrote.All(f => File.ReadAllText(Path.Combine(q.Dir, f.Key)) == f.Value)) { foreach (var b in Enumerable.Reverse(fixBacks)) Intake.Restore(b, q); back = true; }
                    else why += " You changed those files too, so they were left as they are.";
                }
                catch (Exception x) { why += " Not every file could be put back: " + x.Message; }
            ForgetTries(); if (back || bad != null && last == null) { last = bad; errors.Items.Clear(); foreach (var e in bad.Problems) errors.Items.Add(e); }
            try { fp = failedFp = q.Fingerprint(); } catch (Exception) { }
            forced = false; Log.Write("LM Studio gave up: " + why); Tab(false); Buttons(); Failed(); info.Text = why + (back ? " Your files are back as they were." : ""); if (why != "Stopped.") Notify(q.Name + " still doesn't compile", info.Text, ToolTipIcon.Error); sentAt = DateTime.UtcNow;          // keeps this line up for a while
        }

        // ---- looking over new code before it goes in

        void CheckFirst(Plan plan, Action go, Action no)
        {
            var files = new Dictionary<string, string>(); int room = 60000;
            foreach (var c in plan.Copies.Where(c => Sys.IsCode(c.To) && c.To.IndexOf("ThirdParty", StringComparison.OrdinalIgnoreCase) < 0)) try { string t = File.ReadAllText(c.From); if (t.Length <= room) { room -= t.Length; files[Path.GetFileName(c.To)] = t; } } catch (IOException) { }
            if (files.Count == 0) { go(); return; }
            Think("Checking the new code", "LM Studio is reading " + N(files.Count) + ". Press Stop to skip this.");
            WithModel((at, model) => LmStudio.Review(at, model, files, Thinks), (said, err) =>
            {
                Thought(); busy = true; if (exiting) return;
                if (err != null || said == null) { Log.Write("Checked the new code: " + (err ?? "nothing found")); go(); return; }
                Log.Write("LM Studio found: " + said);
                if (Ask("LM Studio thinks this won't compile:\n\n" + (said.Length > 1200 ? said.Substring(0, 1200) + "..." : said) + "\n\nIt can be wrong. Add the files anyway?")) go(); else no();
            });
        }

        // ---- release notes

        void DraftNotes(Btn b, TextBox text)
        {
            var q = p; string was = LastGood.Dir(q, "Packed");
            if (!Directory.Exists(was)) { Info("Pit Crew compares your code with the last version it packed, and it hasn't kept one yet. It keeps this one when you share it, so this works from the next version on."); return; }
            string old = b.Text; b.Text = "Writing..."; b.Enabled = false; b.Fit();
            WithModel((at, model) =>
            {
                string c = LmStudio.Changes(was, q.Dir); if (c == "") throw new Oops("No code has changed since the last version you packed.");
                return LmStudio.Notes(at, model, c, null);
            }, (said, err) =>
            {
                if (b.IsDisposed) return; b.Text = old; b.Enabled = true; b.Fit();
                if (err != null) Warn(err); else text.Text = said.Replace("\r\n", "\n").Replace("\n", "\r\n");
            });
        }

        // ---- the window with its settings, and questions about the project

        void LmPage()
        {
            HttpWebRequest running = null; bool closed = false;
            using (var w = new Form { Text = "LM Studio", BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(720), Ui.S(560)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false })
            {
                var t = Table(24, 42, 30, 30, 30, 28, 44, 0, 44); t.Padding = new Padding(Ui.S(16), Ui.S(10), Ui.S(16), Ui.S(10));
                var why = Style(new Label(), 10, Ui.Dim, false); why.Text = "In LM Studio, start the server in the Developer tab. Then pick a model here.";
                var at = new TextBox { Text = LmAt, Width = Ui.S(200), BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10), Margin = new Padding(0, Ui.S(7), Ui.S(8), 0) };
                var pick = new ComboBox { Width = Ui.S(330), DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.F(10), Margin = new Padding(0, Ui.S(6), Ui.S(8), 0) };
                var answer = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10) };
                pick.SelectedIndexChanged += (s, e) => Boss.set["lmModel"] = (string)pick.SelectedItem;
                Action<Action> back = a => { try { if (!closed && w.IsHandleCreated) w.BeginInvoke(a); } catch (InvalidOperationException) { } };
                Action find = () =>
                {
                    Uri u; if (!Uri.TryCreate(at.Text.Trim(), UriKind.Absolute, out u) || u.Scheme != "http" && u.Scheme != "https") { answer.Text = "The address should look like " + LmStudio.Default; return; }
                    Boss.set["lm"] = at.Text.Trim(); pick.Items.Clear(); answer.Text = "Looking for LM Studio..."; string where = LmAt;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string[] all = null; string err = null; try { all = LmStudio.Models(where); } catch (Exception x) { err = x.Message; }
                        back(() => { string keep = Boss.set["lmModel"]; answer.Text = err ?? (all.Length == 0 ? "LM Studio has no chat model. Download one in LM Studio first." : "Connected."); if (all != null && all.Length > 0) { pick.Items.AddRange(all); pick.SelectedIndex = Math.Max(0, Array.IndexOf(all, keep)); } });
                    });
                };
                Func<string, string, CheckBox> tick = (text, key) => { var c = Opt(text, key, false, null); c.Width = Ui.S(660); return c; };
                var ask = new TextBox { Width = Ui.S(570), BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(11), Margin = new Padding(0, Ui.S(6), Ui.S(8), 0) };
                Btn go = null; go = new Btn("Ask", true, () =>
                {
                    string qu = ask.Text.Trim(); if (qu == "" || p == null) return; var q = p; go.Enabled = false; answer.Text = "Reading your project..."; Log.Write("Asked LM Studio: " + qu);
                    WithModel((a, model) =>
                    {
                        var files = LmStudio.About(q.Dir, qu); if (files.Count == 0) throw new Oops("None of your code files mention that. Try other words.");
                        return LmStudio.Question(a, model, qu, files, r => running = r) + "\n\nLooked at: " + string.Join(", ", files.Keys.ToArray());
                    }, (said, err) => { if (closed) return; go.Enabled = true; answer.Text = (err ?? said).Replace("\r\n", "\n").Replace("\n", "\r\n"); });
                });
                var h = Style(new Label(), 10, Ui.Text, true); h.Text = p == null ? "Choose a project to ask about it" : "Ask about " + p.Name + ", such as \"where is the nitrous boost set?\"";
                go.Enabled = ask.Enabled = p != null; w.AcceptButton = go;
                var no = new Btn("Close", false, () => w.DialogResult = DialogResult.Cancel);
                t.Controls.Add(why, 0, 0); t.Controls.Add(Flow(at, pick, new Btn("Connect", false, find)), 0, 1);
                t.Controls.Add(tick("Fix failed compiles by itself (up to " + MostTries + " tries, then your files go back)", "lmFix"), 0, 2);
                t.Controls.Add(tick("Check code I drop in before adding it", "lmCheck"), 0, 3);
                t.Controls.Add(tick("Unload the model after each job, so Unreal gets the memory", "lmUnload"), 0, 4);
                t.Controls.Add(h, 0, 5); t.Controls.Add(Flow(ask, go), 0, 6); t.Controls.Add(answer, 0, 7); t.Controls.Add(Flow(no), 0, 8); w.Controls.Add(t); w.CancelButton = no;
                w.Shown += (s, e) => find();
                asking++; try { w.ShowDialog(this); } finally { asking--; closed = true; var r = running; if (r != null) r.Abort(); }
            }
        }
    }
}
