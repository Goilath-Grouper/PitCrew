// A library of Unreal plugins that can be added to any project, and a search of GitHub for more.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PitCrew
{
    class PluginInfo
    {
        public string Name = "", Dir = "", Version = "", Engine = "";
        public string[] Platforms = new string[0];
        public bool HasSource, HasBinaries;
    }

    class Fit { public int Rank; public string Text; }    // 0 made for it, 1 may work, 2 won't

    class Limited : Oops { public Limited(string m) : base(m) { } }

    class Found
    {
        public string Repo = "", Branch = "", About = "", License = "", File;    // File: the .uplugin inside the repository
        public int Stars;
        public PluginInfo Info;
        public Fit Fit;
    }

    static class PluginLib
    {
        internal static string Api = "https://api.github.com", Raw = "https://raw.githubusercontent.com", Zips = "https://codeload.github.com";

        public static PluginInfo Parse(string json, string name)
        {
            var i = new PluginInfo { Name = name };
            try
            {
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json.TrimStart('\uFEFF'));
                object o;
                if (d.TryGetValue("EngineVersion", out o)) i.Engine = Convert.ToString(o);
                if (d.TryGetValue("VersionName", out o)) i.Version = Convert.ToString(o);
                if (d.TryGetValue("SupportedTargetPlatforms", out o) && o is IEnumerable) i.Platforms = ((IEnumerable)o).Cast<object>().Select(Convert.ToString).ToArray();
                i.HasSource = d.TryGetValue("Modules", out o) && o is ICollection && ((ICollection)o).Count > 0;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return i;
        }

        /// <summary>Every plugin in the library folder, including ones a few folders down.</summary>
        public static List<PluginInfo> List(string lib)
        {
            var all = new List<PluginInfo>();
            var level = Directory.Exists(lib) ? Directory.GetDirectories(lib).ToList() : new List<string>();
            for (int depth = 0; depth < 3 && level.Count > 0; depth++)
            {
                var next = new List<string>();
                foreach (var d in level)
                {
                    var u = Directory.GetFiles(d, "*.uplugin");
                    if (u.Length == 0) { next.AddRange(Directory.GetDirectories(d)); continue; }
                    var i = Parse(System.IO.File.ReadAllText(u[0]), Path.GetFileNameWithoutExtension(u[0]));
                    i.Dir = d; i.HasSource = Directory.Exists(Path.Combine(d, "Source")); i.HasBinaries = Directory.Exists(Path.Combine(d, "Binaries"));
                    all.Add(i);
                }
                level = next;
            }
            return all.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static int[] Ver(string v) { var m = Regex.Match(v ?? "", @"^\s*(\d{1,3})\.(\d{1,3})"); return m.Success ? new[] { int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value) } : null; }

        /// <summary>How well a plugin suits a project's Unreal version. builtOnly: it has no source, so it can't be rebuilt.</summary>
        public static Fit Check(PluginInfo i, string engine, bool builtOnly)
        {
            if (i.Platforms.Length > 0 && !i.Platforms.Contains("Win64", StringComparer.OrdinalIgnoreCase)) return new Fit { Rank = 2, Text = "Not made for Windows" };
            var want = Ver(engine); var has = Ver(i.Engine);
            if (want == null) return new Fit { Rank = 1, Text = "Can't tell your Unreal version" };
            if (has == null) return new Fit { Rank = 1, Text = "Doesn't say which Unreal it's for" };
            string made = has[0] + "." + has[1];
            if (has[0] == want[0] && has[1] == want[1]) return new Fit { Rank = 0, Text = "Made for Unreal " + made };
            if (builtOnly) return new Fit { Rank = 2, Text = "Built for Unreal " + made + " only, won't load" };
            bool newer = has[0] > want[0] || has[0] == want[0] && has[1] > want[1];
            return newer ? new Fit { Rank = 2, Text = "Made for newer Unreal " + made } : new Fit { Rank = 1, Text = "Made for Unreal " + made + ", may not compile" };
        }

        static byte[] Get(string url, int most)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "PitCrew/" + Updater.Current; r.Timeout = 30000; r.ReadWriteTimeout = 60000;
            try
            {
                using (var a = r.GetResponse()) using (var s = a.GetResponseStream()) using (var m = new MemoryStream())
                {
                    var b = new byte[65536]; int n;
                    while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > most) throw new Oops("That download is over " + most / 1048576 + " MB, so Pit Crew stopped it."); }
                    return m.ToArray();
                }
            }
            catch (WebException x)
            {
                var a = x.Response as HttpWebResponse;
                if (a != null && ((int)a.StatusCode == 403 || (int)a.StatusCode == 429)) throw new Limited("GitHub only allows a few searches an hour without signing in. Wait a while and try again.");
                throw new Oops("GitHub couldn't be reached. " + x.Message);
            }
        }

        static Dictionary<string, object> Json(string url)
        {
            var s = new JavaScriptSerializer { MaxJsonLength = 32 << 20 };
            return s.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Get(url, 30 << 20)));
        }

        static string Text(IDictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }
        static string UrlPath(string p) { return string.Join("/", p.Split('/').Select(Uri.EscapeDataString).ToArray()); }

        /// <summary>Looks on GitHub, reads each result's .uplugin and puts the ones that suit this Unreal version first.</summary>
        public static List<Found> Search(string words, string engine)
        {
            var v = Ver(engine);
            string q = words.Trim() == "" ? "unreal plugin " + (v == null ? "" : v[0] + "." + v[1]) : words.Trim() + " unreal plugin";
            var items = (IEnumerable)Json(Api + "/search/repositories?per_page=8&q=" + Uri.EscapeDataString(q.Trim()))["items"];
            var found = new List<Found>();
            foreach (Dictionary<string, object> d in items)
            {
                object lic; d.TryGetValue("license", out lic);
                var f = new Found { Repo = Text(d, "full_name"), Branch = Text(d, "default_branch"), About = Text(d, "description"), License = Text(lic as Dictionary<string, object>, "spdx_id") };
                int.TryParse(Text(d, "stargazers_count"), out f.Stars);
                if (!Regex.IsMatch(f.Repo, @"^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$")) continue;
                try
                {
                    var tree = (IEnumerable)Json(Api + "/repos/" + f.Repo + "/git/trees/" + UrlPath(f.Branch) + "?recursive=1")["tree"];
                    f.File = tree.Cast<Dictionary<string, object>>().Select(e => Text(e, "path")).Where(p => p.EndsWith(".uplugin", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Count(c => c == '/')).FirstOrDefault();
                    if (f.File == null) continue;          // not a plugin at all
                    f.Info = Parse(Encoding.UTF8.GetString(Get(Raw + "/" + f.Repo + "/" + UrlPath(f.Branch) + "/" + UrlPath(f.File), 1 << 20)), Path.GetFileNameWithoutExtension(f.File));
                    f.Fit = Check(f.Info, engine, false);
                }
                catch (Limited) { if (found.Count == 0) throw; break; }       // ran out of searches part way
                catch (Oops x) { Log.Write("Skipped " + f.Repo + ": " + x.Message); continue; }
                found.Add(f);
            }
            return found.OrderBy(f => f.Fit.Rank).ThenByDescending(f => f.Stars).ToList();
        }

        /// <summary>Puts a found plugin in the library. It is not added to any project.</summary>
        public static string Download(Found f, string lib)
        {
            string name = f.Info.Name;
            if (!Regex.IsMatch(name, @"^[A-Za-z0-9_][A-Za-z0-9_. -]*$")) throw new Oops("That plugin has a name Windows can't use.");
            byte[] zip = Get(Zips + "/" + f.Repo + "/zip/refs/heads/" + UrlPath(f.Branch), 500 << 20);
            string tmp = Path.Combine(Path.GetTempPath(), "PitCrew-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(tmp);
                System.IO.File.WriteAllBytes(tmp + ".zip", zip);
                Intake.Unzip(tmp + ".zip", tmp);
                // GitHub wraps everything in one folder named after the branch
                string top = Directory.GetDirectories(tmp).Single(), root = Path.GetDirectoryName(Path.Combine(top, f.File.Replace('/', Path.DirectorySeparatorChar)));
                return Store(root, name, lib);
            }
            finally
            {
                try { Directory.Delete(tmp, true); System.IO.File.Delete(tmp + ".zip"); } catch (Exception) { }
            }
        }

        static string Store(string from, string name, string lib)
        {
            string to = Path.Combine(lib, name);
            if (Directory.Exists(to)) throw new Oops(name + " is already in your library. Delete or rename that folder first if you want a new copy.");
            foreach (var file in Sys.Files(from, true))
            {
                string at = Path.Combine(to, Sys.Rel(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(at)); System.IO.File.Copy(file, at);
            }
            return to;
        }

        /// <summary>Takes a zip or folder holding one or more plugins into the library.</summary>
        public static int Import(string path, string lib)
        {
            string tmp = null, from = path;
            try
            {
                if (System.IO.File.Exists(path))
                {
                    if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new Oops("Add a plugin's .zip or its folder.");
                    tmp = Path.Combine(Path.GetTempPath(), "PitCrew-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Intake.Unzip(path, tmp); from = tmp;
                }
                var u = Sys.Files(from).Where(f => f.EndsWith(".uplugin", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (u.Length == 0) throw new Oops("There is no Unreal plugin in " + Path.GetFileName(path) + ".");
                foreach (var f in u) Store(Path.GetDirectoryName(f), Path.GetFileNameWithoutExtension(f), lib);
                return u.Length;
            }
            finally { if (tmp != null) try { Directory.Delete(tmp, true); } catch (Exception) { } }
        }
    }
}
