// Lets the Claude app use Pit Crew. Claude starts a small copy of this program (the bridge), which speaks MCP and passes each request to the open window.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PitCrew
{
    static class Mcp
    {
        public static string Pipe { get { return "PitCrew-" + Regex.Replace(Environment.UserName, "[^A-Za-z0-9]", "_"); } }
        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 100 }; } }
        static Dictionary<string, object> D(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }

        // ---- what Claude can do

        static object Tool(string name, string what, bool reads, bool destroys, params string[] args)
        {
            var props = D(); var need = new List<string>();
            foreach (var a in args.Concat(new[] { "project?|integer|Which tab: 1 (default) or 2" }))
            {
                var x = a.Split('|'); string n = x[0].TrimEnd('?'); props[n] = D("type", x[1], "description", x[2]); if (!x[0].EndsWith("?")) need.Add(n);
            }
            return D("name", name, "description", what, "inputSchema", D("type", "object", "properties", props, "required", need.ToArray()), "annotations", D("readOnlyHint", reads, "destructiveHint", destroys, "openWorldHint", name == "post_to_players" || name == "package_game"));
        }

        public static object[] Tools()
        {
            return new[] {
                Tool("status", "What Pit Crew is doing now: the open Unreal projects, the last compile and its errors, versions, and any question waiting for the user.", true, false),
                Tool("compile", "Compile the Unreal project. Returns the result, or says that it is still going: then call wait.", false, false),
                Tool("wait", "Wait up to 45 seconds for what is running (compile, packaging, posting) and return the status. Call again while it is still going.", true, false),
                Tool("stop", "Stop the compile, phone build or upload that is running.", false, false),
                Tool("read_log", "The important lines and the end of a log.", true, false, "which?|string|compile (default), package or phone"),
                Tool("list_files", "The project's code and settings files.", true, false, "contains?|string|Only paths containing this text"),
                Tool("read_file", "Read one code or settings file of the project.", true, false, "path|string|Path inside the project, such as Source/Game/Car.cpp"),
                Tool("change_file", "Change or create a code or settings file. Give old_text and new_text to replace one passage, or content for the whole file. It is backed up and can be undone. Compile when all changes are in.", false, true, "path|string|Path inside the project, under Source, Config or Plugins", "old_text?|string|Text to replace. It must be in the file exactly once", "new_text?|string|What to put there", "content?|string|The complete new file, instead of old_text and new_text"),
                Tool("undo_last_change", "Put back the files from before the last change or update.", false, true),
                Tool("build_phone_apk", "Build an Android APK into Saved/Phone. Takes long; call wait.", false, false),
                Tool("package_game", "Pack a new Windows version for players with Share Game.bat. Takes long; call wait. Compile first. With post, it goes on to the players' page afterwards, which is public.", false, false, "version|string|Three numbers, higher than the last one, such as 1.2.0", "notes|string|What's new, for players, in plain words", "post?|boolean|Post it to players when it is packed"),
                Tool("post_to_players", "Post the version that is packed to the players' GitHub page, and to itch.io if that is set up. This is public. Only when the user asked for it. Unless the user allowed posting without asking, they press OK in Pit Crew first.", false, false)
            };
        }

        // ---- the bridge

        /// <summary>Reads requests from Claude until it closes the connection.</summary>
        public static void Serve(string app)
        {
            var enc = new UTF8Encoding(false); var gate = new object();
            using (var i = new StreamReader(Console.OpenStandardInput(), enc)) using (var o = new StreamWriter(Console.OpenStandardOutput(), enc) { NewLine = "\n", AutoFlush = true })
            {
                string l;
                while ((l = i.ReadLine()) != null)
                {
                    if (l.Trim() == "") continue; string one = l;
                    // waiting for a compile mustn't hold up the next request
                    ThreadPool.QueueUserWorkItem(_ => { string a = Answer(one, (n, args) => Send(app, n, args)); if (a != null) lock (gate) try { o.WriteLine(a); } catch (IOException) { } });
                }
            }
        }

        /// <summary>The reply to one line of JSON, or null when none is due.</summary>
        public static string Answer(string line, Func<string, Dictionary<string, object>, KeyValuePair<bool, string>> call)
        {
            object id = null;
            try
            {
                Dictionary<string, object> m; try { m = Json.DeserializeObject(line) as Dictionary<string, object>; } catch (Exception) { m = null; }
                if (m == null) return Json.Serialize(D("jsonrpc", "2.0", "id", null, "error", D("code", -32700, "message", "That isn't JSON.")));
                if (!m.TryGetValue("id", out id) || !m.ContainsKey("method")) return null;
                object pr; m.TryGetValue("params", out pr); var q = pr as Dictionary<string, object> ?? D(); object v, result;
                switch (m["method"] as string)
                {
                    case "initialize":
                        result = D("protocolVersion", q.TryGetValue("protocolVersion", out v) && v is string ? v : "2025-06-18", "capabilities", D("tools", D()), "serverInfo", D("name", "pit-crew", "title", "Pit Crew", "version", Updater.Current),
                            "instructions", "Pit Crew compiles, packages and posts the user's Unreal game on their own PC. Usual order: status, read_file, change_file, compile, wait, fix and compile again until it works, then package_game and post_to_players only when the user asked to release."); break;
                    case "ping": result = D(); break;
                    case "tools/list": result = D("tools", Tools()); break;
                    case "tools/call":
                        object args; q.TryGetValue("arguments", out args); string name = q.TryGetValue("name", out v) ? v as string : null;
                        if (!Tools().Any(t => (string)((Dictionary<string, object>)t)["name"] == name)) return Json.Serialize(D("jsonrpc", "2.0", "id", id, "error", D("code", -32602, "message", "Pit Crew has no tool called " + name)));
                        KeyValuePair<bool, string> r; try { r = call(name, args as Dictionary<string, object> ?? D()); } catch (Exception x) { r = new KeyValuePair<bool, string>(false, x.Message); }
                        result = D("content", new object[] { D("type", "text", "text", r.Value) }, "isError", !r.Key); break;
                    default: return Json.Serialize(D("jsonrpc", "2.0", "id", id, "error", D("code", -32601, "message", "Not supported")));
                }
                return Json.Serialize(D("jsonrpc", "2.0", "id", id, "result", result));
            }
            catch (Exception x) { return Json.Serialize(D("jsonrpc", "2.0", "id", id, "error", D("code", -32603, "message", x.Message))); }
        }

        static KeyValuePair<bool, string> Send(string app, string name, Dictionary<string, object> args)
        {
            for (int go = 0; ; go++)
                using (var c = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut))
                {
                    try { c.Connect(go == 0 ? 1500 : 20000); }
                    catch (Exception x)
                    {
                        if (!(x is TimeoutException || x is IOException)) throw;
                        if (go > 0 || !File.Exists(app)) return new KeyValuePair<bool, string>(false, "Pit Crew isn't answering. Ask the user to open it and check that Claude is connected there (the Claude button).");
                        // through Explorer, so it runs as if the user had opened it and not as a part of the Claude app
                        Process.Start("explorer.exe", "\"" + app + "\""); continue;
                    }
                    var enc = new UTF8Encoding(false); var w = new StreamWriter(c, enc) { AutoFlush = true }; w.WriteLine(Json.Serialize(D("name", name, "args", args)));
                    string back = new StreamReader(c, enc).ReadLine(); if (back == null) return new KeyValuePair<bool, string>(false, "Pit Crew closed before it answered.");
                    var d = (Dictionary<string, object>)Json.DeserializeObject(back); return new KeyValuePair<bool, string>((bool)d["ok"], (string)d["text"]);
                }
        }

        // ---- the window's side

        /// <summary>Answers the bridge for as long as Pit Crew runs. Only this Windows account can connect.</summary>
        public static void Listen(Func<string, Dictionary<string, object>, KeyValuePair<bool, string>> run)
        {
            new Thread(() =>
            {
                for (; ; )
                {
                    NamedPipeServerStream s;
                    try
                    {
                        var sec = new PipeSecurity(); sec.AddAccessRule(new PipeAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
                        s = new NamedPipeServerStream(Pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.None, 65536, 65536, sec); s.WaitForConnection();
                    }
                    catch (Exception x) { Log.Write("Claude connection: " + x.Message); Thread.Sleep(5000); continue; }
                    new Thread(() =>
                    {
                        using (s) try
                        {
                            var enc = new UTF8Encoding(false); var d = (Dictionary<string, object>)Json.DeserializeObject(new StreamReader(s, enc).ReadLine());
                            KeyValuePair<bool, string> r; try { r = run((string)d["name"], d["args"] as Dictionary<string, object> ?? D()); } catch (Exception x) { r = new KeyValuePair<bool, string>(false, x.Message); }
                            var w = new StreamWriter(s, enc) { AutoFlush = true }; w.WriteLine(Json.Serialize(D("ok", r.Key, "text", r.Value))); s.WaitForPipeDrain();
                        }
                        catch (Exception x) { Log.Write("Claude connection: " + x.Message); }
                    }) { IsBackground = true }.Start();
                }
            }) { IsBackground = true }.Start();
        }

        // ---- telling the Claude app about it

        /// <summary>Where the Claude app reads its connections from. The Store kind keeps its own copy, and both can exist.</summary>
        public static string[] Configs(string roaming, string local)
        {
            var at = new List<string>(); string plain = Path.Combine(roaming, "Claude"), packs = Path.Combine(local, "Packages");
            if (Directory.Exists(packs)) foreach (var d in Directory.GetDirectories(packs, "Claude_*")) at.Add(Path.Combine(d, "LocalCache", "Roaming", "Claude"));
            if (at.Count == 0 || Directory.Exists(plain)) if (Directory.Exists(plain)) at.Add(plain);
            return at.Select(d => Path.Combine(d, "claude_desktop_config.json")).ToArray();
        }

        /// <summary>Adds Pit Crew to that file, or takes it out when bridge is null. Everything else in it stays. False when nothing had to change.</summary>
        public static bool Register(string file, string bridge, string app)
        {
            string was = File.Exists(file) ? File.ReadAllText(file) : ""; Dictionary<string, object> d = null;
            if (was.Trim() == "") d = D(); else try { d = Json.DeserializeObject(was) as Dictionary<string, object>; } catch (ArgumentException) { } catch (InvalidOperationException) { }
            if (d == null) throw new Oops("Claude's settings file couldn't be read, so it was left alone:\n" + file);
            object o; d.TryGetValue("mcpServers", out o); var all = o as Dictionary<string, object>;
            if (all == null) { if (o != null) throw new Oops("Claude's settings file has an unexpected layout, so it was left alone:\n" + file); all = D(); }
            object mine; all.TryGetValue("pit-crew", out mine);
            if (bridge == null) { if (mine == null) return false; all.Remove("pit-crew"); }
            else
            {
                var want = D("command", bridge, "args", new object[] { "--mcp", app });
                if (mine != null && Json.Serialize(mine) == Json.Serialize(want)) return false;
                all["pit-crew"] = want;
            }
            d["mcpServers"] = all; Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + ".pitcrew"; File.WriteAllText(tmp, Pretty(d, 0) + "\n", new UTF8Encoding(false));
            if (File.Exists(file)) { File.Copy(file, file + ".before-pitcrew", true); File.Copy(tmp, file, true); File.Delete(tmp); } else File.Move(tmp, file);
            return true;
        }

        static string Pretty(object o, int deep)
        {
            string pad = new string(' ', deep * 2 + 2), end = "\n" + new string(' ', deep * 2);
            var d = o as Dictionary<string, object>; if (d != null) return d.Count == 0 ? "{}" : "{\n" + string.Join(",\n", d.Select(x => pad + Json.Serialize(x.Key) + ": " + Pretty(x.Value, deep + 1)).ToArray()) + end + "}";
            var a = o as object[]; if (a != null) return a.Length == 0 ? "[]" : "[\n" + string.Join(",\n", a.Select(x => pad + Pretty(x, deep + 1)).ToArray()) + end + "]";
            return Json.Serialize(o);
        }

        /// <summary>The bridge is a copy of its own, so an update can replace Pit Crew while Claude is open.</summary>
        public static string Bridge(string exe)
        {
            string to = Path.Combine(Sys.Home, "Claude", "PitCrew-Claude.exe"), old = to + ".old"; Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (File.Exists(to) && Sys.SameFile(exe, to)) return to;
            try
            {
                if (File.Exists(old)) File.Delete(old);
                if (File.Exists(to)) File.Move(to, old);
                File.Copy(exe, to);
            }
            catch (IOException) { if (!File.Exists(to)) throw; }                    // still in use: the older one works too
            catch (UnauthorizedAccessException) { if (!File.Exists(to)) throw; }
            return to;
        }

        // ---- files Claude may touch

        /// <summary>The full path of a code or settings file inside the project. Anything else is refused.</summary>
        public static string Inside(string dir, string path)
        {
            string rel = (path ?? "").Trim().Replace('\\', '/').TrimStart('/'); string full;
            try { full = Path.GetFullPath(Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar))); } catch (Exception) { throw new Oops("That isn't a file path."); }
            var ok = new[] { "Source", "Config", "Plugins" };
            if (rel.Contains(":") || !ok.Any(d => Intake.Inside(Path.Combine(dir, d), full))) throw new Oops("Only files under Source, Config and Plugins can be used.");
            var parts = Sys.Rel(dir, full).Split(Path.DirectorySeparatorChar);
            if (parts.Any(Sys.IsJunk) || !(Sys.IsCode(full) || new[] { ".ini", ".uplugin", ".usf", ".ush" }.Contains(Path.GetExtension(full).ToLowerInvariant()))) throw new Oops("Only code and settings files can be used.");
            return full;
        }

        /// <summary>The new text of a file after a change.</summary>
        public static string Changed(string was, string old, string neu, string content)
        {
            if (content != null) { if (old != null) throw new Oops("Give either content, or old_text and new_text."); return was != null && was.Contains("\r\n") ? content.Replace("\r\n", "\n").Replace("\n", "\r\n") : content; }
            if (string.IsNullOrEmpty(old) || neu == null) throw new Oops("Give old_text and new_text, or content.");
            if (was == null) throw new Oops("That file doesn't exist yet. Give content to create it.");
            bool crlf = was.Contains("\r\n"); string t = was.Replace("\r\n", "\n"), a = old.Replace("\r\n", "\n"), b = neu.Replace("\r\n", "\n"); int i = t.IndexOf(a, StringComparison.Ordinal);
            if (i < 0) throw new Oops("old_text isn't in the file. Read the file again."); if (t.IndexOf(a, i + 1, StringComparison.Ordinal) >= 0) throw new Oops("old_text is in the file more than once. Include more around it.");
            t = t.Substring(0, i) + b + t.Substring(i + a.Length); return crlf ? t.Replace("\n", "\r\n") : t;
        }
    }
}
