// Pastes the report into Claude and presses Enter, but only while the window in front is Claude.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PitCrew
{
    public static class Paster
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

        static Timer timer;

        static IntPtr Front(out string title)
        {
            title = "";
            var h = GetForegroundWindow(); int id; GetWindowThreadProcessId(h, out id);
            var s = new StringBuilder(512); GetWindowText(h, s, s.Capacity);
            string app; try { using (var p = Process.GetProcessById(id)) app = p.ProcessName; } catch (Exception) { return IntPtr.Zero; }
            if (!Builder.IsClaudeWindow(app, s.ToString())) return IntPtr.Zero;
            title = s.ToString(); return h;
        }

        /// <summary>Waits for Claude to be in front and to settle, pastes (unless the box is already filled in), then presses Enter. done gets true only if Enter was pressed.</summary>
        public static void Send(string text, bool paste, Action<bool> done)
        {
            if (timer != null) timer.Dispose();
            IntPtr at = IntPtr.Zero; string was = ""; int ticks = 0, still = 0, pasted = -1;
            var t = timer = new Timer { Interval = 500 };
            Action<bool> end = ok => { t.Dispose(); if (timer == t) timer = null; done(ok); };
            t.Tick += (s, e) =>
            {
                ticks++;
                string title; var h = Front(out title);
                try
                {
                    if (pasted >= 0)
                    {
                        if (ticks - pasted < 4) return;                // a long paste becomes an attachment, which takes a moment
                        if (h != at) { end(false); return; }
                        SendKeys.SendWait("{ENTER}"); end(true); return;
                    }
                    if (ticks > 60) { end(false); return; }
                    still = h != IntPtr.Zero && h == at && title == was ? still + 1 : 0;
                    at = h; was = title;
                    if (still < 10) return;                            // the page has been there for five seconds
                    if (paste) { Clipboard.SetText(text); SendKeys.SendWait("^v"); }
                    pasted = ticks;
                }
                catch (Exception x) { Log.Write("Sending to Claude: " + x.Message); end(false); }
            };
            t.Start();
        }
    }
}
