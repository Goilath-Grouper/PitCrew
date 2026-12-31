// Asks a model running in LM Studio on this PC to explain compile errors and rewrite the files that have them.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PitCrew
{
    static class LmStudio
    {
        public const string Default = "http://127.0.0.1:1234";
        const int MostText = 60000;

        static object Call(string url, object body, int seconds, Action<HttpWebRequest> started)
        {
            try
            {
                var r = (HttpWebRequest)WebRequest.Create(url); r.Proxy = null; r.Timeout = r.ReadWriteTimeout = seconds * 1000;
                if (started != null) started(r);
                if (body != null)
                {
                    r.Method = "POST"; r.ContentType = "application/json";
                    var b = Encoding.UTF8.GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(body));
                    using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length);
                }
                using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(s.ReadToEnd());
            }
            catch (WebException x)
            {
                if (x.Status == WebExceptionStatus.RequestCanceled) throw new OperationCanceledException();
                if (x.Response != null) { string why; using (var s = new StreamReader(x.Response.GetResponseStream())) why = s.ReadToEnd(); throw new Oops("LM Studio couldn't answer. It said: " + (why.Length > 300 ? why.Substring(0, 300) : why)); }
                if (x.Status == WebExceptionStatus.Timeout) throw new Oops("LM Studio took too long. Try a smaller model.");
                throw new Oops("LM Studio isn't answering. Open it, load a model, and start its server (Developer tab).");
            }
            catch (ArgumentException) { throw new Oops("That address didn't answer like LM Studio does."); }
        }

        static Dictionary<string, object> Dict(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
        static object Get(object o, string k) { object v; return Dict(o).TryGetValue(k, out v) ? v : null; }
        static IEnumerable<object> List(object o) { return (o as IEnumerable ?? new object[0]).Cast<object>(); }

        /// <summary>The chat models LM Studio has, any already loaded first.</summary>
        public static string[] Models(string at)
        {
            object reply;
            try { reply = Call(at + "/api/v0/models", null, 10, null); }      // says which are loaded
            catch (Oops) { reply = Call(at + "/v1/models", null, 10, null); }
            var all = List(Get(reply, "data")).Where(m => Convert.ToString(Get(m, "type")) != "embeddings" && Convert.ToString(Get(m, "id")).IndexOf("embed", StringComparison.OrdinalIgnoreCase) < 0);
            return all.OrderByDescending(m => Convert.ToString(Get(m, "state")) == "loaded").Select(m => Convert.ToString(Get(m, "id"))).Where(x => x != "").ToArray();
        }

        /// <summary>The code files the errors point at, as paths inside the project. Only these can be changed by an answer.</summary>
        public static Dictionary<string, string> Sources(string dir, IEnumerable<Problem> problems)
        {
            var got = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string source = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar; int size = 0;
            var all = Sys.Files(dir).Where(f => Regex.IsMatch(f, @"\.(h|cpp|cs)$", RegexOptions.IgnoreCase)).Select(Path.GetFullPath).Where(f => f.StartsWith(source + "Source", StringComparison.OrdinalIgnoreCase) || f.StartsWith(source + "Plugins", StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (var q in problems)
            {
                if (q.File == "") continue;
                string name = q.File.Replace('\\', '/').Split('/').Last();
                var hit = all.FirstOrDefault(f => f.Replace('\\', '/').EndsWith("/" + name, StringComparison.OrdinalIgnoreCase));
                if (hit == null) continue;
                // a .cpp usually needs its header to be understood
                string header = all.FirstOrDefault(f => Path.GetFileName(f).Equals(Path.GetFileNameWithoutExtension(hit) + ".h", StringComparison.OrdinalIgnoreCase));
                foreach (var f in new[] { hit, header }.Where(f => f != null))
                {
                    string rel = f.Substring(source.Length).Replace('\\', '/');
                    if (got.ContainsKey(rel) || got.Count >= 6) continue;
                    string text = File.ReadAllText(f); if (size + text.Length > MostText) continue;
                    got[rel] = text; size += text.Length;
                }
            }
            return got;
        }

        /// <summary>The whole files an answer offers, limited to ones that were sent.</summary>
        public static Dictionary<string, string> Files(string answer, IDictionary<string, string> sent)
        {
            var got = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(answer.Replace("\r\n", "\n"), @"FILE:[ \t]*`?([^\n`*]+?)`?\**[ \t]*\n+```[^\n]*\n(.*?)\n```", RegexOptions.Singleline))
            {
                string rel = m.Groups[1].Value.Trim().Replace('\\', '/'), text = m.Groups[2].Value + "\n", old;
                if (!sent.TryGetValue(rel, out old)) continue;
                var key = sent.Keys.First(k => k.Equals(rel, StringComparison.OrdinalIgnoreCase));
                if (old.Contains("\r\n")) text = text.Replace("\n", "\r\n");
                if (text != old) got[key] = text;
            }
            return got;
        }

        /// <summary>The answer, and whether it ran out of room part way.</summary>
        public static string Ask(string at, string model, IEnumerable<Problem> problems, IDictionary<string, string> files, Action<HttpWebRequest> started, out bool cut)
        {
            var u = new StringBuilder("These errors stopped an Unreal Engine C++ compile:\n\n");
            foreach (var q in problems.Take(30)) u.Append(q.ToString()).Append('\n');
            foreach (var f in files) u.Append("\nFILE: ").Append(f.Key).Append("\n```\n").Append(f.Value).Append("\n```\n");
            const string how = "You fix Unreal Engine C++ compile errors. First say in two or three plain sentences what is wrong. Then, for each file that needs changing, write a line 'FILE: <path exactly as given>' followed by the complete new file in one code block. Never leave parts out or write comments such as 'rest unchanged'. Change only what the errors need.";
            var reply = Call(at + "/v1/chat/completions", new Dictionary<string, object> {
                { "model", model }, { "temperature", 0.1 }, { "stream", false },
                { "messages", new object[] { new Dictionary<string, object> { { "role", "system" }, { "content", how } }, new Dictionary<string, object> { { "role", "user" }, { "content", u.ToString() } } } } }, 600, started);
            var first = List(Get(reply, "choices")).FirstOrDefault();
            string text = Convert.ToString(Get(Get(first, "message"), "content"));
            if (text == "") throw new Oops("LM Studio sent back nothing. Try another model.");
            cut = Convert.ToString(Get(first, "finish_reason")) == "length";
            return Regex.Replace(text, @"<think>.*?</think>\s*", "", RegexOptions.Singleline);
        }
    }
}
