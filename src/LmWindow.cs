// The window where the local model's fix is read before anything is changed.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace PitCrew
{
    partial class Main
    {
        void LmFix()
        {
            if (p == null || busy || builder != null || last == null || last.Ok || Missing()) return;
            var q = p; var problems = last.Problems.ToArray();
            string at = Boss.set["lm"] == "" ? LmStudio.Default : Boss.set["lm"].TrimEnd('/');
            Dictionary<string, string> sent; try { sent = LmStudio.Sources(q.Dir, problems); } catch (Exception x) { Warn(x.Message); return; }
            string kind = last.What, tail = ""; bool unload = Boss.set.Flag("lmUnload", false);
            if (kind != "" || sent.Count == 0) try { if (last.Log != null) tail = LmStudio.Digest(File.ReadAllLines(last.Log)); } catch (IOException) { }
            if (sent.Count == 0 && tail == "" && problems.Length == 0) { Info("There's no log to hand to LM Studio."); return; }
            Dictionary<string, string> fix = null; HttpWebRequest asking_ = null; bool closed = false;
            using (var w = new Form { Text = "Fix with LM Studio", BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(720), Ui.S(520)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false })
            {
                var t = Table(40, 44, 0, 44); t.Padding = new Padding(Ui.S(16), Ui.S(10), Ui.S(16), Ui.S(10));
                var why = Style(new Label(), 10, Ui.Dim, false); why.Text = "Sends " + (sent.Count == 0 ? "the important lines of the log" : "the errors and " + string.Join(", ", sent.Keys.Select(Path.GetFileName).ToArray())) + " to LM Studio.";
                var pick = new ComboBox { Width = Ui.S(380), DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.F(10) };
                var answer = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = true, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10) };
                Btn ask = null, apply = null;
                Action<Action> back = a => { try { if (!closed && w.IsHandleCreated) w.BeginInvoke(a); } catch (InvalidOperationException) { } };
                ask = new Btn("Ask", true, () =>
                {
                    if (pick.SelectedItem == null) return;
                    string model = (string)pick.SelectedItem; Boss.set["lmModel"] = model; fix = null; apply.Enabled = false; ask.Enabled = false;
                    answer.Text = "Thinking. A model on your own PC can take a few minutes..."; Log.Write("Asking LM Studio (" + model + ")");
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string text = null, err = null; bool cut = false;
                        try { text = LmStudio.Ask(at, model, kind, problems, sent, tail, r => asking_ = r, out cut); }
                        catch (OperationCanceledException) { return; } catch (Exception x) { err = x.Message; }
                        if (unload) LmStudio.Unload(at, model);
                        back(() =>
                        {
                            ask.Enabled = true; if (err != null) { answer.Text = err; return; }
                            var got = cut ? new Dictionary<string, string>() : LmStudio.Files(text, sent);
                            answer.Text = (cut ? "The answer ran out of room, so it can't be applied. Give the model a longer context in LM Studio.\r\n\r\n" : got.Count == 0 && sent.Count > 0 ? "There's no whole file in this answer to apply.\r\n\r\n" : "") + text.Replace("\r\n", "\n").Replace("\n", "\r\n");
                            fix = got; apply.Enabled = got.Count > 0;
                        });
                    });
                });
                apply = new Btn("Apply fix", false, () =>
                {
                    bool shrunk = fix.Any(f => f.Value.Length < sent[f.Key].Length * 0.6);
                    if (MessageBox.Show(w, "Replace " + string.Join(", ", fix.Keys.ToArray()) + " and compile?" + (shrunk ? "\n\nCareful: a new file is much shorter than the old one, so parts may be missing." : "") + "\n\nA small model can get code wrong. You can undo this.", "Pit Crew", MessageBoxButtons.OKCancel, shrunk ? MessageBoxIcon.Warning : MessageBoxIcon.Question) == DialogResult.OK) w.DialogResult = DialogResult.OK;
                });
                apply.Enabled = false; ask.Enabled = false;
                var no = new Btn("Close", false, () => w.DialogResult = DialogResult.Cancel);
                t.Controls.Add(why, 0, 0); t.Controls.Add(Flow(pick, ask), 0, 1); t.Controls.Add(answer, 0, 2); t.Controls.Add(Flow(apply, no), 0, 3); w.Controls.Add(t); w.CancelButton = no;
                w.Shown += (s, e) => ThreadPool.QueueUserWorkItem(_ =>
                {
                    string[] models = null; string err = null;
                    try { models = LmStudio.Models(at); } catch (Exception x) { err = x.Message; }
                    back(() =>
                    {
                        if (models == null || models.Length == 0) { answer.Text = err ?? "LM Studio has no chat model. Download one in LM Studio first."; return; }
                        pick.Items.AddRange(models); pick.SelectedIndex = Math.Max(0, Array.IndexOf(models, Boss.set["lmModel"])); ask.Enabled = true;
                    });
                });
                asking++;
                bool yes; try { yes = w.ShowDialog(this) == DialogResult.OK; } finally { asking--; closed = true; var r = asking_; if (r != null) r.Abort(); }
                if (!yes) return;
            }
            if (p != q || busy || builder != null) return;
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "PitCrew-lm-" + Guid.NewGuid().ToString("N"));
                var plan = new Plan { What = "LM Studio fix", Temp = tmp };
                foreach (var f in fix)
                {
                    string from = Path.Combine(tmp, f.Key), to = Path.Combine(q.Dir, f.Key.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(to) || File.ReadAllText(to) != sent[f.Key]) { Warn(f.Key + " changed while you were reading, so nothing was replaced. Ask again."); return; }
                    Directory.CreateDirectory(Path.GetDirectoryName(from)); File.WriteAllText(from, f.Value, new System.Text.UTF8Encoding(false));
                    plan.Copies.Add(new Copy { From = from, To = to, Replaces = true });
                }
                busy = true; forced = true; Buttons(); Do(plan, new string[0], q);
            }
            catch (Exception x) { Warn(x.Message); }
        }
    }
}
