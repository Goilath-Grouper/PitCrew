// Finds, downloads and installs new versions from the GitHub releases, and knows an installed copy from a portable one.
using System;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PitCrew
{
    class Update { public string Version, Sha, Notes; public long Size; }

    static class Updater
    {
        public const string Releases = "https://github.com/Goilath-Grouper/PitCrew/releases";
        public const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PitCrew";
        public static string Current { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }

        static HttpWebResponse Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "PitCrew/" + Current; r.Timeout = 20000; r.ReadWriteTimeout = 30000; r.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            return (HttpWebResponse)r.GetResponse();
        }

        public static Update Read(string json)
        {
            Func<string, string> g = k => Regex.Match(json, "\"" + k + "\"\\s*:\\s*\"?((?:[^\"\\\\,}]|\\\\.)*)").Groups[1].Value;
            var u = new Update { Version = g("version"), Sha = g("sha256") }; long.TryParse(g("size").Trim(), out u.Size);
            var m = Regex.Match(json, "\"notes\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            try { u.Notes = Regex.Unescape(m.Groups[1].Value); } catch (ArgumentException) { u.Notes = ""; }
            if (!Regex.IsMatch(u.Version, @"^\d{1,5}\.\d{1,5}\.\d{1,5}$") || !Regex.IsMatch(u.Sha, "^[0-9a-fA-F]{64}$") || u.Size <= 0 || u.Size > 100000000) throw new Oops("The update information couldn't be read.");
            return u;
        }

        /// <summary>The newer version, or null when this one is the newest.</summary>
        public static Update Check()
        {
            try
            {
                using (var raw = GitHub.SignedIn ? GitHub.Asset("latest", "latest.json") : Get(Releases + "/latest/download/latest.json").GetResponseStream()) using (var s = new StreamReader(raw))
                { var u = Read(s.ReadToEnd()); return new Version(u.Version) > new Version(Current) ? u : null; }
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                throw new Oops(r != null && r.StatusCode == HttpStatusCode.NotFound ? "No updates found. If your repository is private, press Sign in to GitHub at the bottom of the window." : "Couldn't reach GitHub to check for updates.");
            }
        }

        /// <summary>Keeps the download only if it is exactly the file that was published.</summary>
        public static void Download(Update u, string to)
        {
            bool ok = false;
            try
            {
                using (var s = GitHub.SignedIn ? GitHub.Asset("tags/v" + u.Version, "PitCrew.exe") : Get(Releases + "/download/v" + u.Version + "/PitCrew.exe").GetResponseStream()) using (var f = File.Create(to))
                { var b = new byte[65536]; int n; long got = 0; while ((n = s.Read(b, 0, b.Length)) > 0 && (got += n) <= u.Size) f.Write(b, 0, n); }
                ok = Matches(to, u);
                if (!ok) throw new Oops("The download was incomplete or damaged, so it wasn't installed. Try again.");
            }
            catch (WebException) { throw new Oops("The download failed. Check your internet connection and try again."); }
            finally { if (!ok) try { File.Delete(to); } catch (Exception) { } }
        }

        public static bool Matches(string file, Update u)
        {
            using (var f = File.OpenRead(file)) using (var h = new SHA256CryptoServiceProvider())
                return f.Length == u.Size && BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").Equals(u.Sha, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Windows won't overwrite a running program but lets it be renamed, so step aside and move the new one in.</summary>
        public static void Swap(string exe, string fresh)
        {
            string old = exe + ".old"; File.Delete(old); File.Move(exe, old);
            try { File.Move(fresh, exe); } catch { File.Move(old, exe); throw; }
        }

        public static void CleanUp(string exe)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                for (int i = 0; i < 10; i++) try { File.Delete(exe + ".new"); File.Delete(exe + ".old"); return; } catch (Exception) { Thread.Sleep(500); }
            });
        }

        /// <summary>True when setup put this copy here. Also keeps the version in Windows' app list right after an update.</summary>
        public static bool Installed(string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key, true))
                {
                    string at = k == null ? null : k.GetValue("InstallLocation") as string;
                    if (string.IsNullOrEmpty(at) || !Path.GetFullPath(at).TrimEnd('\\').Equals(Path.GetDirectoryName(exe).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
                    if (k.GetValue("DisplayVersion") as string != Current) k.SetValue("DisplayVersion", Current);
                    return true;
                }
            }
            catch (Exception) { return false; }
        }
    }
}
