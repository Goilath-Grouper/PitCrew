// Signs in to GitHub with a one-time code, so updates can come from a private repository.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PitCrew
{
    class DeviceCode { public string Device, User, Uri; public int Interval, Expires; }

    static class GitHub
    {
        public const string Repo = "Goilath-Grouper/PitCrew";
        // only the tests point these somewhere else
        internal static string Web = "https://github.com", Api = "https://api.github.com";
        static readonly object gate = new object();

        static string Store { get { return Path.Combine(Sys.Home, "github.dat"); } }

        // ---- the saved sign-in: Windows encrypts it for this person on this PC, so a copied folder or USB stick holds nothing usable

        static Dictionary<string, string> Load()
        {
            try { return new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Store), null, DataProtectionScope.CurrentUser))); }
            catch (Exception) { return null; }
        }
        static void Save(Dictionary<string, string> d)
        {
            Directory.CreateDirectory(Sys.Home);
            File.WriteAllBytes(Store, ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(d)), null, DataProtectionScope.CurrentUser));
        }
        public static bool SignedIn { get { return Load() != null; } }
        public static void SignOut() { try { File.Delete(Store); } catch (IOException) { } }

        // ---- talking to GitHub

        static HttpWebResponse Send(string url, string accept, string token, string form)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "PitCrew/" + Updater.Current; r.Accept = accept; r.Timeout = 20000; r.ReadWriteTimeout = 30000; r.AllowAutoRedirect = false;
            r.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            if (token != null) r.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            if (form != null)
            {
                var b = Encoding.ASCII.GetBytes(form); r.Method = "POST"; r.ContentType = "application/x-www-form-urlencoded"; r.ContentLength = b.Length;
                using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            return (HttpWebResponse)r.GetResponse();
        }

        static Dictionary<string, object> Json(HttpWebResponse r)
        {
            using (r) using (var s = new StreamReader(r.GetResponseStream()))
                return new JavaScriptSerializer { MaxJsonLength = 20000000 }.Deserialize<Dictionary<string, object>>(s.ReadToEnd());
        }
        static string Text(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static int Number(Dictionary<string, object> d, string k, int def) { int n; return int.TryParse(Text(d, k), out n) ? n : def; }

        static Dictionary<string, object> Post(string path, string form)
        {
            try { return Json(Send(Web + path, "application/json", null, form)); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && ((int)r.StatusCode == 404 || (int)r.StatusCode == 401)) throw new Oops("GitHub doesn't know that Client ID. Copy it again from your app's page.");
                throw new Oops("Couldn't reach GitHub. Check your internet connection and try again.");
            }
            catch (ArgumentException) { throw new Oops("GitHub sent an answer Pit Crew couldn't read. Try again."); }
        }

        public static bool LooksLikeClientId(string s) { return Regex.IsMatch(s ?? "", @"^[A-Za-z0-9._]{16,40}$"); }

        /// <summary>Step one: get the short code the person types at github.com/login/device.</summary>
        public static DeviceCode Start(string clientId)
        {
            var d = Post("/login/device/code", "client_id=" + Uri.EscapeDataString(clientId));
            if (Text(d, "device_code") == "") throw new Oops(Why(Text(d, "error")));
            string at = Text(d, "verification_uri");
            return new DeviceCode { Device = Text(d, "device_code"), User = Text(d, "user_code"), Uri = at.StartsWith("https://github.com/") ? at : "https://github.com/login/device", Interval = Math.Max(1, Number(d, "interval", 5)), Expires = Number(d, "expires_in", 900) };
        }

        static string Why(string error)
        {
            if (error == "device_flow_disabled") return "Sign-in is switched off for that app. On its GitHub page, tick Enable Device Flow and save.";
            if (error == "access_denied") return "The sign-in was cancelled on GitHub.";
            if (error == "expired_token" || error == "token_expired") return "The code ran out of time. Press Sign in to get a new one.";
            return "GitHub didn't accept that Client ID. Copy it again from your app's page." + (error == "" ? "" : " (" + error + ")");
        }

        /// <summary>Step two, asked every few seconds: true once the person has approved. Slows down when GitHub says to.</summary>
        public static bool Poll(string clientId, DeviceCode c)
        {
            var d = Post("/login/oauth/access_token", "client_id=" + Uri.EscapeDataString(clientId) + "&device_code=" + Uri.EscapeDataString(c.Device) + "&grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Adevice_code");
            string error = Text(d, "error");
            if (error == "authorization_pending") return false;
            if (error == "slow_down") { c.Interval = Number(d, "interval", c.Interval + 5); return false; }
            if (Text(d, "access_token") == "") throw new Oops(Why(error));
            Keep(clientId, d); return true;
        }

        static void Keep(string clientId, Dictionary<string, object> d)
        {
            int life = Number(d, "expires_in", 0);
            Save(new Dictionary<string, string> { { "client", clientId }, { "access", Text(d, "access_token") }, { "refresh", Text(d, "refresh_token") },
                { "until", life > 0 ? DateTime.UtcNow.AddSeconds(life).Ticks.ToString() : "" } });
        }

        static Oops Expired() { SignOut(); return new Oops("Your GitHub sign-in ran out. Press Sign in to GitHub again."); }

        static string Token()
        {
            lock (gate)
            {
                var s = Load(); if (s == null) return null;
                long until; if (!long.TryParse(s["until"], out until) || DateTime.UtcNow.AddMinutes(5).Ticks < until) return s["access"];
                var d = Post("/login/oauth/access_token", "client_id=" + Uri.EscapeDataString(s["client"]) + "&grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(s["refresh"]));
                if (Text(d, "access_token") == "") throw Expired();
                Keep(s["client"], d); return Text(d, "access_token");
            }
        }

        // ---- the private repository's releases

        static HttpWebResponse Ask(string url, string accept)
        {
            try { return Send(url, accept, Token(), null); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) throw Expired();
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) throw new Oops("GitHub shows no posted update to this sign-in. Check that your app is installed on the PitCrew repository.");
                throw new Oops("Couldn't reach GitHub. Check your internet connection and try again.");
            }
        }

        /// <summary>One file from a release. tag is "latest" or "tags/v1.2.0".</summary>
        public static Stream Asset(string tag, string name)
        {
            var release = Json(Ask(Api + "/repos/" + Repo + "/releases/" + tag, "application/vnd.github+json"));
            object list; release.TryGetValue("assets", out list);
            foreach (var o in list as IEnumerable ?? new object[0])
            {
                var a = o as Dictionary<string, object>; if (Text(a, "name") != name) continue;
                string url = Text(a, "url");
                if (!url.StartsWith(Api + "/")) break;          // the sign-in only ever goes to GitHub
                var r = Ask(url, "application/octet-stream");
                int status = (int)r.StatusCode;
                if (status >= 300 && status < 400)
                {
                    // the file itself sits on a storage server with its own one-time address; it gets no sign-in from us
                    string to = r.Headers[HttpResponseHeader.Location]; r.Close();
                    try { var s = Send(to, "application/octet-stream", null, null); return s.GetResponseStream(); }
                    catch (WebException) { throw new Oops("The download failed. Check your internet connection and try again."); }
                }
                return r.GetResponseStream();
            }
            throw new Oops("The newest release has no " + name + ".");
        }
    }
}
