using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;


namespace PitCrew
{
    static class Ui
    {
        public static readonly Color Back = Color.FromArgb(22, 24, 28), Panel = Color.FromArgb(32, 35, 41), Line = Color.FromArgb(62, 67, 77),
            Text = Color.FromArgb(236, 238, 241), Dim = Color.FromArgb(164, 170, 181), Amber = Color.FromArgb(255, 176, 32), Green = Color.FromArgb(62, 207, 104), Red = Color.FromArgb(255, 92, 80);
        public static float K = 1;
        public static int S(int n) { return (int)Math.Round(n * K); }
        public static Font F(float pt, FontStyle s = FontStyle.Regular) { return new Font("Segoe UI", pt, s, GraphicsUnit.Point); }
        public static GraphicsPath Round(Rectangle r, int d)
        {
            var p = new GraphicsPath(); p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
        }
    }

    class Btn : Button
    {
        public bool Main; bool over, down;
        public Btn(string text, bool main, Action click)
        {
            Text = text; Main = main; Font = Ui.F(9.75f, main ? FontStyle.Bold : FontStyle.Regular); AutoSize = false; Margin = new Padding(0, 0, Ui.S(8), 0); Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Click += (s, e) => { Log.Write("Button: " + Text.Replace("&", "")); click(); }; Fit();
        }
        public void Fit() { Size = new Size(TextRenderer.MeasureText(Text.Replace("&", ""), Font).Width + Ui.S(26), Ui.S(34)); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (Font != null) Fit(); }
        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Parent == null || Parent.BackColor.A < 255 ? Ui.Back : Parent.BackColor);
            Color fill = Main ? (over ? Color.FromArgb(255, 193, 77) : Ui.Amber) : (over ? Color.FromArgb(56, 61, 70) : Color.FromArgb(43, 47, 55));
            if (down) fill = ControlPaint.Dark(fill, 0.02f);
            Color ink = Main ? Color.FromArgb(28, 22, 8) : Ui.Text;
            if (!Enabled) { fill = Color.FromArgb(36, 39, 45); ink = Color.FromArgb(112, 118, 128); }
            using (var p = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(8))) using (var b = new SolidBrush(fill)) { g.FillPath(b, p); if (Focused && ShowFocusCues) using (var n = new Pen(Ui.Text)) g.DrawPath(n, p); }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix));
        }
    }

    enum Light { Idle, Staged, Busy, Green, Red }

    /// <summary>A drag strip starting tree: ambers run while it compiles, then green or red.</summary>
    class Tree : Control
    {
        Light state; int step; public double Part = -1;
        public Tree() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; }
        public Light State { get { return state; } set { state = value; Invalidate(); } }
        public void Tick() { if (state == Light.Busy) { step++; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Ui.Back);
            int w = Ui.S(74), h = Height - 1, x = 0;
            using (var p = Ui.Round(new Rectangle(x, 0, w, h), Ui.S(14))) using (var b = new SolidBrush(Ui.Panel)) g.FillPath(b, p);
            float cell = h / 5.35f, d = Math.Min(cell * .74f, Ui.S(26));
            float y = cell * .42f;
            for (int i = 0; i < 2; i++) Bulb(g, x + w / 2f + (i == 0 ? -1 : 1) * Ui.S(13), y, Ui.S(10), Color.FromArgb(214, 226, 255), state != Light.Idle);
            for (int i = 0; i < 3; i++)
                Bulb(g, x + w / 2f, cell * (1.35f + i), d, Ui.Amber, state == Light.Busy && (Part >= 0 ? Part * 3 > i && (Part * 3 >= i + 1 || step % 2 == 0) : step % 4 > i));
            Bulb(g, x + w / 2f, cell * 4.45f, d, state == Light.Red ? Ui.Red : Ui.Green, state == Light.Green || state == Light.Red);
        }
        static void Bulb(Graphics g, float cx, float cy, float d, Color c, bool on)
        {
            if (on) for (int i = 3; i > 0; i--) using (var b = new SolidBrush(Color.FromArgb(26, c))) { float r = d + i * d * .22f; g.FillEllipse(b, cx - r / 2, cy - r / 2, r, r); }
            using (var b = new SolidBrush(on ? c : Color.FromArgb(c.R / 6 + 24, c.G / 6 + 24, c.B / 6 + 26))) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
        }
    }

    class Bar : Control
    {
        double v; public double Value { get { return v; } set { v = value; Invalidate(); } }
        public Bar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Ui.Panel);
            using (var b = new SolidBrush(Ui.Amber)) e.Graphics.FillRectangle(b, 0, 0, (float)(Width * Math.Max(0, Math.Min(1, v))), Height);
        }
    }

    class DropBox : Panel
    {
        public bool Hot; public DropBox() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Ui.Back; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Ui.Round(new Rectangle(1, 1, Width - 3, Height - 3), Ui.S(12))) using (var n = new Pen(Hot ? Ui.Amber : Ui.Line, Ui.S(Hot ? 2 : 1)) { DashStyle = DashStyle.Dash }) e.Graphics.DrawPath(n, p);
        }
    }

    class ErrorList : ListBox
    {
        readonly Font a = Ui.F(9.75f, FontStyle.Bold), b = Ui.F(9.75f);
        public ErrorList() { DrawMode = DrawMode.OwnerDrawVariable; BorderStyle = BorderStyle.None; BackColor = Ui.Panel; ForeColor = Ui.Text; IntegralHeight = false; Font = b; }
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
        protected override void OnMeasureItem(MeasureItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            int h = TextRenderer.MeasureText(e.Graphics, ((Problem)Items[e.Index]).Text, b, new Size(Math.Max(100, ClientSize.Width - Ui.S(48)), 9999), Wrap).Height;
            e.ItemHeight = Math.Min(250, h + a.Height + Ui.S(16));
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var q = (Problem)Items[e.Index]; var r = e.Bounds; bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var k = new SolidBrush(sel ? Color.FromArgb(50, 55, 64) : Ui.Panel)) e.Graphics.FillRectangle(k, r);
            string name; try { name = Path.GetFileName(q.File.Replace('\\', '/')); } catch (ArgumentException) { name = q.File; }
            string head = (name == "" ? "Unreal" : name) + (q.Line > 0 ? "  line " + q.Line : "") + (q.Code == "" ? "" : "  " + q.Code);
            int x = r.X + Ui.S(14), w = r.Width - Ui.S(28);
            TextRenderer.DrawText(e.Graphics, head, a, new Rectangle(x, r.Y + Ui.S(6), w, a.Height + 2), Ui.Red, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(e.Graphics, q.Text, b, new Rectangle(x, r.Y + Ui.S(6) + a.Height, w, r.Height - a.Height - Ui.S(8)), Ui.Text, Wrap);
        }
        int lastW;
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Items.Count == 0 || Width == lastW) return; lastW = Width;
            var all = Items.Cast<object>().ToArray(); int s = SelectedIndex; BeginUpdate(); Items.Clear(); Items.AddRange(all); SelectedIndex = s; EndUpdate();
        }
    }

    partial class Main : Form
    {
        readonly Settings set;
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 500 };
        readonly NotifyIcon tray;
        readonly Tree tree = new Tree(); readonly Bar bar = new Bar(); readonly DropBox drop = new DropBox();
        readonly Label title = new Label(), sub = new Label(), head = new Label(), info = new Label(), dropText = new Label();
        readonly ErrorList errors = new ErrorList(); readonly TextBox log = new TextBox(); readonly Label empty = new Label();
        readonly Btn lm, apk, good, play, history, share, post, choose, compile, open, send, copy, browse, paste, undo, tabErr, tabLog;
        readonly LinkLabel update = new LinkLabel(), where = new LinkLabel(); Update fresh; bool checking; DateTime nextCheck = DateTime.MinValue;
        readonly StringBuilder pending = new StringBuilder();

        Project p; string engine; Builder builder; Thread buildThread; Result last;
        string fp, failedFp; DateTime changed = DateTime.MinValue; bool scanning, busy, forced, exiting, trayTold, showLog; int ticks;
        string found; bool foundOld; readonly HashSet<string> ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime closeAsked = DateTime.MinValue, started; string buildFp;
        Process sharing; bool sharingGame; DateTime sharedFrom;   // the project's Share Game.bat, in its own window
        Poster poster; string upText = ""; double upPart; string held;    // held: a result that stays on screen until the files change. The rest: a finished game on its way to the players' page
        bool gone; int asking;              // the project's files were deleted; a message box is waiting for an answer

        static Label Style(Label l, float pt, Color c, bool bold) { l.Font = Ui.F(pt, bold ? FontStyle.Bold : FontStyle.Regular); l.ForeColor = c; l.AutoSize = false; l.Dock = DockStyle.Fill; l.AutoEllipsis = true; l.UseMnemonic = false; l.Margin = Padding.Empty; l.TextAlign = ContentAlignment.MiddleLeft; return l; }
        static TableLayoutPanel Table(params int[] rows)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = rows.Length };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int r in rows) t.RowStyles.Add(r == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, Ui.S(r)));
            return t;
        }
        static FlowLayoutPanel Flow(params Control[] c) { var f = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false }; f.Controls.AddRange(c); return f; }

        public Main() : this(null) { }

        Main(Main host)
        {
            this.host = host; set = new Settings(Path.Combine(host == null ? Sys.Home : SecondHome, "settings.txt")); tray = host == null ? new NotifyIcon() : host.tray;
            Log.On = set.Flag("log", true);
            Log.Write("---- Pit Crew " + Updater.Current + " started from " + Application.StartupPath + " on " + Environment.OSVersion.VersionString);
            Text = Updater.Installed(Application.ExecutablePath) ? "Pit Crew" : "Pit Crew (portable)"; BackColor = Ui.Back; ForeColor = Ui.Text; Font = Ui.F(9.75f); AutoScaleMode = AutoScaleMode.None; KeyPreview = true; AllowDrop = true; DoubleBuffered = true;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Ui.S(860), area.Width - 40), Math.Min(Ui.S(772), area.Height - 60)); MinimumSize = new Size(Math.Min(Ui.S(850), area.Width), Math.Min(Ui.S(600), area.Height)); StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { Icon = SystemIcons.Application; }

            choose = new Btn("Choose project", false, ChooseMenu); compile = new Btn("Compile now", true, CompileOrStop); open = new Btn("Open in Unreal", false, OpenUnreal); share = new Btn("Share game", false, ShareGame); post = new Btn("Post to players", false, PostGame); play = new Btn("Play game", false, () => Batch(PlayBat)); history = new Btn("History", false, History);
            send = new Btn("Send to Claude", true, SendToClaude); copy = new Btn("Copy errors", false, () => CopyErrors()); browse = new Btn("Browse...", false, Browse); paste = new Btn("Paste", false, () => PasteFiles(true));
            undo = new Btn("Undo last update", false, Undo); tabErr = new Btn("Problems", false, () => Tab(false)); apk = new Btn("Build phone APK", false, BuildPhone); good = new Btn("Back to last working", false, BackToGood); lm = new Btn("LM Studio fix", false, LmFix); tabLog = new Btn("Full log", false, () => Tab(true));

            // these two live in Windows, not in our folder: show what this PC really has, and follow the program if it was moved
            if (host == null) try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) set.Flag("startup", (object)(k != null && k.GetValue("PitCrew") != null)); if (set.Flag("startup", false)) StartWithWindows(true); } catch (Exception) { }
            if (host == null) try { bool on = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "Pit Crew.lnk")); set.Flag("sendto", (object)on); if (on) SendTo(true); } catch (Exception) { }

            var root = Table(58, 196, 74, 44, 0, 152, 24); root.Padding = new Padding(Ui.S(22), Ui.S(14), Ui.S(22), Ui.S(10));
            // project
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty }; top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var names = Table(30, 22); names.Controls.Add(Style(title, 14, Ui.Text, true), 0, 0); names.Controls.Add(Style(sub, 9, Ui.Dim, false), 0, 1);
            choose.Margin = new Padding(Ui.S(10), Ui.S(4), 0, 0); top.Controls.Add(names, 0, 0); top.Controls.Add(choose, 1, 0);
            // status
            var mid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty }; mid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(96))); mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); mid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            tree.Dock = DockStyle.Fill; tree.Margin = new Padding(0, Ui.S(6), 0, Ui.S(12));
            var st = Table(8, 46, 0, 18, 46); st.Controls.Add(Style(head, 20, Ui.Text, true), 0, 1); st.Controls.Add(Style(info, 10, Ui.Dim, false), 0, 2); info.TextAlign = ContentAlignment.TopLeft; info.AutoEllipsis = false; info.Padding = new Padding(Ui.S(3), 0, 0, 0);
            bar.Dock = DockStyle.Top; bar.Height = Ui.S(5); bar.Margin = new Padding(Ui.S(3), Ui.S(4), 0, 0); st.Controls.Add(bar, 0, 3);
            st.Controls.Add(Flow(compile, play, open, share, post, send, copy, lm), 0, 4); mid.Controls.Add(tree, 0, 0); mid.Controls.Add(st, 1, 0);
            // drop area
            drop.Dock = DockStyle.Fill; drop.Margin = new Padding(0, 0, 0, Ui.S(8));
            var dt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Color.Transparent, Padding = new Padding(Ui.S(16), Ui.S(15), Ui.S(8), 0) }; dt.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); dt.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Style(dropText, 10, Ui.Text, false); dropText.Dock = DockStyle.Top; dropText.Height = Ui.S(34);
            var df = Flow(browse, paste); df.Dock = DockStyle.None; df.AutoSize = true; dt.Controls.Add(dropText, 0, 0); dt.Controls.Add(df, 1, 0); drop.Controls.Add(dt);
            // results
            var tabs = Flow(tabErr, tabLog, history, undo, good, apk); tabs.Padding = new Padding(0, Ui.S(3), 0, 0);
            var box = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Panel, Margin = Padding.Empty, Padding = new Padding(Ui.S(2)) };
            errors.Dock = DockStyle.Fill; log.Dock = DockStyle.Fill; log.Multiline = true; log.ReadOnly = true; log.WordWrap = false; log.ScrollBars = ScrollBars.Both; log.BorderStyle = BorderStyle.None; log.BackColor = Ui.Panel; log.ForeColor = Ui.Dim; log.Font = new Font("Consolas", 9f); log.MaxLength = int.MaxValue; log.Visible = false;
            Style(empty, 10, Ui.Dim, false); empty.TextAlign = ContentAlignment.MiddleCenter; empty.BackColor = Ui.Panel;
            box.Controls.Add(empty); box.Controls.Add(errors); box.Controls.Add(log);
            errors.DoubleClick += (s, e) => OpenFile(); errors.Visible = false;
            // options
            var opts = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, Ui.S(8), 0, 0) };
            opts.Controls.AddRange(new Control[] {
                Opt("Compile when files change", "auto", true, null), Opt("Scan my folders for updates", "scan", true, on => { if (!on) { found = null; ShowDrop(); } }),
                Opt("Add what it finds without asking", "addAuto", false, on => { if (on && !Ask("Updates for your project that show up in your scanned folders will be copied in and compiled without asking.\n\nCompiling runs code from those files, so only scan folders where you know what gets saved. The old files are still backed up each time.")) throw new OperationCanceledException(); }),
                Opt("Open Unreal when done", "openAfter", false, null), Opt("Also check Blueprints", "blueprints", false, null),
                Opt("Start with Windows", "startup", false, StartWithWindows), Opt("Add to right-click \"Send to\"", "sendto", false, SendTo),
                Opt("Play a sound when done", "sound", true, on => { if (on) Sound.Play(true); }),
                Opt("Paste and send to Claude by itself", "autoSend", true, null),
                Opt("Keep a log for Claude", "log", true, on => { if (!on) Log.Write("Log turned off"); Log.On = on; }) });
            if (host != null) foreach (var c in opts.Controls.Cast<Control>().Where(c => c.Text == "Start with Windows" || c.Text.StartsWith("Add to right-click")).ToArray()) opts.Controls.Remove(c);       // those are for the whole PC
            var fold = new Btn("Folders to scan...", false, PickFolders); fold.Height = Ui.S(28); opts.Controls.Add(fold);
            var builds = new Btn("Build folders...", false, BuildFolders); builds.Height = Ui.S(28); opts.Controls.Add(builds);
            var shop = new Btn("itch.io...", false, ItchPage); shop.Height = Ui.S(28); opts.Controls.Add(shop);
            var plugs = new Btn("Plugins...", false, PluginsWindow); plugs.Height = Ui.S(28); opts.Controls.Add(plugs);
            var lms = new Btn("LM Studio...", false, LmPage); lms.Height = Ui.S(28); opts.Controls.Add(lms);
            if (host == null) { var cl = new Btn("Claude...", false, ClaudePage); cl.Height = Ui.S(28); opts.Controls.Add(cl); }
            root.Controls.Add(top, 0, 0); root.Controls.Add(mid, 0, 1); root.Controls.Add(drop, 0, 2); root.Controls.Add(tabs, 0, 3); root.Controls.Add(box, 0, 4); root.Controls.Add(opts, 0, 5);
            var foot = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            foot.Controls.Add(new Label { Text = "Version " + Updater.Current, AutoSize = true, ForeColor = Ui.Dim, Font = Ui.F(9), Margin = new Padding(0, Ui.S(3), Ui.S(10), 0) });
            update.Text = "Check for updates"; update.AutoSize = true; update.Font = Ui.F(9); update.LinkColor = update.ActiveLinkColor = Ui.Amber; update.LinkBehavior = LinkBehavior.HoverUnderline; update.Margin = new Padding(0, Ui.S(3), 0, 0); update.UseMnemonic = false;
            update.LinkClicked += (s, e) => { if (fresh != null) InstallUpdate(); else CheckUpdate(true); };
            if (host == null) foot.Controls.Add(update);
            where.Text = "Change Claude chat"; where.AutoSize = true; where.Font = update.Font; where.LinkColor = where.ActiveLinkColor = Ui.Amber; where.LinkBehavior = LinkBehavior.HoverUnderline; where.Margin = new Padding(Ui.S(14), Ui.S(3), 0, 0); where.Visible = false;
            where.LinkClicked += (s, e) => PickChat();
            var sign = new LinkLabel { AutoSize = true, Font = update.Font, LinkColor = Ui.Amber, ActiveLinkColor = Ui.Amber, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(Ui.S(14), Ui.S(3), 0, 0) };
            Action label = () => sign.Text = GitHub.SignedIn || GitHub.CanPost ? "Sign out of GitHub" : "Sign in to GitHub"; label();
            sign.LinkClicked += (s, e) =>
            {
                if (poster != null || itch != null) return;
                if (GitHub.SignedIn || GitHub.CanPost) { if (Ask("Sign out of GitHub on this PC?")) { GitHub.SignOut(); GitHub.SignOut(GitHub.Post_); Log.Write("Signed out of GitHub"); } label(); }
                else { bool done = SignIn(); Log.Write(done ? "Signed in to GitHub" : "GitHub sign-in closed without signing in"); label(); if (done) CheckUpdate(true); }
            };
            relabel = label; foot.Controls.Add(sign); foot.Controls.Add(where);
            var record = new LinkLabel { Text = "Show log", AutoSize = true, Font = update.Font, LinkColor = Ui.Amber, ActiveLinkColor = Ui.Amber, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(Ui.S(14), Ui.S(3), 0, 0) };
            record.LinkClicked += (s, e) => { Log.Write("Show log"); try { Process.Start("explorer.exe", "/select,\"" + Log.File + "\""); } catch (Exception x) { Warn("The log is at " + Log.File + "\n\n" + x.Message); } };
            foot.Controls.Add(record);
            {
                var two = new LinkLabel { Text = host == null ? "Open second project" : "Close this tab", AutoSize = true, Font = update.Font, LinkColor = Ui.Amber, ActiveLinkColor = Ui.Amber, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(Ui.S(14), Ui.S(3), 0, 0) };
                two.LinkClicked += (s, e) => { if (host == null) OpenSecond(true); else host.Post(host.CloseSecond); };
                foot.Controls.Add(two);
            }
            root.Controls.Add(foot, 0, 6);
            Controls.Add(root);

            if (host == null) {
            tray.Icon = Icon; tray.Text = "Pit Crew"; tray.Visible = true; tray.DoubleClick += (s, e) => Surface(); tray.BalloonTipClicked += (s, e) => Surface();
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("Open Pit Crew", null, (s, e) => Surface()); tray.ContextMenuStrip.Items.Add("Compile now", null, (s, e) => { if (builder == null) CompileOrStop(); }); tray.ContextMenuStrip.Items.Add("Exit", null, (s, e) => { exiting = true; Close(); });
            Shown += (s, e) => ClaudeStart();
            if (set.Flag("tab2", false)) Shown += (s, e) => OpenSecond(false);
            }

            if (set["folders"] == "") Folders = new[] { Downloads() };
            Tab(false); ShowDrop(); Say(Light.Idle, "Choose your project", "Drop its .uproject file anywhere on this window, or press Choose project.");
            string lp = Sys.OnThisDrive(set["project"], Application.StartupPath); if (lp != "") { if (File.Exists(lp)) UseProject(lp); else Say(Light.Idle, "Your project has moved", "It used to be at " + lp + ". Drop its .uproject file here to choose it again."); }
            Buttons(); clock.Tick += (s, e) => Tick(); clock.Start();
        }

        Action relabel = () => { };

        CheckBox Opt(string text, string key, bool def, Action<bool> act)
        {
            var set = key.StartsWith("lm") ? Boss.set : this.set;       // one LM Studio for both tabs
            var c = new CheckBox { Text = text, Checked = set.Flag(key, def), AutoSize = false, Size = new Size(Ui.S(262), Ui.S(28)), Margin = Padding.Empty, ForeColor = Ui.Text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseMnemonic = false };
            c.FlatAppearance.BorderColor = Ui.Dim; c.FlatAppearance.CheckedBackColor = Color.FromArgb(120, 84, 16); c.FlatAppearance.MouseOverBackColor = Ui.Panel;
            bool undoing = false;
            c.CheckedChanged += (s, e) =>
            {
                if (undoing) return;
                try { if (act != null) act(c.Checked); set.Flag(key, (object)c.Checked); Log.Write("Option \"" + text + "\" " + (c.Checked ? "on" : "off")); }
                catch (OperationCanceledException) { undoing = true; c.Checked = !c.Checked; undoing = false; }
                catch (Exception x) { undoing = true; c.Checked = !c.Checked; undoing = false; Warn("Windows didn't allow that change.\n\n" + x.Message); }
            };
            return c;
        }

        // ---- small helpers

        // the clock keeps ticking while a box is open, so it has to know not to start anything that could open another
        DialogResult Box(string m, MessageBoxButtons b, MessageBoxIcon i) { if (mute != null) { mute += (mute == "" ? "" : "\n") + m; return DialogResult.Cancel; } asking++; question = m; try { Log.Write("Message box: " + m); var a = MessageBox.Show(this, m, "Pit Crew", b, i); Log.Write("Answered: " + a); return a; } finally { asking--; question = null; } }
        void Warn(string m) { Box(m, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        bool Ask(string m) { return Box(m, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK; }
        void Say(Light l, string h, string i) { if (tree.State != l) tree.State = l; if (head.Text != h) { head.Text = h; Log.Write("Status: " + h + (i == "" ? "" : ". " + i)); } if (info.Text != i) info.Text = i; string t = "Pit Crew: " + h; if (host == null) tray.Text = t.Length > 62 ? t.Substring(0, 62) : t; }
        void Post(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }
        public void Surface() { if (host != null) { host.Surface(); host.ShowTab(true); return; } Show(); ShowInTaskbar = true; if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }
        void Notify(string t, string m, ToolTipIcon i) { Log.Write("Notice: " + t + ". " + m); var top = host ?? this; if (!Visible || top.WindowState == FormWindowState.Minimized || Form.ActiveForm != top) tray.ShowBalloonTip(6000, t, m, i); }

        void Tab(bool l)
        {
            showLog = l; log.Visible = l; bool any = errors.Items.Count > 0; errors.Visible = !l && any; empty.Visible = !l && !any;
            empty.Text = last == null ? "Anything that stops the compile shows up here." : last.Ok ? "No problems." : last.Stopped ? "Stopped before it finished." : "No clear error line was found. Press Full log to see everything Unreal said.";
            tabErr.Text = any ? "Problems (" + errors.Items.Count + ")" : "Problems"; tabErr.ForeColor = tabLog.ForeColor = Ui.Text;
            tabErr.Font = Ui.F(9.75f, l ? FontStyle.Regular : FontStyle.Bold); tabLog.Font = Ui.F(9.75f, l ? FontStyle.Bold : FontStyle.Regular); tabErr.Fit(); tabLog.Fit();
        }

        void Buttons()
        {
            bool ready = p != null && !busy && !gone && sharing == null, building = builder != null || poster != null || itch != null || thinking;
            compile.Text = building ? "Stop" : "Compile now"; compile.Enabled = building || ready; choose.Enabled = !busy && !building && sharing == null; browse.Enabled = paste.Enabled = choose.Enabled && !gone;
            share.Visible = p != null && File.Exists(ShareBat); share.Enabled = ready && !building; post.Visible = p != null && !send.Visible && Poster.RepoOf(p.Dir) != null && File.Exists(Poster.InfoOf(p.Dir)); post.Enabled = ready && !building; open.Enabled = ready && !building; send.Visible = copy.Visible = last != null && !last.Ok && !last.Stopped && !building;
            play.Visible = p != null && File.Exists(PlayBat) && !send.Visible; if (send.Visible) post.Visible = false; play.Enabled = ready && !building; lm.Visible = send.Visible; lm.Enabled = ready && !building; if (send.Visible) { if (last.What == "packaging") copy.Visible = false; else share.Visible = false; } apk.Visible = p != null; apk.Enabled = ready && !building; good.Visible = p != null && last != null && !last.Ok && LastGood.Has(p); good.Enabled = ready && !building; history.Visible = p != null; history.Enabled = ready && !building; undo.Visible = p != null && Intake.LastBackup(p) != null; undo.Enabled = ready && !building; bar.Visible = building; compile.Main = !send.Visible; compile.Invalidate(); where.Visible = p != null && set["chat|" + p.File] != "";
        }

        void ShowDrop()
        {
            drop.Hot = found != null; drop.Invalidate();
            dropText.Text = found != null ? (foundOld ? "Found: " : "New: ") + Path.GetFileName(found) + (foundOld ? " (already in the folder)" : "") : "Drop a zip, folder or code files here to add them";
            browse.Text = found != null ? "Add it" : "Browse..."; paste.Text = found != null ? "Ignore" : "Paste"; browse.Main = found != null; browse.Invalidate();
        }

        // ---- project

        void UseProject(string file)
        {
            if (Other != null && Other.p != null && string.Equals(Path.GetFullPath(file), Other.p.File, StringComparison.OrdinalIgnoreCase)) { Warn("That project is already open in the other tab."); return; }
            try { p = Project.Load(file); } catch (Exception x) { Warn(x.Message); return; }
            gone = false; held = null;
            engine = Engine.Find(p); string own = set["engine|" + p.Association]; if (engine == null && Engine.Valid(own)) engine = own;
            set["project"] = p.File;
            var rec = new[] { p.File }.Concat(set["recent"].Split('|')).Where(f => f != "").Distinct(StringComparer.OrdinalIgnoreCase).Take(8); set["recent"] = string.Join("|", rec.ToArray());
            title.Text = p.Name; string v = engine == null ? "Unreal not found" : "Unreal " + Engine.Version(engine);
            sub.Text = v + "   " + p.Dir; Log.Write("Project: " + p.File + " (" + v + (engine == null ? "" : " at " + engine) + ")"); fp = null; failedFp = null; last = null; ForgetTries(); claudeHold = DateTime.MinValue; sentAt = DateTime.MinValue; found = null; forced = false; ignored.Clear(); errors.Items.Clear(); log.Clear(); Tab(false); ShowDrop();
            if (engine == null) Say(Light.Red, "Unreal " + p.Association + " not found", "Press Compile now and show Pit Crew the folder it's installed in, for example D:\\SteamLibrary\\UE_" + p.Association + ".");
            else Say(Light.Staged, "Checking your files", "");
            Buttons();
        }

        bool NeedEngine()
        {
            if (Engine.Valid(engine)) return true;
            using (var d = new FolderBrowserDialog { Description = "Choose the folder Unreal " + p.Association + " is installed in. It has a folder named Engine inside." })
                while (d.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (var c in new[] { d.SelectedPath, Path.GetDirectoryName(d.SelectedPath), Path.Combine(d.SelectedPath, "UE_" + p.Association) })
                        if (Engine.Valid(c)) { set["engine|" + p.Association] = c; UseProject(p.File); return true; }
                    Warn("Unreal isn't in that folder. Pick the one with a folder named Engine inside, such as UE_" + p.Association + ".");
                }
            return false;
        }

        void ChooseMenu()
        {
            var m = new ContextMenuStrip(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in set["recent"].Split('|').Concat(Nearby()).Where(f => f != "" && File.Exists(f)).Take(16))
                if (seen.Add(f)) { string g = f; m.Items.Add((Path.GetFileNameWithoutExtension(f) + "   (" + Path.GetDirectoryName(f) + ")").Replace("&", "&&"), null, (s, e) => UseProject(g)); }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Browse for a .uproject file...", null, (s, e) => { using (var d = new OpenFileDialog { Filter = "Unreal project|*.uproject", Title = "Choose your Unreal project" }) if (d.ShowDialog(this) == DialogResult.OK) UseProject(d.FileName); });
            m.Show(choose, new Point(0, choose.Height));
        }

        IEnumerable<string> Nearby()
        {
            var list = new List<string>();
            foreach (var r in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Unreal Projects") }.Concat(Folders))
                try { if (Directory.Exists(r)) foreach (var d in Directory.GetDirectories(r)) { list.AddRange(Directory.GetFiles(d, "*.uproject")); } } catch (Exception) { }
            return list;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        static string Downloads()
        {
            string t = Environment.GetEnvironmentVariable("PITCREW_DOWNLOADS"); if (t != null) return t;
            try { IntPtr q; if (Sys.Windows && SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out q) == 0) { string s = Marshal.PtrToStringUni(q); Marshal.FreeCoTaskMem(q); return s; } } catch (Exception) { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        // ---- the loop

        /// <summary>Moves what Unreal has said since last time to the window and the record.</summary>
        void Flush()
        {
            string s; lock (pending) { if (pending.Length == 0) return; s = pending.ToString(); pending.Clear(); }
            log.AppendText(s); Log.Write("Unreal says:\n" + s);
        }

        void Tick()
        {
            ticks++; tree.Tick(); if (host == null) { Inbox(); NameTabs(); } if (DateTime.UtcNow > nextCheck) CheckUpdate(false);
            Flush();
            if (sharing != null) { if (sharing.HasExited) Shared(); return; }
            if (builder != null) { var t = DateTime.Now - started; if (ticks % 2 == 0) info.Text = Since(t) + (tree.Part >= 0 ? ", " + (int)(tree.Part * 100) + "% done" : ", getting ready"); return; }
            if (p == null || busy || scanning || asking > 0 || ticks % 4 != 0 || Missing()) return;
            scanning = true; var q = p; bool dl = set.Flag("scan", true) && (found == null || foundOld); var where = Folders; var from = where.ToDictionary(x => x, x => Ticks("since|" + x), StringComparer.OrdinalIgnoreCase);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string f = null, err = null; Intake.Find d = null; bool un = false;
                try { un = Engine.IsRunning(); f = q.Fingerprint(); if (dl) { string[] skip; lock (ignored) skip = ignored.ToArray(); d = Intake.Newest(q, where, x => from[x], skip); } } catch (Exception x) { err = x.Message; }
                Post(() => { scanning = false; if (q == p && !busy && builder == null && sharing == null && asking == 0 && !Missing()) Looked(f, d, un, err); });
            });
        }

        /// <summary>Deleted, moved or unplugged: say so once, quietly, and wait for it to come back.</summary>
        bool Missing()
        {
            if (File.Exists(p.File)) { if (gone) { gone = false; Say(Light.Staged, "Checking your files", ""); Buttons(); } return false; }
            if (!gone)
            {
                gone = true; fp = null; failedFp = null; forced = false; found = null; last = null; errors.Items.Clear(); Tab(showLog); ShowDrop(); Buttons();
                Say(Light.Idle, "Project files are missing", "They were deleted or moved. Put them back, or press Choose project. Nothing compiles until then.");
            }
            return true;
        }

        // ---- scanned folders

        string[] Folders
        {
            get { return set["folders"].Split('|').Where(x => x != "" && x != "-").ToArray(); }
            set
            {
                var old = Folders; bool first = set["folders"] == "";
                foreach (var f in value.Except(old, StringComparer.OrdinalIgnoreCase)) { set["added|" + f] = DateTime.UtcNow.Ticks.ToString(); set["since|" + f] = first ? DateTime.UtcNow.Ticks.ToString() : "0"; }
                set["folders"] = value.Length == 0 ? "-" : string.Join("|", value);
            }
        }
        DateTime Ticks(string key) { long n; long.TryParse(set[key], out n); return new DateTime(Math.Max(0, n), DateTimeKind.Utc); }

        void PickFolders()
        {
            using (var w = new Form { Text = "Folders to scan", BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(600), Ui.S(360)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog, AllowDrop = true })
            {
                var list = new ListBox { Dock = DockStyle.Fill, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.None, IntegralHeight = false, HorizontalScrollbar = true, Margin = new Padding(0, 0, 0, Ui.S(12)), SelectionMode = SelectionMode.MultiExtended };
                list.Items.AddRange(Folders);
                Action<string> put = f => { f = Path.GetFullPath(f); if (Directory.Exists(f) && !list.Items.Cast<string>().Contains(f, StringComparer.OrdinalIgnoreCase)) list.Items.Add(f); };
                Action take = () => { foreach (var o in list.SelectedItems.Cast<object>().ToArray()) list.Items.Remove(o); };
                w.DragEnter += (s, e) => e.Effect = Dropped(e) != null ? DragDropEffects.Link | DragDropEffects.Copy : DragDropEffects.None;
                w.DragDrop += (s, e) => { foreach (var f in Dropped(e) ?? new string[0]) put(f); };
                list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) take(); };
                var ok = new Btn("Save", true, () => w.DialogResult = DialogResult.OK); var no = new Btn("Cancel", false, () => w.DialogResult = DialogResult.Cancel);
                var add = new Btn("Add folder...", false, () => { using (var d = new FolderBrowserDialog { Description = "Choose a folder to scan for updates to your project" }) if (d.ShowDialog(w) == DialogResult.OK) put(d.SelectedPath); });
                var t = Table(66, 0, 40); t.Padding = new Padding(Ui.S(20), Ui.S(12), Ui.S(20), Ui.S(14));
                var why = Style(new Label(), 10, Ui.Dim, false); why.AutoEllipsis = false; why.TextAlign = ContentAlignment.TopLeft; why.Text = "Pit Crew looks here for zips, unpacked copies and code files that belong to the project you have open. You can also drop folders on this window.";
                t.Controls.Add(why, 0, 0); t.Controls.Add(list, 0, 1); t.Controls.Add(Flow(ok, no, add, new Btn("Remove", false, take)), 0, 2); w.Controls.Add(t); w.CancelButton = no;
                if (w.ShowDialog(this) != DialogResult.OK) return;
                Folders = list.Items.Cast<string>().ToArray(); found = null; ShowDrop();
            }
        }

        void Looked(string f, Intake.Find d, bool unreal, string err)
        {
            if (err != null) { Say(Light.Red, "Can't read the project", err); fp = null; return; }
            if (d != null && d.Path != found)
            {
                string home = Path.GetDirectoryName(d.Path); foundOld = d.When < Ticks("added|" + home);
                if (set.Flag("addAuto", false) && !foundOld && engine != null)
                {
                    if (unreal) { Say(Light.Staged, "Waiting for Unreal to close", Path.GetFileName(d.Path) + " goes in as soon as Unreal is closed."); return; }
                    Take(new[] { d.Path }, true); return;
                }
                found = d.Path; ShowDrop(); Notify("New files for " + p.Name, Path.GetFileName(d.Path) + " is in " + Path.GetFileName(home) + ". Click to add it.", ToolTipIcon.Info);
            }
            if (engine == null) return;
            if (f != fp) { fp = f; changed = DateTime.UtcNow; }
            bool dirty = f != set["built|" + p.File];
            if (held == "*") held = f;
            if (!dirty && !forced && held == f) { return; }
            held = null;
            if (!dirty && !forced) { if (last == null || last.Ok) Say(Light.Green, "Ready to run", last == null ? "Everything is compiled. Pit Crew is watching for changes." : (last.UpToDate ? "Unreal says everything was already up to date." : "Compiled in " + Since(last.Took) + ".") + " Watching for changes."); else Failed(); return; }
            bool auto = set.Flag("auto", true) && f != failedFp;
            if (!forced && !auto) { if (f == failedFp && last == null) return; if (f == failedFp) Failed(); else Say(Light.Staged, "Changes not compiled yet", "Automatic compiling is off. Press Compile now when you're ready."); return; }
            if (unreal) { Say(Light.Staged, "Waiting for Unreal to close", "Your files changed. Compiling starts by itself as soon as Unreal is closed."); return; }
            if (!forced && DateTime.UtcNow < claudeHold) { Say(Light.Staged, "Claude is changing files", "It compiles when Claude is done, or press Compile now."); return; }
            if (!forced && DateTime.UtcNow - changed < TimeSpan.FromSeconds(3)) { Say(Light.Staged, "Files are changing", "Starting in a moment."); return; }
            Start();
        }

        void Failed()
        {
            if (last.Stopped) { Say(Light.Staged, "Stopped", "Press Compile now to start again, or change a file."); return; }
            if (DateTime.UtcNow - sentAt < TimeSpan.FromSeconds(30)) return;      // leave the "press Ctrl+V" hint up for a while
            int n = errors.Items.Count; string h = last.Help != "" ? last.Help : n > 0 ? "Press Send to Claude to get it fixed. It compiles again as soon as the files change." : "Press Send to Claude to send the end of the log.";
            Say(Light.Red, last.What != "" ? "The " + last.What + " failed" : n == 0 ? "It didn't compile" : n == 1 ? "1 problem to fix" : n + " problems to fix", h);
        }

        static string Since(TimeSpan t) { return t.TotalMinutes >= 1 ? (int)t.TotalMinutes + " min " + t.Seconds + " s" : Math.Max(1, (int)t.TotalSeconds) + " s"; }

        void CompileOrStop()
        {
            if (thinking) { StopThinking(); return; }
            if (poster != null) { poster.Stop = true; compile.Enabled = false; Log.Write("Stop posting"); return; }
            if (itch != null) { itch.Stop = true; compile.Enabled = false; Log.Write("Stop sending to itch.io"); return; }
            if (builder != null) { var b = builder; compile.Enabled = false; ThreadPool.QueueUserWorkItem(_ => b.Stop()); return; }
            if (p == null || busy || sharing != null || Missing() || !NeedEngine()) return;
            if (Engine.IsRunning()) { if (!CloseUnreal("Unreal has to be closed while your game compiles.")) return; forced = true; Say(Light.Staged, "Waiting for Unreal to close", "If Unreal asks, save your work there."); return; }
            ForgetTries(); claudeHold = DateTime.MinValue; Start(true);
        }

        /// <summary>Asks first, then closes the windows the normal way, so Unreal can offer to save.</summary>
        bool CloseUnreal(string why)
        {
            if (!Ask(why + "\n\nPress OK and Pit Crew will ask Unreal to close. If you have unsaved work, Unreal asks you to save it first.")) return false;
            foreach (var q in Engine.Running()) using (q) try { q.CloseMainWindow(); } catch (Exception) { }
            return true;
        }

        void Start(bool asked = false)
        {
            forced = false;
            try { p.Refresh(); buildFp = p.Fingerprint(); }
            catch (Exception x)
            {
                // don't try these same files again by itself, and only interrupt someone who pressed the button
                failedFp = fp; Say(Light.Red, "Can't read the project", x.Message); if (asked) Warn("The project can't be read.\n\n" + x.Message); return;
            }
            var b = new Builder(p, engine); bool bp = set.Flag("blueprints", false); var q = p;
            b.Line += s => { lock (pending) pending.Append(s).Append("\r\n"); };
            b.Progress += (n, of) => Post(() => { if (of > 0) { bar.Value = tree.Part = (double)n / of; } });
            errors.Items.Clear(); log.Clear(); lock (pending) pending.Clear(); last = null; sentAt = DateTime.MinValue; bar.Value = 0; tree.Part = -1; started = DateTime.Now; builder = b;
            Log.Write("Compile started: " + Engine.BuildBat(engine) + " for " + p.File + (bp ? " (also checking Blueprints)" : "")); Say(Light.Busy, "Compiling", "Getting ready"); Tab(showLog); empty.Text = "Compiling. Problems show up here if there are any."; Buttons();
            buildThread = new Thread(() =>
            {
                Result r; try { r = b.Run(bp); } catch (Exception x) { r = new Result { Help = "The compile couldn't start. " + x.Message }; }
                Post(() => Done(r, q));
            }) { IsBackground = true }; buildThread.Start();
        }

        void Done(Result r, Project q)
        {
            builder = null; last = r; if (exiting) return;
            Flush(); Log.Write("Compile finished: " + (r.Ok ? "worked" : r.Stopped ? "stopped" : "failed") + " after " + Since(r.Took) + (r.Help == "" ? "" : ". " + r.Help) + string.Concat(r.Problems.Select(x => "\n" + x.File + " line " + x.Line + " " + x.Code + " " + x.Text).ToArray()));
            foreach (var e in r.Problems) errors.Items.Add(e);
            Remember(q, (r.Ok ? "Compiled" : r.Stopped ? "Stopped" : "Failed, " + r.Problems.Count + " problem(s)") + " after " + Since(r.Took));
            if (r.Ok) { set["built|" + q.File] = buildFp; failedFp = null; KeepGood(q, buildFp); if (tries > 0) { Log.Write("LM Studio fixed it"); Notify("LM Studio fixed it", "The change is under History, so you can undo it.", ToolTipIcon.Info); } ForgetTries(); Say(Light.Green, "Ready to run", "Compiled in " + Since(r.Took) + ". Watching for changes."); if (set.Flag("sound", true)) Sound.Play(true); Notify(q.Name + " is ready", "Compiled in " + Since(r.Took) + ".", ToolTipIcon.Info); }
            else if (r.Stopped && tries > 0) { failedFp = buildFp; GiveUp("Stopped."); }
            else if (!r.Stopped && !byClaude && Boss.set.Flag("lmFix", false) && TryFix(r, q)) { }
            else { failedFp = buildFp; Failed(); if (!r.Stopped) { if (set.Flag("sound", true)) Sound.Play(false); Notify(q.Name + " didn't compile", head.Text + ". Click to see.", ToolTipIcon.Error); } }
            Tab(r.Ok ? showLog : false); Buttons();
            if (r.Ok && !byClaude && set.Flag("openAfter", false)) OpenUnreal();
            byClaude = false;
        }

        // ---- the project's own Share Game.bat

        string PlayBat { get { return Path.Combine(p.Dir, "Play Game.bat"); } }
        string ShareBat { get { return Path.Combine(p.Dir, "Share Game.bat"); } }

        /// <summary>It asks questions of its own, so it gets a window. Nothing else is built or copied until that closes.</summary>
        void ShareGame() { if (p != null && !busy && builder == null && sharing == null && !Missing() && File.Exists(ShareBat) && ReadyToShare() && NewVersion()) Batch(ShareBat); }

        /// <summary>Players are only offered a build with a higher number, so ask for it, and for the notes, before packing. True to carry on.</summary>
        bool NewVersion()
        {
            string vf = Path.Combine(p.Dir, "Version.txt"), nf = Path.Combine(p.Dir, "NOTES.txt"), was, notes;
            try { if (!File.Exists(vf)) return true; was = File.ReadAllText(vf).Trim(); notes = File.Exists(nf) ? File.ReadAllText(nf).Replace("\r\n", "\n").Replace("\n", "\r\n").Trim() : ""; }
            catch (Exception) { return true; }              // Share Game reports unreadable files itself
            using (var w = new Form { Text = "New version of " + p.Name, BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(520), Ui.S(360)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            {
                var t = Table(24, 40, 24, 0, 40); t.Padding = new Padding(Ui.S(20), Ui.S(12), Ui.S(20), Ui.S(12));
                var h1 = Style(new Label(), 10, Ui.Text, true); h1.Text = "Version (it was " + was + ")";
                var h2 = Style(new Label(), 10, Ui.Text, true); h2.Text = "Patch notes";
                var ver = new TextBox { Text = Builds.Next(was, Builds.VersionIn(Path.Combine(p.Dir, "Saved", "Share"))), Width = Ui.S(160), BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(11) };
                var text = new TextBox { Text = notes, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10) };
                var ok = new Btn("Share game", true, () =>
                {
                    string v = ver.Text.Trim();
                    if (!Regex.IsMatch(v, @"^\d{1,5}\.\d{1,5}\.\d{1,5}$")) { Warn("The version needs three numbers, like 1.2.0."); return; }
                    string packed = Builds.VersionIn(Path.Combine(p.Dir, "Saved", "Share"));
                    if (packed != "" && new Version(v) <= new Version(packed) && !Ask("You already packed version " + packed + ". Players who have it won't be offered " + v + ".\n\nShare it anyway?")) return;
                    try
                    {
                        if (v != was) File.WriteAllText(vf, v + "\r\n");
                        if (text.Text.Trim() != notes) File.WriteAllText(nf, text.Text.Trim() + "\r\n");
                    }
                    catch (Exception x) { Warn("The version couldn't be saved.\n\n" + x.Message); return; }
                    Log.Write("Sharing version " + v); w.DialogResult = DialogResult.OK;
                });
                Btn draft = null; draft = new Btn("Draft with LM Studio", false, () => DraftNotes(draft, text));
                var no = new Btn("Cancel", false, () => w.DialogResult = DialogResult.Cancel);
                t.Controls.Add(h1, 0, 0); t.Controls.Add(ver, 0, 1); t.Controls.Add(h2, 0, 2); t.Controls.Add(text, 0, 3); t.Controls.Add(Flow(ok, no, draft), 0, 4);
                w.Controls.Add(t); w.CancelButton = no;
                return w.ShowDialog(this) == DialogResult.OK;
            }
        }

        /// <summary>Play Game.bat and Share Game.bat both build, so only one thing runs at a time.</summary>
        void Batch(string bat)
        {
            if (p == null || busy || builder != null || sharing != null || Missing() || !File.Exists(bat)) return;
            string name = Path.GetFileNameWithoutExtension(bat); bool share = bat == ShareBat;
            var start = new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = p.Dir };
            // Pit Crew does the posting, so skip the script's own "open the page" questions; its window then stays only if something failed
            if (share && Poster.RepoOf(p.Dir) != null && SkipsQuestions(p.Dir))
                start = new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe", "/c call \"" + Path.GetFileName(bat) + "\" -NoAsk" + (shareClaude ? "" : " || pause")) { UseShellExecute = true, WorkingDirectory = p.Dir };
            try { sharedFrom = DateTime.UtcNow; sharing = Process.Start(start); }
            catch (Exception x) { Warn(name + ".bat didn't start.\n\n" + x.Message); return; }
            if (sharing == null) return;
            sharingGame = share; Log.Write("Started " + bat);
            Say(Light.Staged, share ? "Sharing your game" : "Starting your game", "Answer any questions in the " + name + " window. Compiling waits until it closes." + (share && Poster.RepoOf(p.Dir) != null ? " Posting starts by itself afterwards." : "")); Buttons();
        }

        void Shared()
        {
            sharing.Dispose(); sharing = null; fp = null;
            bool claude = shareClaude, after = !claude || sharePost; shareClaude = false;
            if (!sharingGame) { held = null; Log.Write("Play Game window closed"); last = null; errors.Items.Clear(); Tab(showLog); Say(Light.Staged, "Checking your files", ""); Buttons(); return; }
            var made = new FileInfo(Path.Combine(p.Dir, "Saved", "Share", "latest.json"));
            bool packed = made.Exists && made.LastWriteTimeUtc >= sharedFrom.AddSeconds(-2);
            Log.Write("Share Game closed, " + (packed ? "a new game was packed" : "nothing new was packed"));
            // its window is gone by now, so keep the end of what Unreal wrote if it got that far
            var said = new FileInfo(Path.Combine(p.Dir, "Saved", "Share", "build.log"));
            if (!packed && said.Exists && said.LastWriteTimeUtc >= sharedFrom) try { var l = File.ReadAllLines(said.FullName); Log.Write("End of Saved\\Share\\build.log:\n" + string.Join("\n", l.Skip(Math.Max(0, l.Length - 60)).ToArray())); } catch (IOException) { }
            last = null; if (!packed && said.Exists && said.LastWriteTimeUtc >= sharedFrom) try { var l = File.ReadAllLines(said.FullName); last = new Result { What = "packaging", Log = said.FullName, Problems = Builder.Parse(l), Help = Builder.Explain(l) }; } catch (IOException) { }
            if (packed) try { LastGood.Save(p, "Packed"); } catch (Exception x) { Log.Write("Couldn't keep a copy of the packed code: " + x.Message); }
            held = packed ? "*" : null; errors.Items.Clear(); if (last != null) foreach (var e in last.Problems) errors.Items.Add(e); Tab(last == null && showLog); Buttons();
            if (last != null) { Failed(); if (!claude) Notify(p.Name + " wasn't packed", "Click to see why.", ToolTipIcon.Error); return; }
            string next = Poster.RepoOf(p.Dir) != null ? "If you don't post it now, press Post to players later." : "The files to post are in Saved\\Share.";
            Say(Light.Staged, packed ? "Game packed" : "Share Game closed", packed ? next : "No new game was packed.");
            if (packed) Notify(p.Name + " is packed", next, ToolTipIcon.Info);
            if (packed) KeepBuild(p);
            if (packed && after && Poster.RepoOf(p.Dir) != null) Post(() => PostGame(claude));      // goes straight on to posting, which asks before anything is public
        }

        /// <summary>Copies the newest packed game into the folder chosen for it. A big zip takes a while, so it runs on the side.</summary>
        void KeepBuild(Project q)
        {
            string latest = set["latest|" + q.File], old = set["old|" + q.File]; if (latest == "") return;
            string from = Path.Combine(q.Dir, "Saved", "Share");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string said = null, err = null;
                try { said = Builds.Keep(from, latest, old, DateTime.Now); } catch (Exception x) { err = x.Message; }
                Post(() =>
                {
                    if (err != null) { Log.Write("Couldn't copy the build: " + err); Warn("The new build couldn't be put in " + latest + ".\n\n" + err + "\n\nIt is still in Saved\\Share."); }
                    else if (said != null) { Log.Write(said); Notify("Latest build saved", said, ToolTipIcon.Info); TrimBuilds(Builds.OldFor(latest, old)); }
                });
            });
        }

        const int KeepOld = 5;

        void TrimBuilds(string old)
        {
            try
            {
                var extra = Builds.Extra(old, KeepOld); if (extra.Length == 0) return;
                string names = string.Join("\n", extra.Take(8).Select(Path.GetFileName).ToArray()) + (extra.Length > 8 ? "\nand " + (extra.Length - 8) + " more" : "");
                if (!Ask("Your old versions folder has more than " + KeepOld + " builds. Delete the oldest?\n\n" + names + "\n\nThis can't be undone. Cancel keeps them all.")) return;
                foreach (var d in extra) { Builds.Delete(d); Log.Write("Deleted old build " + d); }
            }
            catch (Exception x) { Warn("The old builds couldn't all be deleted.\n\n" + x.Message); }
        }

        void BuildFolders()
        {
            if (p == null) { Warn("Choose your project first."); return; }
            var q = p;
            using (var w = new Form { Text = "Build folders for " + q.Name, BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(600), Ui.S(340)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            {
                var t = Table(70, 22, 40, 22, 40, 0, 40); t.Padding = new Padding(Ui.S(20), Ui.S(12), Ui.S(20), Ui.S(14));
                var why = Style(new Label(), 10, Ui.Dim, false); why.AutoEllipsis = false; why.TextAlign = ContentAlignment.TopLeft; why.Text = "After Share game, a copy of the new build goes in the first folder. The one that was there moves to the second. Nothing is deleted.";
                t.Controls.Add(why, 0, 0);
                Func<string, string, int, Label> pick = (title, start, row) =>
                {
                    var h = Style(new Label(), 10, Ui.Text, true); h.Text = title; t.Controls.Add(h, 0, row);
                    var at = new Label { Tag = start, AutoSize = false, Width = Ui.S(350), Height = Ui.S(28), AutoEllipsis = true, UseMnemonic = false, ForeColor = Ui.Dim, TextAlign = ContentAlignment.MiddleLeft };
                    Action show = () => at.Text = (string)at.Tag != "" ? (string)at.Tag : row == 1 ? "Not set" : "\"Old versions\" inside the latest build folder"; show();
                    var choose = new Btn("Choose...", false, () => { using (var d = new FolderBrowserDialog { Description = title, SelectedPath = (string)at.Tag }) if (d.ShowDialog(w) == DialogResult.OK) { at.Tag = d.SelectedPath; show(); } });
                    var clear = new Btn("Clear", false, () => { at.Tag = ""; show(); });
                    t.Controls.Add(Flow(at, choose, clear), 0, row + 1); return at;
                };
                var latest = pick("Latest build folder", set["latest|" + q.File], 1);
                var old = pick("Old versions folder", set["old|" + q.File], 3);
                var ok = new Btn("Save", true, () => w.DialogResult = DialogResult.OK); var no = new Btn("Cancel", false, () => w.DialogResult = DialogResult.Cancel);
                t.Controls.Add(Flow(ok, no), 0, 6); w.Controls.Add(t); w.CancelButton = no;
                if (w.ShowDialog(this) != DialogResult.OK) return;
                set["latest|" + q.File] = (string)latest.Tag; set["old|" + q.File] = (string)old.Tag;
            }
            // a build that is already packed goes in straight away, unless that folder already holds it
            string now = set["latest|" + q.File];
            if (now != "" && !File.Exists(Path.Combine(now, "latest.json"))) KeepBuild(q);
        }

        static bool SkipsQuestions(string dir) { try { return File.ReadAllText(Path.Combine(dir, "Updater", "Share.ps1")).Contains("$NoAsk"); } catch (Exception) { return false; } }

        // ---- to the players' page

        void PostGame() { PostGame(false); }

        void PostGame(bool claude)
        {
            bool sure = claude && ClaudePosts;
            if (p == null || busy || builder != null || sharing != null || poster != null || Missing()) return;
            Poster q; try { q = Poster.Read(p.Dir, p.Name); } catch (Exception x) { Warn(x.Message); return; }
            if (!GitHub.CanPost) { bool ok = SignIn(q.Repo); Log.Write(ok ? "Signed in for posting" : "Posting sign-in closed without signing in"); relabel(); if (!ok) return; }
            string made = File.GetLastWriteTime(q.Info).ToString("MMM d, h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
            string web = WebBuild.Find(p.Dir, p.Name, Folders);
            if (sure) Log.Write("Claude posts " + q.Version + " without asking, as allowed"); else if (!Ask("Post version " + q.Version + " to players now?\n\nMade " + made + ", " + (q.Size / 1048576) + " MB\nPage: github.com/" + q.Repo + "\n\nWhat's new: " + (q.Notes == "" ? "(nothing written)" : q.Notes) + (set["itch|" + p.File] == "" ? "" : "\n\nAfterwards it also goes to " + Itch.Address(set["itch|" + p.File])) + Browser(web) + "\n\nAnyone can download it, and players' games will offer it as an update.")) return;
            // the box waits for an answer, and things may have moved on meanwhile
            if (busy || builder != null || sharing != null || poster != null) return;
            string itchPage = set["itch|" + p.File], dir = p.Dir;
            poster = q; busy = true; upPart = 0; bar.Value = 0; upText = "Getting ready"; started = DateTime.Now; string name = p.Name;
            q.Progress = (what, part) => { upText = what; upPart = part; };
            Log.Write("Posting " + q.Title + " to " + q.Repo); Say(Light.Busy, "Posting " + q.Version, "Getting ready"); Buttons();
            var t = new System.Windows.Forms.Timer { Interval = 500 }; t.Tick += (s, e) => { if (poster == null) return; bar.Value = tree.Part = upPart; info.Text = upText + (upPart > 0 && upPart < 1 ? ", " + (int)(upPart * 100) + "%" + (upText == "Uploading the game" ? " of " + (q.Size / 1048576) + " MB" : "") : "") + ". Players see nothing until it's all there."; }; t.Start();
            new Thread(() =>
            {
                string err = null; bool stopped = false;
                try { if (web != null) q.Web = WebBuild.Pack(web, name, Path.Combine(Sys.Home, "Web")); q.Run(); } catch (OperationCanceledException) { stopped = true; } catch (Oops x) { err = x.Message; } catch (Exception x) { err = "Posting didn't work. " + x.Message; Log.Write("Posting: " + x); }
                Post(() =>
                {
                    t.Stop(); t.Dispose(); poster = null; busy = false; held = "*"; tree.Part = -1; bar.Value = 0; relabel(); Buttons(); if (exiting) return;
                    if (stopped) Say(Light.Staged, "Posting stopped", "Nothing changed for players.");
                    else if (err != null) { Say(Light.Red, "Not posted", err); if (set.Flag("sound", true)) Sound.Play(false); Notify(name + " wasn't posted", err, ToolTipIcon.Error); }
                    else { Say(Light.Green, "Version " + q.Version + " is posted", "Players' games will offer it by themselves. It took " + Since(DateTime.Now - started) + "."); if (set.Flag("sound", true)) Sound.Play(true); Notify(name + " " + q.Version + " is posted", "Players' games will offer it by themselves.", ToolTipIcon.Info); if (itchPage != "") SendToItch(new Itch { Page = itchPage, Version = q.Version, Zip = q.Zip, Web = q.Web }); }
                });
            }) { IsBackground = true }.Start();
        }

        // ---- to itch.io

        Itch itch;

        /// <summary>Which itch.io page the project goes to. From then on every posted version goes there too.</summary>
        void ItchPage()
        {
            if (p == null) { Warn("Choose your project first."); return; }
            var q = p; string key = "itch|" + q.File; bool now = false;
            using (var w = new Form { Text = "itch.io for " + q.Name, BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(600), Ui.S(270)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            {
                var t = Table(110, 24, 40, 0, 40); t.Padding = new Padding(Ui.S(20), Ui.S(12), Ui.S(20), Ui.S(14));
                var why = Style(new Label(), 10, Ui.Dim, false); why.AutoEllipsis = false; why.TextAlign = ContentAlignment.TopLeft;
                why.Text = "Make the game's page on itch.io first, then paste its address here. After that, every version you post to players goes to itch.io as well" + (WebBuild.Find(q.Dir, q.Name, Folders) != null ? ", together with the browser version" : "") + ".\n\nThe first time, Pit Crew downloads itch.io's own upload tool and opens itch.io in your browser to sign in.";
                var h = Style(new Label(), 10, Ui.Text, true); h.Text = "Page address";
                var link = new TextBox { Dock = DockStyle.Top, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10), Text = set[key] == "" ? "" : Itch.Address(set[key]) };
                Func<bool> keep = () =>
                {
                    if (link.Text.Trim() == "") { set[key] = ""; return true; }
                    string page = Itch.PageOf(link.Text);
                    if (page == null) { MessageBox.Show(w, "That isn't the address of a game's page. It should look like this:\n\nhttps://yourname.itch.io/your-game", "Pit Crew", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
                    set[key] = page; return true;
                };
                var ok = new Btn("Save", true, () => { if (keep()) w.DialogResult = DialogResult.OK; });
                var go = new Btn("Send now", false, () => { if (link.Text.Trim() != "" && keep()) { now = true; w.DialogResult = DialogResult.OK; } });
                var no = new Btn("Cancel", false, () => w.DialogResult = DialogResult.Cancel);
                t.Controls.Add(why, 0, 0); t.Controls.Add(h, 0, 1); t.Controls.Add(link, 0, 2); t.Controls.Add(Flow(ok, go, no), 0, 4); w.Controls.Add(t); w.CancelButton = no;
                if (w.ShowDialog(this) != DialogResult.OK) return;
            }
            Log.Write(set[key] == "" ? "itch.io turned off" : "itch.io page: " + set[key]);
            if (!now) return;
            Poster made = null; string whyNot = ""; try { made = Poster.Read(q.Dir, q.Name); } catch (Exception x) { whyNot = x.Message; }
            string web = WebBuild.Find(q.Dir, q.Name, Folders), v = made != null ? made.Version : VersionOf(q.Dir);
            if (made == null && (web == null || v == null)) { Warn(whyNot); return; }
            if (!Ask("Send version " + v + " to itch.io now?\n\n" + (made != null ? "The PC game, " + (made.Size / 1048576) + " MB\n" : "") + "Page: " + Itch.Address(set[key]) + Browser(web) + "\n\nIf that page is public, anyone can get it.")) return;
            if (web != null) try { web = WebBuild.Pack(web, q.Name, Path.Combine(Sys.Home, "Web")); } catch (Exception x) { Warn(x.Message); return; }
            SendToItch(new Itch { Page = set[key], Version = v, Zip = made == null ? null : made.Zip, Web = web });
        }

        static string Browser(string web)
        {
            if (web == null) return "";
            var when = File.Exists(web) ? File.GetLastWriteTime(web) : File.GetLastWriteTime(Path.Combine(web, "index.html"));
            return "\n\nBrowser version: " + web + " (" + when.ToString("MMM d, h:mm tt", System.Globalization.CultureInfo.InvariantCulture) + ")";
        }

        static string VersionOf(string dir) { try { string v = File.ReadAllText(Path.Combine(dir, "Version.txt")).Trim(); return System.Text.RegularExpressions.Regex.IsMatch(v, @"^\d{1,5}\.\d{1,5}\.\d{1,5}$") ? v : null; } catch (IOException) { return null; } }

        void SendToItch(Itch q)
        {
            if (p == null || busy || builder != null || sharing != null || poster != null || itch != null) return;
            itch = q; busy = true; upPart = 0; bar.Value = 0; upText = "Getting ready"; started = DateTime.Now; string name = p.Name;
            q.Progress = (what, part) => { upText = what; upPart = part; };
            Log.Write("Sending " + q.Version + " to itch.io page " + q.Page); Say(Light.Busy, "Sending to itch.io", "Getting ready"); Buttons();
            var t = new System.Windows.Forms.Timer { Interval = 500 }; t.Tick += (s, e) => { if (itch == null) return; bar.Value = tree.Part = upPart; info.Text = upText + (upPart > 0 && upPart < 1 ? ", " + (int)(upPart * 100) + "%" : "") + "."; }; t.Start();
            new Thread(() =>
            {
                string err = null; bool stopped = false;
                try
                {
                    if (!Itch.HasTool) { upText = "Downloading itch.io's upload tool"; Itch.Get(); }
                    if (!Itch.SignedIn)
                    {
                        upText = "Sign in to itch.io in your browser. Waiting for you";
                        using (var g = Itch.SignIn()) { while (!g.WaitForExit(300)) if (q.Stop) { try { g.Kill(); } catch (InvalidOperationException) { } throw new OperationCanceledException(); } }
                        if (!Itch.SignedIn) throw new Oops("The itch.io sign-in wasn't finished. Press itch.io, Send now to try again.");
                    }
                    q.Run();
                }
                catch (OperationCanceledException) { stopped = true; } catch (Oops x) { err = x.Message; } catch (Exception x) { err = "Sending to itch.io didn't work. " + x.Message; Log.Write("itch.io: " + x); }
                Post(() =>
                {
                    t.Stop(); t.Dispose(); itch = null; busy = false; held = "*"; tree.Part = -1; bar.Value = 0; Buttons(); if (exiting) return;
                    if (stopped) Say(Light.Staged, "itch.io upload stopped", "Press itch.io, Send now to start again.");
                    else if (err != null) { Say(Light.Red, "Not on itch.io yet", err); if (set.Flag("sound", true)) Sound.Play(false); Notify(name + " didn't go to itch.io", err, ToolTipIcon.Error); }
                    else { Say(Light.Green, q.Version + " is on itch.io", "itch.io needs a minute to get it ready. It took " + Since(DateTime.Now - started) + "."); if (set.Flag("sound", true)) Sound.Play(true); Notify(name + " " + q.Version + " is on itch.io", Itch.Address(q.Page), ToolTipIcon.Info); }
                });
            }) { IsBackground = true }.Start();
        }

        void OpenUnreal()
        {
            if (p == null || !NeedEngine()) return;
            if (Engine.IsRunning()) { Notify("Unreal is already open", "Use the window that's already there.", ToolTipIcon.Info); return; }
            try { Process.Start(new ProcessStartInfo(Engine.Editor(engine, false), "\"" + p.File + "\"") { UseShellExecute = false, WorkingDirectory = p.Dir }); }
            catch (Exception x) { Warn("Unreal didn't start.\n\n" + x.Message); }
        }

        void OpenFile()
        {
            var q = errors.SelectedItem as Problem; if (q == null) return;
            try { if (File.Exists(q.File) && Sys.IsCode(q.File)) Process.Start(q.File); } catch (Exception x) { Warn("That file couldn't be opened.\n\n" + x.Message); }
        }

        bool CopyErrors()
        {
            try { Clipboard.SetText(FullReport()); }
            catch (ExternalException) { Warn("Another program is using the clipboard. Try again in a moment."); return false; }
            copy.Text = "Copied"; var t = new System.Windows.Forms.Timer { Interval = 2500 }; t.Tick += (s, e) => { copy.Text = "Copy errors"; t.Dispose(); }; t.Start(); return true;
        }

        string FullReport()
        {
            string r = Builder.Report(p, Engine.Version(engine), last), t = Log.Tail(30);
            return t == "" ? r : r + "\r\nWhat Pit Crew did before this:\r\n" + t + "\r\n";
        }

        void SendToClaude()
        {
            if (last == null || last.Ok || set["chat|" + p.File] == "" && !PickChat()) return;
            if (!CopyErrors()) return;                  // always on the clipboard too, in case the page opens empty
            string report = FullReport();
            bool filled; string link = Builder.ClaudeLink(set["chat|" + p.File], report, set.Flag("claudeApp", false) && HasClaudeApp(), out filled);
            try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (Exception x) { Warn("Claude couldn't be opened.\n\n" + x.Message + "\n\nThe errors are copied, so you can paste them into Claude yourself."); return; }
            if (set.Flag("autoSend", true))
            {
                string wait = "Leave Claude in front for a few seconds. Pit Crew " + (filled ? "presses Enter" : "pastes the errors and presses Enter") + ".";
                info.Text = "Claude is opening. " + wait; sentAt = DateTime.UtcNow; tray.ShowBalloonTip(5000, "Sending to Claude", wait, ToolTipIcon.Info);
                Paster.Send(report, !filled, ok =>
                {
                    Log.Write(ok ? "Pressed Enter in Claude" : "Didn't send to Claude by itself");
                    string after = ok ? "Sent to Claude." : "Not sent: Claude wasn't in front. The errors are copied, so click the message box, press Ctrl+V, then Enter.";
                    info.Text = after; if (!ok) tray.ShowBalloonTip(8000, "Not sent", after, ToolTipIcon.Warning);
                });
                return;
            }
            string how = filled ? "The errors are filled in. Press Enter to send them. If the box is empty, press Ctrl+V first." : "Click the message box, press Ctrl+V, then Enter.";
            info.Text = "Claude is opening. " + how; sentAt = DateTime.UtcNow; tray.ShowBalloonTip(8000, "Sending to Claude", how, ToolTipIcon.Info);
        }
        DateTime sentAt = DateTime.MinValue;

        static bool HasClaudeApp() { try { using (var k = Registry.ClassesRoot.OpenSubKey(@"claude\shell\open\command")) return k != null; } catch (Exception) { return false; } }

        /// <summary>Asks once per project which chat the errors belong in.</summary>
        bool PickChat()
        {
            string key = "chat|" + p.File, now = set[key]; bool hasApp = HasClaudeApp();
            using (var w = new Form { Text = "Send errors to Claude", BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(600), Ui.S(248)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            {
                var why = Style(new Label(), 10, Ui.Dim, false); why.AutoEllipsis = false; why.TextAlign = ContentAlignment.TopLeft;
                why.Text = "Which chat is about " + p.Name + "? Open it in your browser, copy the address at the top and paste it here. Claude can then see the errors next to the code it wrote.";
                var link = new TextBox { Dock = DockStyle.Top, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10), Margin = new Padding(0, 0, 0, Ui.S(8)), Text = now == "" || now == "new" ? "" : "https://claude.ai/chat/" + now };
                if (link.Text == "") try { string c = Clipboard.GetText(); if (Builder.ChatId(c) != null) link.Text = c.Trim(); } catch (ExternalException) { }
                var app = new CheckBox { Text = "Open in the Claude desktop app instead of the browser", Visible = hasApp, Checked = hasApp && set.Flag("claudeApp", false), Dock = DockStyle.Fill, ForeColor = Ui.Text, Margin = Padding.Empty, UseMnemonic = false };
                string pick = null;
                var use = new Btn("Use this chat", true, () => { pick = Builder.ChatId(link.Text); if (pick == null) MessageBox.Show(w, "That isn't a link to a Claude chat. It should look like this:\n\nhttps://claude.ai/chat/ followed by letters and numbers.", "Pit Crew", MessageBoxButtons.OK, MessageBoxIcon.Warning); else w.DialogResult = DialogResult.OK; });
                var fresh = new Btn("New chat each time", false, () => { pick = "new"; w.DialogResult = DialogResult.OK; }); var no = new Btn("Cancel", false, () => w.DialogResult = DialogResult.Cancel);
                var t = Table(74, 42, 0, 40); t.Padding = new Padding(Ui.S(20), Ui.S(16), Ui.S(20), Ui.S(14));
                t.Controls.Add(why, 0, 0); t.Controls.Add(link, 0, 1); t.Controls.Add(app, 0, 2); t.Controls.Add(Flow(use, fresh, no), 0, 3); w.Controls.Add(t); w.CancelButton = no; w.AcceptButton = use; w.ActiveControl = link;
                if (w.ShowDialog(this) != DialogResult.OK) return false;
                set[key] = pick; if (hasApp) set.Flag("claudeApp", (object)app.Checked); Buttons(); return true;
            }
        }

        // ---- bringing files in

        void Browse()
        {
            if (found != null) { Take(new[] { found }); return; }
            using (var d = new OpenFileDialog { Title = "Choose a zip, code files or a project", Multiselect = true, Filter = "Unreal files|*.zip;*.uproject;*.cpp;*.h;*.hpp;*.inl;*.c;*.cs;*.ini|All files|*.*", InitialDirectory = Downloads() })
                if (d.ShowDialog(this) == DialogResult.OK) Take(d.FileNames);
        }

        void PasteFiles(bool button)
        {
            if (button && found != null) { lock (ignored) ignored.Add(found); set["since|" + Path.GetDirectoryName(found)] = DateTime.UtcNow.Ticks.ToString(); found = null; ShowDrop(); return; }
            StringCollection c = null; try { if (Clipboard.ContainsFileDropList()) c = Clipboard.GetFileDropList(); } catch (ExternalException) { }
            if (c == null || c.Count == 0) { Warn("There are no copied files to paste. In File Explorer, click a file or folder and press Ctrl+C, then come back and paste."); return; }
            Take(c.Cast<string>().ToArray());
        }

        public void Take(string[] paths, bool quiet = false)
        {
            if (busy || builder != null || sharing != null) { Warn("Pit Crew is busy right now. Add the files again when it's finished."); return; }
            bool brings = paths.Length == 1 && (paths[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || paths[0].EndsWith(".uproject", StringComparison.OrdinalIgnoreCase));
            if (p != null && !brings && Missing()) { Warn("The project's files are missing. Put them back, or choose the project again, then add these."); return; }
            busy = true; Buttons(); var q = p; Log.Write((quiet ? "Adding by itself: " : "Adding: ") + string.Join(", ", paths)); Say(Light.Staged, "Looking at the files", ""); UseWaitCursor = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Plan plan = null; string err = null;
                try { plan = Intake.Make(paths, q); } catch (Exception x) { err = x.Message; }
                Post(() => { UseWaitCursor = false; Planned(plan, err, paths, q, quiet); });
            });
        }

        void Planned(Plan plan, string err, string[] paths, Project q, bool quiet)
        {
            if (err != null) Log.Write("Couldn't add the files: " + err);
            if (quiet)
            {
                // nobody may be at the PC, so nothing here opens a question
                if (err != null) { lock (ignored) foreach (var f in paths) ignored.Add(f); Finish(plan); tray.ShowBalloonTip(8000, "Couldn't add " + Path.GetFileName(paths[0]), err, ToolTipIcon.Warning); return; }
                plan.AskSwitch = null; if (plan.Nothing) { Finish(plan); Seen(paths, q); return; }
                if (plan.Removes.Count > ManyRemoved)
                {
                    lock (ignored) foreach (var f in paths) ignored.Add(f); Finish(plan);
                    Notify("Not added by itself: " + Path.GetFileName(paths[0]), "It would remove " + N(plan.Removes.Count) + ". Drop it on Pit Crew to check it first.", ToolTipIcon.Warning); return;
                }
                Do(plan, paths, q); return;
            }
            if (plan != null && plan.AskSwitch != null)
            {
                var a = Box("This folder is another copy of " + q.Name + ".\n\nYes: copy its files into the project that's open now.\nNo: open that copy instead.", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (a == DialogResult.No) plan.SwitchTo = plan.AskSwitch; else if (a == DialogResult.Cancel) { Finish(plan); return; }
            }
            // a dropped zip goes straight in and compiles; the old files are backed up, so it can be undone
            bool zip = paths.Length == 1 && paths[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            if (err == null && zip && plan.Nothing) { Finish(plan); Seen(paths, q); forced = true; return; }
            if (err != null || plan.Nothing) { Finish(plan); if (err != null) Warn(err); else { Seen(paths, q); Info("These files are already in your project, so nothing had to change."); } return; }
            if (plan.SwitchTo != null)
            {
                Finish(plan); UseProject(plan.SwitchTo);
                if (plan.Unpacked && p != null && p.File == Path.GetFullPath(plan.SwitchTo)) { Seen(paths, p); forced = true; }
                return;
            }
            plan.Check = true;
            int rep = plan.Copies.Count(c => c.Replaces), add = plan.Copies.Count - rep, gone = plan.Removes.Count; var parts = new List<string>();
            if (rep > 0) parts.Add("replace " + N(rep)); if (add > 0) parts.Add("add " + N(add)); if (gone > 0) parts.Add("remove " + N(gone) + " that the new version no longer has");
            string list = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1).ToArray()) + " and " + parts.Last();
            string names = plan.Copies.Count + gone <= 6 ? "\n\n" + string.Join("\n", plan.Copies.Select(c => Sys.Rel(q.Dir, c.To)).Concat(plan.Removes.Select(r => Sys.Rel(q.Dir, r) + " (remove)")).ToArray()) : "";
            if (gone > ManyRemoved) names = "\n\nRemoved:\n" + string.Join("\n", plan.Removes.Take(12).Select(r => Sys.Rel(q.Dir, r)).ToArray()) + (gone > 12 ? "\n...and " + (gone - 12) + " more" : "");
            if ((!zip || gone > ManyRemoved) && !Ask("Add " + plan.What + " to " + q.Name + "?\n\nThis will " + list + "." + names + "\n\nThe old files are backed up, so you can undo it. Your Saved folder isn't touched.")) { Finish(plan); return; }
            if (Engine.IsRunning())
            {
                if (!CloseUnreal("Unreal has to be closed before its files can be replaced.")) { Finish(plan); return; }
                Say(Light.Staged, "Waiting for Unreal to close", "If Unreal asks, save your work there. The files go in right after."); closeAsked = DateTime.Now;
                var t = new System.Windows.Forms.Timer { Interval = 1000 };
                t.Tick += (s, e) =>
                {
                    if (!Engine.IsRunning()) { t.Dispose(); Do(plan, paths, q); }
                    else if (DateTime.Now - closeAsked > TimeSpan.FromMinutes(3)) { t.Dispose(); Finish(plan); Warn("Unreal is still open, so nothing was changed. Close it and add the files again."); }
                };
                t.Start(); return;
            }
            Do(plan, paths, q);
        }
        const int ManyRemoved = 5;          // more than this and Pit Crew asks, even for a zip
        static string N(int n) { return n == 1 ? "1 file" : n + " files"; }
        void Info(string m) { Box(m, MessageBoxButtons.OK, MessageBoxIcon.Information); }

        void Do(Plan plan, string[] paths, Project q)
        {
            if (plan.Check && Boss.set.Flag("lmCheck", false)) { plan.Check = false; CheckFirst(plan, () => Do(plan, paths, q), () => Finish(plan)); return; }
            Say(Light.Staged, "Copying files", "");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null; try { Intake.Apply(plan, q); } catch (Exception x) { err = x.Message; }
                Post(() => { Finish(plan); Log.Write(err != null ? "Copying failed: " + err : "Copied:" + string.Concat(plan.Copies.Select(c => "\n  " + c.To).Concat(plan.Removes.Select(r => "\n  removed " + r)).ToArray())); if (err != null) Warn(err); else { Seen(paths, q); Say(Light.Staged, plan.What.StartsWith("Removed ") ? "Plugin removed" : plan.What.StartsWith("Back to") ? "Put back" : "Files added", "Compiling next."); if (paths.Any(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))) forced = true; } });
            });
        }

        void Seen(string[] paths, Project q)
        {
            lock (ignored) foreach (var f in paths) ignored.Add(f);
            foreach (var f in Folders) set["since|" + f] = DateTime.UtcNow.Ticks.ToString();
            found = null; ShowDrop();
        }

        void Finish(Plan plan)
        {
            busy = false; if (plan != null && plan.Temp != null) ThreadPool.QueueUserWorkItem(_ => plan.Clean());
            if (p != null) { try { p.Refresh(); } catch (Exception) { } if (engine != null) Say(Light.Staged, "Checking your files", ""); } else Say(Light.Idle, "Choose your project", "Drop its .uproject file anywhere on this window, or press Choose project.");
            Buttons();
        }

        void Undo() { Undo(1); }

        /// <summary>Takes back the newest updates, one at a time from the latest, so older ones land on the files they replaced.</summary>
        void Undo(int count)
        {
            var list = p == null ? new string[0] : Intake.Backups(p).Take(count).ToArray(); if (list.Length == 0 || busy || builder != null || sharing != null) return;
            if (Engine.IsRunning()) { Warn("Close Unreal first, then undo."); return; }
            if (!Ask("Put back the files from before " + (list.Length == 1 ? "the last update?" : "the last " + list.Length + " updates?") + "\n\nAny changes made to those same files since then are lost.")) return;
            busy = true; Buttons(); var q = p; Log.Write("Undoing " + list.Length + " update(s)");
            ThreadPool.QueueUserWorkItem(_ => { string err = null; try { foreach (var b in list) Intake.Restore(b, q); } catch (Exception x) { err = x.Message; } Post(() => { Finish(null); if (err != null) Warn("Not every file could be put back. The backup is still there, so you can try again.\n\n" + err); }); });
        }

        // ---- history

        static string HistoryFile { get { return Path.Combine(Sys.Home, "history.txt"); } }

        void Remember(Project q, string what)
        {
            try
            {
                var l = File.Exists(HistoryFile) ? File.ReadAllLines(HistoryFile).ToList() : new List<string>();
                l.Add(q.File + "\t" + DateTime.Now.ToString("g") + "  " + what);
                File.WriteAllLines(HistoryFile, l.Skip(Math.Max(0, l.Count - 200)).ToArray());
            }
            catch (Exception) { }
        }

        void History()
        {
            if (p == null) return;
            int count = 0;
            using (var w = new Form { Text = "History of " + p.Name, BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(600), Ui.S(470)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            {
                Func<ListBox> make = () => new ListBox { Dock = DockStyle.Fill, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.None, Font = Ui.F(10), IntegralHeight = false, HorizontalScrollbar = true };
                var added = make(); var built = make();
                string[] backups = new string[0];
                try { backups = Intake.Backups(p); foreach (var b in backups) added.Items.Add(Intake.Describe(b)); } catch (Exception x) { added.Items.Add(x.Message); }
                try { if (File.Exists(HistoryFile)) foreach (var l in File.ReadAllLines(HistoryFile).Reverse()) if (l.StartsWith(p.File + "\t", StringComparison.OrdinalIgnoreCase)) built.Items.Add(l.Substring(p.File.Length + 1)); } catch (IOException) { }
                var h1 = Style(new Label(), 10, Ui.Dim, false); h1.Text = "Files added (pick how far back to undo)";
                var h2 = Style(new Label(), 10, Ui.Dim, false); h2.Text = "Compiles";
                var back = new Btn("Undo back to here", true, () => { if (added.SelectedIndex < 0 || added.SelectedIndex >= backups.Length) return; count = added.SelectedIndex + 1; w.DialogResult = DialogResult.OK; });
                var no = new Btn("Close", false, () => w.DialogResult = DialogResult.Cancel);
                var t = Table(26, 0, 26, 0, 40); t.RowStyles[1] = new RowStyle(SizeType.Percent, 50); t.RowStyles[3] = new RowStyle(SizeType.Percent, 50); t.Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), Ui.S(12));
                t.Controls.Add(h1, 0, 0); t.Controls.Add(added, 0, 1); t.Controls.Add(h2, 0, 2); t.Controls.Add(built, 0, 3); t.Controls.Add(Flow(back, no), 0, 4); w.Controls.Add(t); w.CancelButton = no;
                w.ShowDialog(this);
            }
            if (count > 0) Undo(count);
        }

        static string[] Dropped(DragEventArgs e) { return e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; }
        protected override void OnDragEnter(DragEventArgs e) { bool ok = e.Data.GetDataPresent(DataFormats.FileDrop) && !busy && builder == null && sharing == null; e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None; if (ok) { drop.Hot = true; drop.Invalidate(); dropText.Text = "Let go to add them"; } base.OnDragEnter(e); }
        protected override void OnDragLeave(EventArgs e) { ShowDrop(); base.OnDragLeave(e); }
        // the answer waits until the drop is over, so File Explorer doesn't freeze behind our question
        protected override void OnDragDrop(DragEventArgs e) { ShowDrop(); var f = Dropped(e); if (f != null) Post(() => { Activate(); Take(f); }); base.OnDragDrop(e); }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == (Keys.Control | Keys.V)) { if (!busy && builder == null) PasteFiles(false); return true; }
            if (k == (Keys.Control | Keys.B) || k == Keys.F7) { if (builder == null) CompileOrStop(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        static IEnumerable<CheckBox> Boxes(Control top) { return top.Controls.Cast<Control>().SelectMany(c => (c is CheckBox ? new[] { (CheckBox)c } : new CheckBox[0]).Concat(Boxes(c))); }

        void Inbox()
        {
            string d = Sys.Inbox; if (!Directory.Exists(d)) return;
            foreach (var f in Directory.GetFiles(d, "*.txt"))
            {
                string[] a; try { a = File.ReadAllLines(f); File.Delete(f); } catch (IOException) { continue; }
                Surface(); if (a.Length > 0) { Take(a); return; }
            }
        }

        // ---- new versions of Pit Crew itself

        void CheckUpdate(bool asked)
        {
            if (host != null) return;
            nextCheck = DateTime.UtcNow.AddHours(12); if (checking || fresh != null) return;
            checking = true; if (asked) update.Text = "Checking...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Update u = null; string err = null; try { u = Updater.Check(); } catch (Exception x) { err = x.Message; }
                Log.Write("Update check: " + (err ?? (u == null ? "newest version" : u.Version + " is available")));
                Post(() =>
                {
                    checking = false; fresh = u; update.Text = u != null ? "Update to " + u.Version : "Check for updates";
                    if (u != null) { if (asked) InstallUpdate(); } else if (asked) { if (err != null) Warn(err); else Info("You have the newest version."); }
                });
            });
        }

        void InstallUpdate()
        {
            if (busy || builder != null || sharing != null || second != null && (second.busy || second.builder != null || second.sharing != null || second.poster != null || second.itch != null)) { Warn("Your game is still being built. Update Pit Crew when it's finished."); return; }
            if (checking || !Ask("Update Pit Crew to " + fresh.Version + "?\n\n" + fresh.Notes + "\n\nIt closes and opens again by itself. Your settings and backups are kept.")) return;
            checking = busy = true; Buttons(); update.Text = "Downloading..."; string exe = Application.ExecutablePath; var u = fresh;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null; try { Updater.Download(u, exe + ".new"); Updater.Swap(exe, exe + ".new"); } catch (Exception x) { err = x.Message; }
                Log.Write("Update to " + u.Version + ": " + (err ?? "installed, restarting"));
                Post(() =>
                {
                    checking = busy = false; Buttons();
                    if (err != null) { update.Text = "Update to " + u.Version; Warn("The update didn't go in, so you still have " + Updater.Current + ".\n\n" + err); return; }
                    Process.Start(new ProcessStartInfo(exe, "--updated " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); exiting = true; Close();
                });
            });
        }

        // ---- GitHub

        static void Web(string url, string otherwise)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { MessageBox.Show("Open this address in your browser:\n\n" + otherwise, "Pit Crew"); }
        }

        /// <summary>Without a repository: the sign-in that reads Pit Crew's own updates. With one: a second, separate sign-in that can post to that page only.</summary>
        bool SignIn(string postTo = null)
        {
            bool posting = postTo != null; string repoName = posting ? postTo.Split('/')[1] : "PitCrew", saved = posting ? "ghPostClient" : "ghClient", app = "PitCrew-updates-Goilath";
            if (posting) { app = "PitCrew-post-" + postTo.Split('/')[0]; if (app.Length > 34) app = app.Substring(0, 34).TrimEnd('-'); }
            string make = "https://github.com/settings/apps/new?name=" + app + "&url=https://github.com/" + (postTo ?? GitHub.Repo) + "&public=false&webhook_active=false&contents=" + (posting ? "write" : "read");
            using (var w = new Form { Text = posting ? "Sign in to post games" : "Sign in to GitHub", BackColor = Ui.Back, ForeColor = Ui.Text, Font = Font, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Ui.S(600), Ui.S(330)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            using (var t = new System.Windows.Forms.Timer())
            {
                var why = Style(new Label(), 10, Ui.Dim, false); why.AutoEllipsis = false; why.TextAlign = ContentAlignment.TopLeft;
                why.Text = (posting ? "First time only: make a small GitHub app that can post to " + repoName + " and nothing else. It's separate from the one for Pit Crew's updates.\n\n" : "First time only: make a small GitHub app that can read your PitCrew repository and nothing else.\n\n")
                    + "1. Press Make the app. Tick Enable Device Flow, then press Create GitHub App.\n"
                    + "2. Choose Install App, pick Only select repositories, then " + repoName + ".\n"
                    + "3. Copy the app's Client ID into the box below. Your other PCs only need this same ID.";
                var id = new TextBox { Dock = DockStyle.Top, BackColor = Ui.Panel, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(10), Margin = Padding.Empty, Text = set[saved] };
                var status = Style(new Label(), 11, Ui.Text, true); status.AutoEllipsis = false;
                DeviceCode code = null; string client = null; bool working = false, ok = false; DateTime until = DateTime.MinValue;
                Btn go = null;
                go = new Btn("Sign in", true, () =>
                {
                    client = id.Text.Trim(); if (!GitHub.LooksLikeClientId(client)) { status.Text = "Paste the Client ID first. It isn't the App ID, which is just numbers."; return; }
                    go.Enabled = id.Enabled = false; status.Text = "Asking GitHub for a code..."; t.Stop();
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        DeviceCode c = null; string err = null; try { c = GitHub.Start(client); } catch (Exception x) { err = x.Message; }
                        try
                        {
                            w.BeginInvoke((Action)(() =>
                            {
                                if (err != null) { status.Text = err; go.Enabled = id.Enabled = true; return; }
                                set[saved] = client; code = c; until = DateTime.UtcNow.AddSeconds(c.Expires);
                                try { Clipboard.SetText(c.User); } catch (ExternalException) { }
                                status.Text = "Your code is " + c.User + " (copied). Paste it on the GitHub page and approve.";
                                Web(c.Uri, c.Uri); t.Interval = c.Interval * 1000 + 500; t.Start();
                            }));
                        }
                        catch (InvalidOperationException) { }          // the window was closed meanwhile
                    });
                });
                t.Tick += (s, e) =>
                {
                    if (working) return;
                    if (DateTime.UtcNow > until) { t.Stop(); status.Text = "The code ran out of time. Press Sign in to get a new one."; go.Enabled = id.Enabled = true; return; }
                    working = true; var c = code; var cl = client;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        bool done = false; string err = null; try { done = GitHub.Poll(cl, c, posting ? GitHub.Post_ : ""); } catch (Exception x) { err = x.Message; }
                        try
                        {
                            w.BeginInvoke((Action)(() =>
                            {
                                working = false; t.Interval = c.Interval * 1000 + 500;
                                if (done) { ok = true; t.Stop(); w.DialogResult = DialogResult.OK; }
                                else if (err != null) { t.Stop(); status.Text = err; go.Enabled = id.Enabled = true; }
                            }));
                        }
                        catch (InvalidOperationException) { }
                    });
                };
                var no = new Btn("Cancel", false, () => w.DialogResult = DialogResult.Cancel);
                var makeIt = new Btn("Make the app", false, () => Web(make, make));
                var box = Table(0, 34, 52, 40); box.Padding = new Padding(Ui.S(20), Ui.S(14), Ui.S(20), Ui.S(14));
                box.Controls.Add(why, 0, 0); box.Controls.Add(id, 0, 1); box.Controls.Add(status, 0, 2); box.Controls.Add(Flow(go, no, makeIt), 0, 3);
                w.Controls.Add(box); w.AcceptButton = go; w.CancelButton = no;
                w.ShowDialog(this); t.Stop(); return ok;
            }
        }

        // ---- Windows

        static void StartWithWindows(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                if (on) k.SetValue("PitCrew", "\"" + Application.ExecutablePath + "\" --tray"); else k.DeleteValue("PitCrew", false);
        }
        static void SendTo(bool on)
        {
            string l = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "Pit Crew.lnk");
            if (!on) { if (File.Exists(l)) File.Delete(l); return; }
            var t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
            object s = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { l }); var u = s.GetType();
            u.InvokeMember("TargetPath", BindingFlags.SetProperty, null, s, new object[] { Application.ExecutablePath }); u.InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                if (!trayTold) { trayTold = true; tray.ShowBalloonTip(5000, "Pit Crew is still watching", "It's down here by the clock. Right-click it to exit.", ToolTipIcon.Info); }
                return;
            }
            if (second != null && !second.Stopping(e.CloseReason)) { exiting = false; e.Cancel = true; return; }
            if (!Stopping(e.CloseReason)) { e.Cancel = true; return; }
            tray.Visible = false; tray.Dispose(); base.OnFormClosing(e);
        }

        /// <summary>Asks about, then stops, whatever this screen is building or sending. False to stay open.</summary>
        bool Stopping(CloseReason why)
        {
            if (poster != null)
            {
                if (why == CloseReason.UserClosing && !Ask("Your game is still being posted. Stop and exit? Players won't see anything of it.")) { exiting = false; return false; }
                exiting = true; if (poster != null) poster.Stop = true;
            }
            if (itch != null)
            {
                if (why == CloseReason.UserClosing && !Ask("Your game is still being sent to itch.io. Stop and exit?")) { exiting = false; return false; }
                exiting = true; if (itch != null) itch.Stop = true;
            }
            if (builder != null)
            {
                if (why == CloseReason.UserClosing && !Ask("Your game is still compiling. Stop it and exit?")) { exiting = false; return false; }
                exiting = true; if (builder != null) builder.Stop();
            }
            return true;
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int id);

        [STAThread]
        static void Main(string[] args)
        {
            int u = Array.IndexOf(args, "--updated"), id;      // let the version being replaced close first
            if (u >= 0) { if (u + 1 < args.Length && int.TryParse(args[u + 1], out id)) try { using (var q = Process.GetProcessById(id)) q.WaitForExit(20000); } catch (ArgumentException) { } args = args.Take(u).ToArray(); }
            if (args.Length == 2 && args[0] == "--mcp") { Mcp.Serve(args[1]); return; }
            bool first; using (var one = new Mutex(true, "PitCrew.One", out first))
            {
                var paths = args.Where(a => !a.StartsWith("--")).Select(a => { try { return Path.GetFullPath(a); } catch (Exception) { return a; } }).ToArray();
                if (!first)
                {
                    string d = Sys.Inbox; Directory.CreateDirectory(d); string t = Path.Combine(d, Guid.NewGuid().ToString("N"));
                    File.WriteAllLines(t + ".tmp", paths); if (Sys.Windows) AllowSetForegroundWindow(-1); File.Move(t + ".tmp", t + ".txt"); return;
                }
                bool beside = Sys.FindHome(Application.StartupPath, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PitCrew"));
                foreach (var old in new[] { Sys.Inbox, Path.Combine(Sys.Home, "Unpacked") }) try { Directory.Delete(old, true); } catch (Exception) { }
                Updater.CleanUp(Application.ExecutablePath);
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Crash(e.Exception); AppDomain.CurrentDomain.UnhandledException += (s, e) => Crash(e.ExceptionObject as Exception);
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) Ui.K = g.DpiX / 96f;
                var m = new Main();
                if (args.Contains("--tray")) { m.WindowState = FormWindowState.Minimized; m.ShowInTaskbar = false; m.Shown += (s, e) => m.Hide(); }
                if (!beside) m.Shown += (s, e) => MessageBox.Show(m, "Pit Crew can't save files in the folder it's in, so its settings go in your Windows profile instead.\n\nTo keep everything together, move the Pit Crew folder somewhere like Documents or a USB stick.", "Pit Crew", MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (paths.Length > 0) m.Shown += (s, e) => m.Take(paths);
                Application.Run(m); Log.Write("Pit Crew closed"); GC.KeepAlive(one);
            }
        }

        static void Crash(Exception x)
        {
            Log.Write("CRASH: " + x); string f = Path.Combine(Sys.Home, "crash.txt"); try { Directory.CreateDirectory(Sys.Home); File.AppendAllText(f, DateTime.Now + "\r\n" + x + "\r\n\r\n"); } catch (Exception) { }
            MessageBox.Show("Something went wrong in Pit Crew.\n\n" + (x == null ? "" : x.Message) + "\n\nThe details are in " + f, "Pit Crew", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
