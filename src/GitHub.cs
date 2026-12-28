// Signs in to GitHub with a one-time code: once for reading updates, and separately for posting games.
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
        internal static string Web = "https://github.com", Api = "https://api.github.com", Uploads = "https://uploads.github.com";
        public const string Post_ = "-post";        // the second sign-in, which can write to the players' page. Updates never use it
        static readonly object gate = new object();

        static string Store(string who) { return Path.Combine(Sys.Home, "github" + who + ".dat"); }

        // ---- the saved sign-in: Windows encrypts it for this person on this PC, so a copied folder or USB stick holds nothing usable

        static Dictionary<string, string> Load(string who)
        {
            try { return new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Store(who)), null, DataProtectionScope.CurrentUser))); }
            catch (Exception) { return null; }
        }
        static void Save(string who, Dictionary<string, string> d)
        {
            Directory.CreateDirectory(Sys.Home);
            File.WriteAllBytes(Store(who), ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(d)), null, DataProtectionScope.CurrentUser));
        }
        public static bool SignedIn { get { return Load("") != null; } }
        public static bool CanPost { get { return Load(Post_) != null; } }
        public static void SignOut(string who = "") { try { File.Delete(Store(who)); } catch (IOException) { } }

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
        internal static string Text(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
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
        public static bool Poll(string clientId, DeviceCode c, string who = "")
        {
            var d = Post("/login/oauth/access_token", "client_id=" + Uri.EscapeDataString(clientId) + "&device_code=" + Uri.EscapeDataString(c.Device) + "&grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Adevice_code");
            string error = Text(d, "error");
            if (error == "authorization_pending") return false;
            if (error == "slow_down") { c.Interval = Number(d, "interval", c.Interval + 5); return false; }
            if (Text(d, "access_token") == "") throw new Oops(Why(error));
            Keep(who, clientId, d); return true;
        }

        static void Keep(string who, string clientId, Dictionary<string, object> d)
        {
            int life = Number(d, "expires_in", 0);
            Save(who, new Dictionary<string, string> { { "client", clientId }, { "access", Text(d, "access_token") }, { "refresh", Text(d, "refresh_token") },
                { "until", life > 0 ? DateTime.UtcNow.AddSeconds(life).Ticks.ToString() : "" } });
        }

        static Oops Expired(string who) { SignOut(who); return who == Post_ ? new Oops("Your sign-in for posting ran out. Press Post to players to sign in again.") : new Oops("Your GitHub sign-in ran out. Press Sign in to GitHub again."); }

        static string Token(string who)
        {
            lock (gate)
            {
                var s = Load(who); if (s == null) return null;
                long until; if (!long.TryParse(s["until"], out until) || DateTime.UtcNow.AddMinutes(5).Ticks < until) return s["access"];
                var d = Post("/login/oauth/access_token", "client_id=" + Uri.EscapeDataString(s["client"]) + "&grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(s["refresh"]));
                if (Text(d, "access_token") == "") throw Expired(who);
                Keep(who, s["client"], d); return Text(d, "access_token");
            }
        }

        // ---- the private repository's releases

        static HttpWebResponse Ask(string url, string accept)
        {
            try { return Send(url, accept, Token(""), null); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) throw Expired("");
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

        // ---- posting to the players' page, with the second sign-in

        static HttpWebRequest Write(string url, string method)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string token = Token(Post_); if (token == null) throw new Oops("Sign in to post first. Press Post to players again.");
            var r = (HttpWebRequest)WebRequest.Create(url); r.Method = method; r.UserAgent = "PitCrew/" + Updater.Current; r.Accept = "application/vnd.github+json"; r.AllowAutoRedirect = false; r.Timeout = 60000; r.ReadWriteTimeout = 60000;
            r.ServicePoint.Expect100Continue = false; r.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore); r.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            return r;
        }

        /// <summary>What GitHub's refusal means, or null when it was the connection.</summary>
        static Oops Refused(WebException e, string repo)
        {
            var r = e.Response as HttpWebResponse; if (r == null) return null;
            int code = (int)r.StatusCode; string said = ""; try { said = Text(Json(r), "message"); } catch (Exception) { }
            if (code == 401) return Expired(Post_);
            if (said.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0) return new Oops("GitHub asks to wait a while before posting again. Try again in an hour.");
            if (code == 403 || code == 404) return new Oops("GitHub doesn't let this sign-in post to " + repo + ". On your posting app's page, check that Contents is set to Read and write and that it's installed on that repository.");
            if (code >= 500) return null;
            return new Oops("GitHub didn't accept that" + (said == "" ? "" : ": " + said) + " (" + code + ")");
        }

        static object Reply(HttpWebRequest r)
        {
            using (var a = (HttpWebResponse)r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream()))
            { string t = s.ReadToEnd(); return t == "" ? null : new JavaScriptSerializer { MaxJsonLength = 50000000 }.DeserializeObject(t); }
        }

        public static object Call(string method, string path, Dictionary<string, object> body, string repo)
        {
            var r = Write(Api + path, method);
            try
            {
                if (body != null) { var b = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(body)); r.ContentType = "application/json"; r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
                return Reply(r);
            }
            catch (WebException e) { throw Refused(e, repo) ?? new Oops("Couldn't reach GitHub. Nothing changed for players. Check your internet connection and try again."); }
            catch (IOException) { throw new Oops("Couldn't reach GitHub. Nothing changed for players. Check your internet connection and try again."); }
        }

        /// <summary>Sends one file without loading it into memory. A broken connection comes out as IOException or WebException, so the caller can try again.</summary>
        public static Dictionary<string, object> Upload(string path, string file, string type, string repo, Action<long> sent)
        {
            var r = Write(Uploads + path, "POST"); r.ContentType = type; r.AllowWriteStreamBuffering = false; r.Timeout = 600000;
            try
            {
                using (var f = File.OpenRead(file))
                {
                    r.ContentLength = f.Length; var buf = new byte[131072]; long n = 0; int k;
                    using (var s = r.GetRequestStream()) while ((k = f.Read(buf, 0, buf.Length)) > 0) { sent(n); s.Write(buf, 0, k); n += k; }
                    sent(n);
                }
                return Reply(r) as Dictionary<string, object>;
            }
            catch (OperationCanceledException) { r.Abort(); throw; }
            catch (WebException e) { var o = Refused(e, repo); if (o != null) throw o; throw; }
        }
    }
}
