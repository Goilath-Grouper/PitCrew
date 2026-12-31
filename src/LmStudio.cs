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

        /// <summary>One question, one answer. cut says that it ran out of room part way.</summary>
        public static string Chat(string at, string model, string how, string text, Action<HttpWebRequest> started, out bool cut)
        {
            var reply = Call(at + "/v1/chat/completions", new Dictionary<string, object> {
                { "model", model }, { "temperature", 0.1 }, { "stream", false },
                { "messages", new object[] { new Dictionary<string, object> { { "role", "system" }, { "content", how } }, new Dictionary<string, object> { { "role", "user" }, { "content", text } } } } }, 600, started);
            var first = List(Get(reply, "choices")).FirstOrDefault();
            string said = Regex.Replace(Convert.ToString(Get(Get(first, "message"), "content")), @"<think>.*?</think>\s*", "", RegexOptions.Singleline).Trim();
            if (said == "") throw new Oops("LM Studio sent back nothing. Try another model.");
            cut = Convert.ToString(Get(first, "finish_reason")) == "length";
            return said;
        }

        /// <summary>What is wrong and, when code files were sent, their fixed versions.</summary>
        public static string Ask(string at, string model, string what, IEnumerable<Problem> problems, IDictionary<string, string> files, string log, Action<HttpWebRequest> started, out bool cut)
        {
            var u = new StringBuilder("An Unreal Engine " + (what == "" ? "C++ compile" : what) + " failed.\n");
            if (problems.Any()) { u.Append("\nErrors:\n"); foreach (var q in problems.Take(30)) u.Append(q.ToString()).Append('\n'); }
            if (log != "") u.Append("\nFrom the log:\n").Append(log).Append('\n');
            foreach (var f in files) u.Append("\nFILE: ").Append(f.Key).Append("\n```\n").Append(f.Value).Append("\n```\n");
            string how = files.Count == 0
                ? "You explain failed Unreal Engine builds to someone who isn't a programmer. Say in plain words what stopped it, then the steps to fix it, most likely cause first. Go only by what the log shows, and say so if it doesn't show the cause."
                : "You fix Unreal Engine C++ compile errors. First say in two or three plain sentences what is wrong. Then, for each file that needs changing, write a line 'FILE: <path exactly as given>' followed by the complete new file in one code block. Never leave parts out or write comments such as 'rest unchanged'. Change only what the errors need.";
            return Chat(at, model, how, u.ToString(), started, out cut);
        }

        /// <summary>The lines of a huge log that matter: anything that looks like trouble, then the end.</summary>
        public static string Digest(string[] log)
        {
            var hot = new Regex(@"\berror\b|\bfailed\b|\bfailure\b|exception|not found|missing|unable to|couldn't|could not|denied|\bsdk\b|exitcode", RegexOptions.IgnoreCase);
            int end = Math.Max(0, log.Length - 60); var seen = new HashSet<string>();
            var keep = log.Take(end).Where(l => hot.IsMatch(l) && seen.Add(l.Trim())).ToArray();
            var all = keep.Skip(Math.Max(0, keep.Length - 80)).Concat(new[] { "[end of the log]" }).Concat(log.Skip(end)).Select(l => l.Length > 400 ? l.Substring(0, 400) : l);
            string s = string.Join("\n", all.ToArray()); return s.Length > 24000 ? s.Substring(s.Length - 24000) : s;
        }

        // ---- release notes

        /// <summary>Lines that came and went between two copies of a project, file by file.</summary>
        public static string Changes(string was, string now)
        {
            Func<string, Dictionary<string, string>> read = d => new[] { "Source", "Config", "Plugins" }.SelectMany(x => Sys.Files(Path.Combine(d, x))).Where(f => Sys.IsCode(f) || f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)).ToDictionary(f => Sys.Rel(d, f).Replace('\\', '/'), f => f, StringComparer.OrdinalIgnoreCase);
            var a = read(was); var b = read(now); var o = new StringBuilder();
            foreach (var rel in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string x, y; a.TryGetValue(rel, out x); b.TryGetValue(rel, out y);
                if (x != null && y != null && Sys.SameFile(x, y)) continue;
                var l1 = x == null ? new string[0] : File.ReadAllLines(x).Select(l => l.Trim()).ToArray(); var l2 = y == null ? new string[0] : File.ReadAllLines(y).Select(l => l.Trim()).ToArray();
                var gone = Less(l1, l2); var add = Less(l2, l1); if (gone.Count + add.Count == 0) continue;
                o.Append("\n" + rel + (x == null ? " (new)" : y == null ? " (removed)" : "") + "\n");
                if (y != null) foreach (var l in gone.Take(60)) o.Append("- " + l + "\n");
                foreach (var l in add.Take(120)) o.Append("+ " + l + "\n");
                if (o.Length > 30000) { o.Append("(more was changed than fits here)\n"); break; }
            }
            return o.ToString();
        }
        static List<string> Less(string[] from, string[] take)
        {
            var n = take.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()); var left = new List<string>(); int c;
            foreach (var l in from) if (l.Length > 2) { if (n.TryGetValue(l, out c) && c > 0) n[l] = c - 1; else left.Add(l); }
            return left;
        }
        public static string Notes(string at, string model, string changes, Action<HttpWebRequest> started)
        {
            bool cut; return Chat(at, model, "You write the 'What's new' note players see when a game updates. From the code changes given, write 1 to 6 short plain lines, each starting with '- '. Only what a player would notice. No file names, no code words, nothing you aren't sure about. If nothing is noticeable, write '- Small fixes'. Reply with the lines only.", changes, started, out cut);
        }

        /// <summary>What looks wrong in code that is about to go in, or null when nothing does.</summary>
        public static string Review(string at, string model, IDictionary<string, string> files, Action<HttpWebRequest> started)
        {
            var u = new StringBuilder(); foreach (var f in files) u.Append("FILE: ").Append(f.Key).Append("\n```\n").Append(f.Value).Append("\n```\n\n");
            bool cut; string a = Chat(at, model, "You check Unreal Engine C++ files for mistakes that will certainly stop them compiling: missing includes for types used, typos, unbalanced braces, functions declared but defined differently. Other project files exist that you can't see, so don't report anything that depends on them. If you find nothing certain, reply with only the word OK. Otherwise list each mistake in one short line with its file.", u.ToString(), started, out cut);
            return Regex.IsMatch(a, @"^\W*OK\b", RegexOptions.IgnoreCase) ? null : a;
        }

        // ---- questions about the project

        /// <summary>The files a question is most likely about, cut to what fits.</summary>
        public static Dictionary<string, string> About(string dir, string question)
        {
            var words = Regex.Matches(question.ToLowerInvariant(), "[a-z0-9]{3,}").Cast<Match>().Select(m => m.Value).Except(new[] { "the", "where", "what", "how", "does", "and", "for", "this", "that", "set", "with", "are", "why", "which", "when", "from", "can", "game", "file" }).Select(w => w.Length > 4 && w.EndsWith("s") ? w.Substring(0, w.Length - 1) : w).Distinct().ToArray();
            var all = new[] { "Source", "Config", "Plugins" }.SelectMany(x => Sys.Files(Path.Combine(dir, x))).Where(f => Sys.IsCode(f) || f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)).Where(f => new FileInfo(f).Length < 2000000);
            var best = all.Select(f => { string t = File.ReadAllText(f), l = t.ToLowerInvariant(), n = Path.GetFileName(f).ToLowerInvariant(); return new { f, t, score = words.Sum(w => (n.Contains(w) ? 20 : 0) + Math.Min(10, Count(l, w))) }; }).Where(x => x.score > 0).OrderByDescending(x => x.score).Take(6).ToArray();
            var got = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); int room = 40000;
            foreach (var x in best)
            {
                string t = x.t;
                if (t.Length > 12000)
                {
                    // only the parts around the words, with line numbers left as they are in the file
                    var l = t.Replace("\r\n", "\n").Split('\n'); var on = new SortedSet<int>();
                    for (int i = 0; i < l.Length; i++) if (words.Any(w => l[i].IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) for (int k = Math.Max(0, i - 6); k <= Math.Min(l.Length - 1, i + 10); k++) on.Add(k);
                    t = string.Join("\n", on.Select(k => (k + 1) + ": " + l[k]).ToArray()); if (t.Length > 12000) t = t.Substring(0, 12000);
                }
                if (t.Length > room) continue; room -= t.Length; got[Sys.Rel(dir, x.f).Replace('\\', '/')] = t;
            }
            return got;
        }
        static int Count(string s, string w) { int n = 0, i = -1; while (n < 10 && (i = s.IndexOf(w, i + 1, StringComparison.Ordinal)) >= 0) n++; return n; }
        public static string Question(string at, string model, string question, IDictionary<string, string> files, Action<HttpWebRequest> started)
        {
            var u = new StringBuilder(); foreach (var f in files) u.Append("FILE: ").Append(f.Key).Append("\n```\n").Append(f.Value).Append("\n```\n\n");
            bool cut; return Chat(at, model, "You answer questions about someone's own Unreal Engine game, going only by the files given. They aren't a programmer, so answer in plain words and name the file and the line or value to look at. If the files don't show the answer, say so.", u + "Question: " + question, started, out cut);
        }

        /// <summary>Takes the model out of memory, so Unreal gets it back. Older versions of LM Studio can't be asked to, which is no reason to stop.</summary>
        public static bool Unload(string at, string model)
        {
            try
            {
                bool any = false;
                foreach (var m in List(Get(Call(at + "/api/v1/models", null, 10, null), "models")))
                    foreach (var i in List(Get(m, "loaded_instances")))
                    {
                        string id = Convert.ToString(Get(i, "id")); if (Convert.ToString(Get(m, "key")) != model && id != model) continue;
                        Call(at + "/api/v1/models/unload", new Dictionary<string, object> { { "instance_id", id } }, 30, null); any = true;
                    }
                return any;
            }
            catch (Oops) { return false; }
        }
    }
}
