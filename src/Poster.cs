// Posts a finished game to the players' GitHub page: a draft first, both files, then it goes public in one step.
using System;
using System.Globalization;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PitCrew
{
    class Poster
    {
        public string Repo, Version, Title, Notes, Zip, Info, Web; public long Size; string sha;
        public volatile bool Stop;
        public Action<string, double> Progress = (what, part) => { };
        internal static int Wait = 4000;
        public string Page { get { return "https://github.com/" + Repo + "/releases"; } }

        static string Say(Dictionary<string, object> d, string k) { return GitHub.Text(d, k); }

        /// <summary>The players' page a project posts to, as owner/name, or null when it doesn't have one.</summary>
        public static string RepoOf(string dir)
        {
            try
            {
                var m = Regex.Match(File.ReadAllText(Path.Combine(dir, "Updater", "Share", "repo.txt")).Trim(), @"^https://github\.com/([A-Za-z0-9-]{1,39}/[A-Za-z0-9._-]{1,100}?)(\.git)?/?$");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
        public static string InfoOf(string dir) { return Path.Combine(dir, "Saved", "Share", "latest.json"); }

        /// <summary>Reads what Share Game made and makes sure that it is whole enough to post.</summary>
        public static Poster Read(string dir, string name)
        {
            string repo = RepoOf(dir), info = InfoOf(dir);
            if (repo == null) throw new Oops("This project doesn't say which GitHub page its players use. That is set in Updater\\Share\\repo.txt.");
            if (!File.Exists(info)) throw new Oops("There's no finished game to post yet. Press Share game first.");
            Dictionary<string, object> d; try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(info).TrimStart('\uFEFF')); } catch (Exception x) { if (x is IOException) throw; d = null; }
            string v = Say(d, "version"), f = Say(d, "file"), h = Say(d, "sha256"); long size; long.TryParse(Say(d, "size"), out size);
            if (!Regex.IsMatch(v, @"^\d{1,5}\.\d{1,5}\.\d{1,5}$") || !Regex.IsMatch(f, @"^[A-Za-z0-9][A-Za-z0-9._-]*\.zip$") || !Regex.IsMatch(h, "^[0-9a-fA-F]{64}$")) throw new Oops("latest.json in Saved\\Share couldn't be read. Press Share game to make it again.");
            string zip = Path.Combine(Path.GetDirectoryName(info), f);
            if (!File.Exists(zip) || new FileInfo(zip).Length != size) throw new Oops(f + " in Saved\\Share is missing or doesn't belong to this latest.json. Press Share game to make both again.");
            string nice = Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", " ");
            return new Poster { Repo = repo, Version = v, Title = nice + " " + v, Notes = Say(d, "notes"), Zip = zip, Info = info, Size = size, sha = h.ToLowerInvariant() };
        }

        static string Hash(string file) { using (var s = File.OpenRead(file)) using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2")).ToArray()); }
        void Check() { if (Stop) throw new OperationCanceledException(); }

        static IEnumerable<Dictionary<string, object>> List(object o) { return ((o as IEnumerable) ?? new object[0]).OfType<Dictionary<string, object>>(); }
        static bool Yes(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }

        public void Run()
        {
            Progress("Checking the finished game", 0);
            if (Hash(Zip) != sha) throw new Oops(Path.GetFileName(Zip) + " has changed since it was made. Press Share game to make it again.");
            Check();
            string api = "/repos/" + Repo + "/releases", tag = "v" + Version;
            var all = List(GitHub.Call("GET", api + "?per_page=100", null, Repo)).ToList();
            var mine = new Version(Version);
            foreach (var r in all.Where(r => !Yes(r, "draft") && !Yes(r, "prerelease")))
            {
                var m = Regex.Match(Say(r, "tag_name"), @"^v?(\d{1,5}\.\d{1,5}\.\d{1,5})$"); if (!m.Success) continue;
                var v = new Version(m.Groups[1].Value);
                if (v == mine) throw new Oops("Version " + Version + " is already posted. A new one needs a higher version number.");
                if (v > mine) throw new Oops("The players' page already has version " + v + ", which is newer than " + Version + ".");
            }
            // a draft is only visible to its owner. One left over from a try that didn't finish is used again
            var draft = all.FirstOrDefault(r => Yes(r, "draft") && Say(r, "tag_name") == tag);
            if (draft == null) draft = Dict(GitHub.Call("POST", api, new Dictionary<string, object> { { "tag_name", tag }, { "name", Title }, { "body", Notes }, { "draft", true } }, Repo));
            string id = Say(draft, "id"); if (!Regex.IsMatch(id, @"^\d+$")) throw new Oops("GitHub didn't make the release. Try again.");
            Upload(api, id, Zip, "application/zip", sha, "Uploading the game");
            Upload(api, id, Info, "application/json", Hash(Info), "Uploading the update information");
            if (Web != null) Upload(api, id, Web, "application/zip", Hash(Web), "Uploading the browser version");
            Check(); Progress("Making it public", 1);
            var done = Dict(GitHub.Call("PATCH", api + "/" + id, new Dictionary<string, object> { { "tag_name", tag }, { "name", Title }, { "body", Notes }, { "draft", false }, { "make_latest", "true" } }, Repo));
            if (Yes(done, "draft") || Say(done, "tag_name") != tag) throw new Oops("Both files are uploaded, but GitHub didn't make the release public. Press Post to players again.");
        }

        static Dictionary<string, object> Dict(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }

        void Upload(string api, string id, string file, string type, string hash, string what)
        {
            string name = Path.GetFileName(file); long size = new FileInfo(file).Length;
            for (int go = 1; ; go++)
            {
                Check(); bool there = false;
                foreach (var a in List(GitHub.Call("GET", api + "/" + id + "/assets?per_page=100", null, Repo)).Where(a => Say(a, "name") == name).ToList())
                    if (Say(a, "state") == "uploaded" && Say(a, "size") == size.ToString() && Say(a, "digest") == "sha256:" + hash) there = true;
                    else GitHub.Call("DELETE", api + "/assets/" + Say(a, "id"), null, Repo);
                if (there) return;
                if (go > 3) throw new Oops("The upload kept breaking off. Nothing changed for players. Press Post to players to try again.");
                if (go > 1) { Progress("The connection broke, trying again", 0); for (int i = 0; i < Wait / 100; i++) { Check(); Thread.Sleep(100); } }
                try
                {
                    var a = GitHub.Upload(api + "/" + id + "/assets?name=" + Uri.EscapeDataString(name), file, type, Repo, n => { Check(); Progress(what, (double)n / Math.Max(1, size)); });
                    string dig = Say(a, "digest");
                    if (Say(a, "state") == "uploaded" && Say(a, "size") == size.ToString() && (dig == "" || dig == "sha256:" + hash)) return;
                }
                catch (IOException) { Check(); }
                catch (WebException) { Check(); }
            }
        }
    }

    /// <summary>Keeps the newest packed game in one folder and moves the one before it to another. Nothing is ever deleted.</summary>
    static class Builds
    {
        /// <summary>Where old builds go when no folder was chosen for them.</summary>
        public static string OldFor(string latest, string old) { return old != "" ? old : Path.Combine(latest, "Old versions"); }

        static string Full(string dir) { return Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }

        /// <summary>The version and zip a latest.json describes, or null when the folder has no whole build.</summary>
        static string[] In(string dir)
        {
            try
            {
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(dir, "latest.json")).TrimStart('\uFEFF'));
                string v = Convert.ToString(d["version"]), f = Convert.ToString(d["file"]);
                if (!Regex.IsMatch(v, @"^\d{1,5}\.\d{1,5}\.\d{1,5}$") || !Regex.IsMatch(f, @"^[A-Za-z0-9][A-Za-z0-9._ -]*\.zip$") || !File.Exists(Path.Combine(dir, f))) return null;
                return new[] { v, f };
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (KeyNotFoundException) { return null; }
        }

        static readonly Regex Ours = new Regex(@"^(?:\d{1,5}\.\d{1,5}\.\d{1,5}|Build) saved (\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d)(?: \(\d+\))?$");

        /// <summary>Old builds beyond the newest few, newest first. Only folders Pit Crew named itself.</summary>
        public static string[] Extra(string old, int keep)
        {
            if (!Directory.Exists(old)) return new string[0];
            return Directory.GetDirectories(old).Where(d => Ours.IsMatch(Path.GetFileName(d))).OrderByDescending(d => Ours.Match(Path.GetFileName(d)).Groups[1].Value, StringComparer.Ordinal).Skip(keep).ToArray();
        }

        /// <summary>Deletes what Pit Crew put there. A folder holding anything else stays.</summary>
        public static void Delete(string dir)
        {
            foreach (var f in Directory.GetFiles(dir, "*.zip").Concat(Directory.GetFiles(dir, "latest.json"))) File.Delete(f);
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }

        /// <summary>The version to offer for the next build: one up, unless the number has already moved on from what was last packed.</summary>
        public static string Next(string now, string packed)
        {
            var m = Regex.Match(now, @"^(\d{1,5}\.\d{1,5}\.)(\d{1,4})$");
            return m.Success && now == packed ? m.Groups[1].Value + (int.Parse(m.Groups[2].Value) + 1) : now;
        }

        /// <summary>The version of the whole build in a folder, or "".</summary>
        public static string VersionIn(string dir) { var b = In(dir); return b == null ? "" : b[0]; }

        /// <summary>Copies the build in from into latest. Returns what happened, or null when there was nothing to copy.</summary>
        public static string Keep(string from, string latest, string old, DateTime now)
        {
            var made = In(from); if (made == null) return null;
            old = OldFor(latest, old);
            if (string.Equals(Full(latest), Full(from), StringComparison.OrdinalIgnoreCase) || string.Equals(Full(old), Full(from), StringComparison.OrdinalIgnoreCase) || string.Equals(Full(old), Full(latest), StringComparison.OrdinalIgnoreCase))
                throw new Oops("The latest build folder and the old versions folder have to be two different folders, and neither can be Saved\\Share.");
            Directory.CreateDirectory(latest);
            string zip = Path.Combine(latest, made[1]), info = Path.Combine(latest, "latest.json");
            // copy first, so a full disk leaves what is there alone
            string newZip = zip + ".new", newInfo = info + ".new";
            File.Copy(Path.Combine(from, made[1]), newZip, true); File.Copy(Path.Combine(from, "latest.json"), newInfo, true);
            string moved = "";
            var was = In(latest);
            var there = new[] { info, zip, was == null ? zip : Path.Combine(latest, was[1]) }.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).ToArray();
            if (there.Length > 0)
            {
                string name = (was == null ? "Build" : was[0]) + " saved " + now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture), to = Path.Combine(old, name);
                for (int i = 2; Directory.Exists(to); i++) to = Path.Combine(old, name + " (" + i + ")");
                Directory.CreateDirectory(to);
                foreach (var f in there) File.Move(f, Path.Combine(to, Path.GetFileName(f)));
                moved = " The one before it is in " + to + ".";
            }
            File.Move(newZip, zip); File.Move(newInfo, info);
            return "Version " + made[0] + " is in " + latest + "." + moved;
        }
    }
}
