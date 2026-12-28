// Sends the finished game to itch.io with butler, itch.io's own upload tool: the packed game, and the browser version when the project has one.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PitCrew
{
    class Itch
    {
        internal static string From = "https://broth.itch.zone/butler/windows-amd64/LATEST/archive/default", Butler = null, Creds = null;
        public string Page, Version, Zip, Web;
        public volatile bool Stop;
        public Action<string, double> Progress = (what, part) => { };

        /// <summary>"name/game" from a page address such as https://name.itch.io/game, or null.</summary>
        public static string PageOf(string link)
        {
            var m = Regex.Match((link ?? "").Trim(), @"^(?:https://)?([a-z0-9][a-z0-9_-]{0,62})\.itch\.io/([a-z0-9][a-z0-9_-]{0,99})/?(?:[?#].*)?$", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match((link ?? "").Trim(), @"^([a-z0-9][a-z0-9_-]{0,62})/([a-z0-9][a-z0-9_-]{0,99})$", RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Value + "/" + m.Groups[2].Value).ToLowerInvariant() : null;
        }
        public static string Address(string page) { var s = page.Split('/'); return "https://" + s[0] + ".itch.io/" + s[1]; }

        /// <summary>The folder with the browser version, or null when the project has none.</summary>
        public static string WebOf(string dir) { string w = Path.Combine(dir, "Web"); return File.Exists(Path.Combine(w, "index.html")) ? w : null; }

        static string Tool { get { return Butler ?? Path.Combine(Sys.Home, "Butler", "butler.exe"); } }
        static string Key { get { return Creds ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "itch", "butler_creds"); } }
        public static bool HasTool { get { return File.Exists(Tool); } }
        public static bool SignedIn { get { return File.Exists(Key); } }

        /// <summary>Downloads butler from itch.io, the first time it is needed.</summary>
        public static void Get()
        {
            if (HasTool) return;
            string dir = Path.GetDirectoryName(Tool), zip = dir + ".zip", fresh = dir + ".new";
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var r = (HttpWebRequest)WebRequest.Create(From); r.UserAgent = "PitCrew/" + Updater.Current; r.Timeout = 30000; r.ReadWriteTimeout = 60000;
                Directory.CreateDirectory(Path.GetDirectoryName(dir));
                using (var a = r.GetResponse()) using (var s = a.GetResponseStream()) using (var f = File.Create(zip)) s.CopyTo(f);
                if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
                ZipFile.ExtractToDirectory(zip, fresh);
                if (!File.Exists(Path.Combine(fresh, "butler.exe"))) throw new Oops("itch.io's upload tool came without its program. Try again later.");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.Move(fresh, dir);
            }
            catch (WebException) { throw new Oops("itch.io's upload tool couldn't be downloaded. Check your internet connection and try again."); }
            catch (InvalidDataException) { throw new Oops("itch.io's upload tool arrived damaged. Try again."); }
            finally { try { File.Delete(zip); } catch (IOException) { } }
        }

        /// <summary>butler's own sign-in: it opens itch.io in the browser, and Pit Crew never sees the password.</summary>
        public static Process SignIn() { return Process.Start(new ProcessStartInfo(Tool, "login") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Tool) }); }

        static string Quote(string s) { return "\"" + s.TrimEnd('\\') + "\""; }

        public void Run()
        {
            if (Zip != null) Push(Zip, "windows", "Sending the PC game to itch.io");
            if (Web != null) Push(Web, "web", "Sending the browser version to itch.io");
        }

        void Push(string what, string channel, string say)
        {
            if (Stop) throw new OperationCanceledException();
            Progress(say, 0); string err = null; var tail = new Queue<string>();
            var start = new ProcessStartInfo(Tool, "push --json --if-changed --userversion " + Version + " " + Quote(what) + " " + Page + ":" + channel) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            using (var p = new Process { StartInfo = start })
            {
                Action<string> line = l =>
                {
                    if (string.IsNullOrEmpty(l)) return;
                    Dictionary<string, object> d = null; try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(l); } catch (ArgumentException) { } catch (InvalidOperationException) { }
                    string type = d == null ? "" : GitHub.Text(d, "type"); double part;
                    if (type == "progress") { if (double.TryParse(GitHub.Text(d, "progress"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out part)) Progress(say, Math.Max(0, Math.Min(1, part))); return; }
                    string text = d == null ? l : GitHub.Text(d, "message"); if (text == "") return;
                    lock (tail) { if (type == "error") err = text; tail.Enqueue(text); if (tail.Count > 12) tail.Dequeue(); }
                };
                p.OutputDataReceived += (s, e) => line(e.Data); p.ErrorDataReceived += (s, e) => line(e.Data);
                p.Start(); p.StandardInput.Close(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                while (!p.WaitForExit(200)) if (Stop) { try { p.Kill(); } catch (InvalidOperationException) { } throw new OperationCanceledException(); }
                p.WaitForExit();
                lock (tail) if (p.ExitCode != 0) { string all = string.Join("\n", tail.ToArray()); Log.Write("butler:\n" + all); throw new Oops(Why(err ?? (tail.Count > 0 ? tail.Peek() : ""), all, Page)); }
            }
        }

        internal static string Why(string err, string all, string page)
        {
            string s = (err + "\n" + all).ToLowerInvariant();
            if (s.Contains("invalid game") || s.Contains("invalid target") || s.Contains("no such game") || s.Contains("404")) return "itch.io has no page at " + Address(page) + " on your account. Make the page first, then check the address under itch.io.";
            if (s.Contains("invalid key") || s.Contains("invalid api key") || s.Contains("401") || s.Contains("403") || s.Contains("no credentials")) return "itch.io didn't accept the sign-in. Open itch.io in Pit Crew and sign in again.";
            return "itch.io didn't take the upload." + (err == "" ? "" : " It said: " + (err.Length > 200 ? err.Substring(0, 200) : err)) + " Press itch.io, Send now to try again.";
        }
    }
}
