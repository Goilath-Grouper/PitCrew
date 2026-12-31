using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PitCrew
{
    /// <summary>A message meant to be shown to the user as it is.</summary>
    class Oops : Exception { public Oops(string m) : base(m) { } }

    static class Sys
    {
        public static readonly bool Windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        /// <summary>Settings, logs and backups. Kept beside the program so the whole folder can be moved.</summary>
        public static string Home = Environment.GetEnvironmentVariable("PITCREW_HOME");
        public static string Inbox { get { return Path.Combine(Path.GetTempPath(), "PitCrew-Inbox"); } }
        /// <summary>The second tab's first run: it starts with the same sign-ins, chat links and plugin library, but no project.</summary>
        public static void SeedSecond(string main, string home)
        {
            string to = Path.Combine(home, "settings.txt"), from = Path.Combine(main, "settings.txt");
            if (File.Exists(to)) return;
            Directory.CreateDirectory(home);
            foreach (var f in Directory.Exists(main) ? Directory.GetFiles(main, "github*.dat") : new string[0]) File.Copy(f, Path.Combine(home, Path.GetFileName(f)), true);
            var keep = (File.Exists(from) ? File.ReadAllLines(from) : new string[0]).Where(l => !l.StartsWith("project\t") && !l.StartsWith("addAuto\t")).ToList();
            if (!keep.Any(l => l.StartsWith("pluginLib\t") && l.Length > 10)) { keep.RemoveAll(l => l.StartsWith("pluginLib\t")); keep.Add("pluginLib\t" + Path.Combine(main, "Plugins")); }
            File.WriteAllLines(to, keep.ToArray());
        }

        /// <summary>Picks the Data folder next to the program and brings over what version 1.0 kept in AppData. False if that folder can't be written to.</summary>
        public static bool FindHome(string exeDir, string old)
        {
            if (Home != null) return true;
            string data = Path.Combine(exeDir, "Data");
            try { Directory.CreateDirectory(data); string t = Path.Combine(data, "write.tmp"); File.WriteAllText(t, ""); File.Delete(t); }
            catch (Exception) { Home = old; return false; }
            Home = data;
            if (File.Exists(Path.Combine(old, "settings.txt")) && !File.Exists(Path.Combine(data, "settings.txt")))
                try
                {
                    foreach (var f in Directory.GetFiles(old, "*", SearchOption.AllDirectories).OrderBy(f => Path.GetFileName(f) == "settings.txt"))
                    { string to = Path.Combine(data, Rel(old, f)); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to, true); }
                    Directory.Delete(old, true);
                }
                catch (Exception) { }                // whatever didn't move is still in the old place
            return true;
        }

        /// <summary>A USB stick can get another drive letter, so also look on the drive the program runs from.</summary>
        public static string OnThisDrive(string file, string exeDir)
        {
            if (file == "" || File.Exists(file) || !Path.IsPathRooted(file)) return file;
            string here = Path.Combine(Path.GetPathRoot(exeDir), file.Substring(Path.GetPathRoot(file).Length));
            return File.Exists(here) ? here : file;
        }

        public static readonly string[] Junk = { "Binaries", "Intermediate", "Saved", "DerivedDataCache", ".git", ".vs", ".idea", ".vscode", "__MACOSX" };
        public static readonly string[] CodeExt = { ".h", ".hpp", ".inl", ".cpp", ".c", ".cc", ".cs" };

        public static bool IsJunk(string name) { return Junk.Contains(name, StringComparer.OrdinalIgnoreCase); }
        public static bool IsCode(string file) { return CodeExt.Contains(Path.GetExtension(file).ToLowerInvariant()); }

        /// <summary>Every file below a folder, leaving out build leftovers.</summary>
        public static IEnumerable<string> Files(string dir, bool keepBinaries = false)
        {
            var todo = new Stack<string>();
            if (Directory.Exists(dir)) todo.Push(dir);
            while (todo.Count > 0)
            {
                string d = todo.Pop();
                string[] files, dirs;
                try { files = Directory.GetFiles(d); dirs = Directory.GetDirectories(d); }
                catch (UnauthorizedAccessException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                foreach (var f in files) yield return f;
                foreach (var s in dirs)
                {
                    string n = Path.GetFileName(s);
                    if (keepBinaries && n.Equals("Binaries", StringComparison.OrdinalIgnoreCase)) todo.Push(s);
                    else if (!IsJunk(n)) todo.Push(s);
                }
            }
        }

        public static string Rel(string root, string path)
        {
            root = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            path = Path.GetFullPath(path);
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Oops("A file sits outside its folder: " + path);
            return path.Substring(root.Length);
        }

        public static bool SameFile(string a, string b)
        {
            var x = new FileInfo(a); var y = new FileInfo(b);
            if (!y.Exists || x.Length != y.Length) return false;
            using (var s = File.OpenRead(a)) using (var t = File.OpenRead(b))
            {
                var p = new byte[65536]; var q = new byte[65536];
                while (true)
                {
                    int n = Fill(s, p), m = Fill(t, q);
                    if (n != m) return false;
                    if (n == 0) return true;
                    for (int i = 0; i < n; i++) if (p[i] != q[i]) return false;
                }
            }
        }
        static int Fill(Stream s, byte[] b) { int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k; return n; }
    }

    class Settings
    {
        readonly Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly string file;
        public Settings(string file)
        {
            this.file = file;
            if (!File.Exists(file)) return;
            foreach (var l in File.ReadAllLines(file)) { int i = l.IndexOf('\t'); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); }
        }
        public string this[string k]
        {
            get { string v; return d.TryGetValue(k, out v) ? v : ""; }
            set
            {
                d[k] = value;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string tmp = file + ".new";
                File.WriteAllLines(tmp, d.Select(p => p.Key + "\t" + p.Value).ToArray());
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
        }
        public bool Flag(string k, bool def) { string v = this[k]; return v == "" ? def : v == "1"; }
        public void Flag(string k, object v) { this[k] = (bool)v ? "1" : "0"; }
    }

    class Project
    {
        public string File, Dir, Name, Association, Target;
        public bool HasCode;

        public static Project Load(string uproject)
        {
            if (!System.IO.File.Exists(uproject)) throw new Oops("That project file is no longer there:\n" + uproject);
            var p = new Project { File = Path.GetFullPath(uproject) };
            p.Dir = Path.GetDirectoryName(p.File);
            p.Name = Path.GetFileNameWithoutExtension(p.File);
            p.Refresh();
            return p;
        }

        public void Refresh()
        {
            var m = Regex.Match(System.IO.File.ReadAllText(File), "\"EngineAssociation\"\\s*:\\s*\"([^\"]*)\"");
            Association = m.Success ? m.Groups[1].Value : "";
            string src = Path.Combine(Dir, "Source");
            var targets = Directory.Exists(src) ? Directory.GetFiles(src, "*.Target.cs", SearchOption.TopDirectoryOnly) : new string[0];
            HasCode = targets.Length > 0;
            string ed = targets.FirstOrDefault(t => Regex.IsMatch(System.IO.File.ReadAllText(t), @"TargetType\s*\.\s*Editor"));
            Target = ed != null ? Path.GetFileName(ed).Replace(".Target.cs", "") : Name + "Editor";
        }

        /// <summary>Changes whenever something that needs compiling changes.</summary>
        public string Fingerprint()
        {
            var list = new List<string> { File };
            if (HasCode || Directory.Exists(Path.Combine(Dir, "Source")))
            {
                list.AddRange(Sys.Files(Path.Combine(Dir, "Source")));
                string plugs = Path.Combine(Dir, "Plugins");
                if (Directory.Exists(plugs))
                    foreach (var up in Sys.Files(plugs).Where(f => f.EndsWith(".uplugin", StringComparison.OrdinalIgnoreCase)))
                    {
                        list.Add(up);
                        list.AddRange(Sys.Files(Path.Combine(Path.GetDirectoryName(up), "Source")).Where(Sys.IsCode));
                    }
            }
            else list.AddRange(Sys.Files(Path.Combine(Dir, "Content")).Where(f => f.EndsWith(".uasset") || f.EndsWith(".umap")));
            list.Sort(StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            foreach (var f in list) { var i = new FileInfo(f); if (i.Exists) sb.Append(f).Append('|').Append(i.Length).Append('|').Append(i.LastWriteTimeUtc.Ticks).Append('\n'); }
            using (var h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "");
        }
    }

    static class Engine
    {
        public static bool Valid(string dir) { return !string.IsNullOrEmpty(dir) && File.Exists(BuildBat(dir)); }
        public static string BuildBat(string dir) { return Path.Combine(dir, "Engine", "Build", "BatchFiles", "Build.bat"); }
        public static string Editor(string dir, bool cmd) { return Path.Combine(dir, "Engine", "Binaries", "Win64", cmd ? "UnrealEditor-Cmd.exe" : "UnrealEditor.exe"); }

        public static string Version(string dir)
        {
            try
            {
                string t = File.ReadAllText(Path.Combine(dir, "Engine", "Build", "Build.version"));
                Func<string, string> g = k => Regex.Match(t, "\"" + k + "\"\\s*:\\s*(\\d+)").Groups[1].Value;
                return g("MajorVersion") + "." + g("MinorVersion") + "." + g("PatchVersion");
            }
            catch { return ""; }
        }

        /// <summary>Finds the Unreal version a project asks for, or null.</summary>
        public static string Find(Project p)
        {
            // a project sitting inside an engine's own folder
            for (var d = new DirectoryInfo(p.Dir); d != null; d = d.Parent) if (Valid(d.FullName)) return d.FullName;
            foreach (var c in Candidates(p.Association)) { try { if (Valid(c)) return Path.GetFullPath(c); } catch (Exception) { } }
            return null;
        }

        static IEnumerable<string> Candidates(string a)
        {
            if (a == "") yield break;
            if (Sys.Windows)
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    yield return Reg(RegistryHive.LocalMachine, view, @"SOFTWARE\EpicGames\Unreal Engine\" + a, "InstalledDirectory");
                yield return Reg(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Epic Games\Unreal Engine\Builds", a);
                string dat = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
                if (File.Exists(dat))
                    foreach (Match m in Regex.Matches(File.ReadAllText(dat), "\"InstallLocation\"\\s*:\\s*\"([^\"]*)\""))
                    {
                        string dir = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (dir.TrimEnd('\\', '/').EndsWith("UE_" + a, StringComparison.OrdinalIgnoreCase)) yield return dir;
                    }
            }
            foreach (var drive in Drives())
                foreach (var mid in new[] { "", @"Program Files\Epic Games", "Epic Games", "SteamLibrary", "Games", @"Games\Epic Games", "Unreal", "UnrealEngine" })
                    yield return Path.Combine(drive, mid, "UE_" + a);
        }

        static IEnumerable<string> Drives()
        {
            if (!Sys.Windows) return new string[0];
            return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName).ToArray();
        }

        static string Reg(RegistryHive h, RegistryView v, string key, string name)
        {
            try { using (var b = RegistryKey.OpenBaseKey(h, v)) using (var k = b.OpenSubKey(key)) return k == null ? null : k.GetValue(name) as string; }
            catch (Exception) { return null; }
        }

        public static Process[] Running() { return Process.GetProcessesByName("UnrealEditor"); }
        public static bool IsRunning() { var r = Running(); foreach (var p in r) p.Dispose(); return r.Length > 0; }
    }

    class Problem
    {
        public string File = "", Code = "", Text = ""; public int Line;
        public override string ToString() { return (File == "" ? "" : File + (Line > 0 ? "(" + Line + ")" : "") + ": ") + (Code == "" ? "" : Code + ": ") + Text; }
    }

    class Result { public bool Ok, Stopped; public string Help = "", What = ""; public TimeSpan Took; public List<Problem> Problems = new List<Problem>(); public string Log; public bool UpToDate; }

    class Builder
    {
        public event Action<string> Line;
        public event Action<int, int> Progress;
        readonly Project p; readonly string engine;
        Process proc; volatile bool stop;
        readonly List<string> lines = new List<string>();
        public Builder(Project p, string engine) { this.p = p; this.engine = engine; }

        public Result Run(bool blueprints)
        {
            var sw = Stopwatch.StartNew(); var r = new Result();
            int code = 0;
            if (p.HasCode)
                code = Exec(Batch(Engine.BuildBat(engine), p.Target + " Win64 Development \"-Project=" + p.File + "\" -WaitMutex"));
            if (code == 0 && !stop && (blueprints || !p.HasCode))
            {
                Add("Checking Blueprints...");
                code = Exec(new ProcessStartInfo(Engine.Editor(engine, true), "\"" + p.File + "\" -run=CompileAllBlueprints -unattended -nop4 -nosplash -nullrhi -stdout"));
            }
            r.Took = sw.Elapsed; r.Stopped = stop;
            lock (lines)
            {
                r.Problems = Parse(lines);
                r.Ok = code == 0 && !stop;
                r.UpToDate = lines.Any(l => l.Contains("Target is up to date"));
                if (r.Ok) r.Problems.Clear(); else r.Help = Explain(lines);
                string dir = Path.Combine(Sys.Home, "Logs"); Directory.CreateDirectory(dir);
                r.Log = Path.Combine(dir, p.Name + "-last.log");
                File.WriteAllLines(r.Log, lines.ToArray());
            }
            return r;
        }

        /// <summary>Runs Unreal's packaging tool for a phone, reading what it says the same way.</summary>
        public Result RunPhone(string uat, string args)
        {
            var sw = Stopwatch.StartNew(); var r = new Result { What = "phone build" };
            int code = Exec(Batch(uat, args)); r.Took = sw.Elapsed; r.Stopped = stop;
            lock (lines)
            {
                r.Ok = code == 0 && !stop; if (!r.Ok) { r.Problems = Parse(lines); r.Help = Explain(lines); }
                string dir = Path.Combine(Sys.Home, "Logs"); Directory.CreateDirectory(dir);
                r.Log = Path.Combine(dir, p.Name + "-phone.log"); File.WriteAllLines(r.Log, lines.ToArray());
            }
            return r;
        }

        /// <summary>Runs a .bat. The outer quotes are what cmd /s needs when paths have spaces.</summary>
        public static ProcessStartInfo Batch(string bat, string args)
        {
            if (!Sys.Windows) return new ProcessStartInfo("/bin/sh", "\"" + bat + "\" " + args);
            return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /s /c \"\"" + bat + "\" " + args + "\"");
        }

        int Exec(ProcessStartInfo i)
        {
            i.UseShellExecute = false; i.CreateNoWindow = true; i.RedirectStandardOutput = i.RedirectStandardError = true; i.WorkingDirectory = p.Dir;
            using (proc = new Process { StartInfo = i })
            {
                proc.OutputDataReceived += (s, e) => Add(e.Data);
                proc.ErrorDataReceived += (s, e) => Add(e.Data);
                if (stop) return 1;
                proc.Start(); proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
                proc.WaitForExit();
                int c = proc.ExitCode; proc = null; return c;
            }
        }

        void Add(string s)
        {
            if (s == null) return;
            lock (lines) lines.Add(s);
            if (Line != null) Line(s);
            var m = Regex.Match(s, @"^\s*\[(\d+)/(\d+)\]");
            if (m.Success && Progress != null) Progress(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
        }

        public void Stop()
        {
            stop = true;
            var q = proc; if (q == null) return;
            try
            {
                if (Sys.Windows) using (var k = Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + q.Id) { UseShellExecute = false, CreateNoWindow = true })) k.WaitForExit(10000);
                else q.Kill();
            }
            catch (Exception) { }
        }

        static readonly Regex Located = new Regex(@"^\s*(?:\[[^\]]*\]\s*)?(?<f>(?:[A-Za-z]:)?[^:*?""<>|]+?)\((?<l>\d+)(?:,\d+)?\)\s*:\s*(?:fatal\s+)?error\s*(?<c>[A-Z]+\d+)?\s*:\s*(?<m>.+)$", RegexOptions.IgnoreCase);
        static readonly Regex Linker = new Regex(@"^\s*(?<f>[^:]*(?::[\\/][^:]*)?)\s*:\s*(?:fatal\s+)?error\s+(?<c>[A-Z]+\d+)\s*:\s*(?<m>.+)$", RegexOptions.IgnoreCase);
        static readonly Regex Blueprint = new Regex(@"Log(?:Blueprint|CompileAllBlueprints\w*)\s*:\s*Error:\s*(?<m>.+)$");
        static readonly Regex Plain = new Regex(@"^\s*(?:ERROR|UnrealBuildTool\s*:\s*error|UbtError)\s*:\s*(?<m>.+)$", RegexOptions.IgnoreCase);

        public static List<Problem> Parse(IEnumerable<string> lines)
        {
            var list = new List<Problem>(); var seen = new HashSet<string>();
            foreach (var l in lines)
            {
                Problem q = null; Match m;
                if ((m = Located.Match(l)).Success) q = new Problem { File = m.Groups["f"].Value.Trim(), Line = int.Parse(m.Groups["l"].Value), Code = m.Groups["c"].Value, Text = m.Groups["m"].Value.Trim() };
                else if ((m = Linker.Match(l)).Success) q = new Problem { File = m.Groups["f"].Value.Trim(), Code = m.Groups["c"].Value, Text = m.Groups["m"].Value.Trim() };
                else if ((m = Blueprint.Match(l)).Success) q = new Problem { File = "Blueprint", Text = m.Groups["m"].Value.Trim() };
                else if ((m = Plain.Match(l)).Success) q = new Problem { Text = m.Groups["m"].Value.Trim() };
                if (q != null && seen.Add(q.ToString())) list.Add(q);
            }
            return list;
        }

        /// <summary>Everything Claude needs to fix a failed compile: the errors, and the code around each one.</summary>
        public static string Report(Project p, string engine, Result r)
        {
            var sb = new StringBuilder("My Unreal project " + p.Name + " " + (r.What == "" ? "didn't compile" : "failed at the " + r.What) + " (Unreal " + engine + "). Can you fix it?\r\n");
            Func<string, string> shorter = s => Regex.Replace(s, Regex.Escape(p.Dir).Replace(@"\\", @"[\\/]") + @"[\\/]", "", RegexOptions.IgnoreCase);
            if (r.Problems.Count == 0)
            {
                if (r.Help != "") sb.Append("\r\n" + r.Help + "\r\n");
                if (r.Log != null && File.Exists(r.Log)) { var a = File.ReadAllLines(r.Log); sb.Append("\r\nEnd of the log:\r\n"); foreach (var l in a.Skip(Math.Max(0, a.Length - 40))) sb.Append(shorter(l) + "\r\n"); }
                return sb.ToString();
            }
            int shown = 0;
            foreach (var q in r.Problems.Take(25))
            {
                sb.Append("\r\n" + shorter(q.ToString()) + "\r\n");
                try
                {
                    if (q.Line < 1 || shown >= 10 || !Sys.IsCode(q.File) || !File.Exists(q.File)) continue;
                    var a = File.ReadAllLines(q.File); shown++;
                    for (int i = Math.Max(1, q.Line - 2); i <= Math.Min(a.Length, q.Line + 2); i++) { string c = a[i - 1]; sb.Append((i == q.Line ? "> " : "  ") + i + ": " + (c.Length > 300 ? c.Substring(0, 300) + "..." : c) + "\r\n"); }
                }
                catch (Exception) { }
            }
            if (r.Problems.Count > 25) sb.Append("\r\n...and " + (r.Problems.Count - 25) + " more\r\n");
            return sb.ToString();
        }

        /// <summary>The id in a pasted claude.ai chat link, or null.</summary>
        public static string ChatId(string link)
        {
            var m = Regex.Match(link ?? "", @"^\s*(?:https?://|claude://)?(?:www\.)?claude\.ai/chat/([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})(?:[/?#]\S*)?\s*$", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
        }

        /// <summary>The Claude desktop app, or a browser showing a claude.ai tab. Other windows that merely mention Claude don't count.</summary>
        public static bool IsClaudeWindow(string app, string title)
        {
            if (string.Equals(app, "claude", StringComparison.OrdinalIgnoreCase)) return true;
            return Regex.IsMatch(app ?? "", "^(chrome|msedge|firefox|brave|opera|vivaldi)$", RegexOptions.IgnoreCase) && Regex.IsMatch(title ?? "", "(^| - )Claude($| [-\u2013\u2014] | and [0-9]+ more page)");
        }

        /// <summary>Links can open a chat but only a new one can be filled in. Windows drops web links much over 2000 characters, so long reports are pasted.</summary>
        public static string ClaudeLink(string chat, string report, bool app, out bool filled)
        {
            string at = (app ? "claude" : "https") + "://claude.ai/"; filled = false;
            if (chat != "new") return at + "chat/" + chat;
            string full = at + "new?q=" + Uri.EscapeDataString(report); filled = full.Length <= 2000;
            return filled ? full : at + "new";
        }

        public static string Explain(IList<string> lines)
        {
            string all = string.Join("\n", lines.ToArray());
            Func<string, bool> has = s => Regex.IsMatch(all, s, RegexOptions.IgnoreCase);
            if (has("Platform Android is not a valid platform|Android SDK.*(not|missing)|ANDROID_HOME|SDK for Android|NDKROOT")) return "Unreal's Android tools aren't set up. Install Android Studio, then run SetupAndroid.bat in Unreal's Engine\\Extras\\Android folder.";
            if (has("Live Coding is active")) return "Unreal is still open. Close it and compile again.";
            if (has("invalid SDK setup|not a valid platform to build|Unable to find valid.*(toolchain|compiler|Visual)|Visual Studio.*must be installed|No available.*compiler"))
                return "Unreal can't find Visual Studio's C++ tools. Open Visual Studio Installer, press Modify, and tick \"Game development with C++\".";
            if (has("error C1076|error C3859|error C1060|paging file is too small|out of heap space")) return "Your PC ran out of memory while compiling. Close other programs and compile again.";
            if (has("not enough space on the disk|No space left")) return "The drive is full. Free up some space and compile again.";
            if (has(@"LNK1104.*\.(dll|exe)")) return "A finished file is in use, usually because Unreal or the game is still open. Close it and compile again.";
            if (has("Couldn't find target rules file")) return "The Source folder doesn't match this project. Its .Target.cs file is missing or has another name.";
            if (has("cannot find the path specified|is not recognized as an internal")) return "Part of Unreal is missing. In the Epic Games Launcher, open the menu on your engine version and press Verify.";
            return "";
        }
    }

    // ---- bringing files in -------------------------------------------------

    class Copy { public string From, To; public bool Replaces; }

    class Plan
    {
        public string What = "";
        public List<Copy> Copies = new List<Copy>();
        public List<string> Removes = new List<string>();
        public string Temp;                 // unpacked zip, deleted afterwards
        public string SwitchTo;             // open this project instead of copying
        public string AskSwitch;            // could be either: ask
        public bool Check;                  // someone is at the PC, so new code can be looked over first
        public bool Unpacked;               // a whole project was unzipped into a new folder
        public bool Nothing { get { return SwitchTo == null && Copies.Count == 0 && Removes.Count == 0; } }
        public void Clean() { if (Temp != null) try { Directory.Delete(Temp, true); } catch (Exception) { } }
    }

    static class Intake
    {
        public static Plan Make(string[] paths, Project p)
        {
            paths = paths.Where(x => File.Exists(x) || Directory.Exists(x)).ToArray();
            if (paths.Length == 0) throw new Oops("Those files are no longer there.");
            if (paths.Length == 1)
            {
                string one = paths[0], ext = Path.GetExtension(one).ToLowerInvariant();
                if (Directory.Exists(one)) return Folder(one, p, Path.GetFileName(one.TrimEnd('\\', '/')), false);
                if (ext == ".uproject") return new Plan { SwitchTo = one };
                if (ext == ".zip")
                {
                    var whole = NewProject(one, p); if (whole != null) return whole;
                    string tmp = Path.Combine(Sys.Home, "Unpacked", Guid.NewGuid().ToString("N").Substring(0, 8));
                    var made = new Plan { Temp = tmp };
                    try { Unzip(one, tmp); var r = Folder(tmp, Need(p), Path.GetFileName(one), true); r.Temp = tmp; return r; }
                    catch { made.Clean(); throw; }
                }
                if (ext == ".rar" || ext == ".7z") throw new Oops("Pit Crew can open .zip files, but not " + ext + ". Unpack it first, then drop the folder here.");
            }
            if (paths.Any(x => Directory.Exists(x) || ".zip.uproject.rar.7z".Contains(Path.GetExtension(x).ToLowerInvariant()) && Path.GetExtension(x) != ""))
                throw new Oops("Drop one zip, folder or project at a time. Several code files together are fine.");
            return Loose(paths, Need(p));
        }

        /// <summary>A zip of a whole project that can't go into the open one (none open, deleted, or a different game) is unpacked beside the zip.</summary>
        static Plan NewProject(string zip, Project p)
        {
            string name;
            try
            {
                using (var z = ZipFile.OpenRead(zip))
                    name = z.Entries.Select(e => e.FullName.Replace('\\', '/').Split('/')).Where(s => s.Length <= 4 && !s.Any(Sys.IsJunk) && s.Last().EndsWith(".uproject", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(s => s.Length).Select(s => Path.GetFileNameWithoutExtension(s.Last())).FirstOrDefault();
            }
            catch (InvalidDataException) { return null; }          // the normal route explains it
            if (name == null || p != null && File.Exists(p.File) && name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) return null;
            string stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(zip)), Path.GetFileNameWithoutExtension(zip).Trim()), dir = stem;
            for (int n = 2; Directory.Exists(dir) || File.Exists(dir); n++) dir = stem + " " + n;
            try
            {
                Unzip(zip, dir);
                string kind, file; FindRoot(dir, out kind, out file);
                if (kind != "project") throw new Oops("There is no Unreal project in " + Path.GetFileName(zip) + ".");
                return new Plan { What = Path.GetFileName(zip), SwitchTo = file, Unpacked = true };
            }
            catch { try { Directory.Delete(dir, true); } catch (Exception) { } throw; }
        }

        static Project Need(Project p) { if (p == null) throw new Oops("Choose your project first, by dropping its .uproject file here or pressing Choose project."); return p; }

        public static void Unzip(string zip, string dir)
        {
            Directory.CreateDirectory(dir);
            string root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
            try
            {
                using (var z = ZipFile.OpenRead(zip))
                    foreach (var e in z.Entries)
                    {
                        string name = e.FullName.Replace('\\', '/');
                        if (name.EndsWith("/")) continue;
                        if (name.Split('/').Any(s => s == ".." || s.Contains(":"))) throw new Oops("This zip has files that would land outside your project, so it was not used.");
                        string to = Path.GetFullPath(Path.Combine(dir, name.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
                        if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Oops("This zip has files that would land outside your project, so it was not used.");
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        e.ExtractToFile(to, true);
                    }
            }
            catch (InvalidDataException) { throw new Oops("This zip is damaged or did not finish downloading. Download it again."); }
        }

        static string FindRoot(string dir, out string kind, out string file)
        {
            var level = new List<string> { dir };
            for (int depth = 0; depth < 4 && level.Count > 0; depth++)
            {
                foreach (var d in level) { var u = Directory.GetFiles(d, "*.uproject"); if (u.Length > 0) { kind = "project"; file = u[0]; return d; } }
                foreach (var d in level) { var u = Directory.GetFiles(d, "*.uplugin"); if (u.Length > 0) { kind = "plugin"; file = u[0]; return d; } }
                foreach (var d in level) if (Directory.Exists(Path.Combine(d, "Source"))) { kind = "part"; file = null; return d; }
                level = level.SelectMany(d => Directory.GetDirectories(d)).Where(d => !Sys.IsJunk(Path.GetFileName(d))).ToList();
            }
            kind = "loose"; file = null; return dir;
        }

        static Plan Folder(string dir, Project p, string label, bool zip)
        {
            // someone dropped the Source folder itself
            if (!zip && Path.GetFileName(dir.TrimEnd('\\', '/')).Equals("Source", StringComparison.OrdinalIgnoreCase))
            {
                Need(p); var s = new Plan { What = label };
                if (Path.GetFullPath(dir).Equals(Path.Combine(p.Dir, "Source"), StringComparison.OrdinalIgnoreCase)) throw new Oops("That is this project's own Source folder, so there is nothing to copy.");
                Tree(s, dir, Path.Combine(p.Dir, "Source"), false); return s;
            }
            string kind, file, root = FindRoot(dir, out kind, out file);
            var plan = new Plan { What = label };
            if (kind == "project")
            {
                string name = Path.GetFileNameWithoutExtension(file);
                bool same = p != null && name.Equals(p.Name, StringComparison.OrdinalIgnoreCase);
                if (!zip && (!same || Path.GetFullPath(file).Equals(p.File, StringComparison.OrdinalIgnoreCase))) return new Plan { SwitchTo = file };
                if (!same) throw new Oops("This zip is for " + name + ", but " + p.Name + " is open. Nothing was changed.");
                if (!zip) plan.AskSwitch = file;
                foreach (var f in Directory.GetFiles(root)) One(plan, f, Path.Combine(p.Dir, Path.GetFileName(f)));
                foreach (var d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    if (Sys.IsJunk(n)) continue;
                    if (n.Equals("Plugins", StringComparison.OrdinalIgnoreCase)) Plugins(plan, d, Path.Combine(p.Dir, n));
                    else Tree(plan, d, Path.Combine(p.Dir, n), n.Equals("Source", StringComparison.OrdinalIgnoreCase));
                }
                return plan;
            }
            Need(p);
            if (kind == "plugin") { Tree(plan, root, Path.Combine(p.Dir, "Plugins", Path.GetFileNameWithoutExtension(file)), true); return plan; }
            if (kind == "part")
            {
                foreach (var n in new[] { "Source", "Config", "Content" }) Tree(plan, Path.Combine(root, n), Path.Combine(p.Dir, n), false);
                string pl = Path.Combine(root, "Plugins"); if (Directory.Exists(pl)) Plugins(plan, pl, Path.Combine(p.Dir, "Plugins"));
                return plan;
            }
            var code = Sys.Files(dir).Where(f => Sys.IsCode(f) || f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (code.Length == 0) throw new Oops("There are no Unreal files in " + label + ".");
            var l = Loose(code, p); l.What = label; return l;
        }

        /// <summary>Each plugin that comes in replaces its old copy. Plugins it doesn't mention, such as DLSS, stay.</summary>
        static void Plugins(Plan plan, string from, string to)
        {
            foreach (var f in Directory.GetFiles(from)) One(plan, f, Path.Combine(to, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(from)) Tree(plan, d, Path.Combine(to, Path.GetFileName(d)), Directory.GetFiles(d, "*.uplugin").Length > 0);
        }

        static void One(Plan plan, string from, string to)
        {
            bool there = File.Exists(to);
            if (there && Sys.SameFile(from, to)) return;     // leaving it alone keeps the compile short
            plan.Copies.Add(new Copy { From = from, To = to, Replaces = there });
        }

        static void Tree(Plan plan, string from, string to, bool mirror)
        {
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Sys.Files(from, true)) { string r = Sys.Rel(from, f); keep.Add(r); One(plan, f, Path.Combine(to, r)); }
            if (!mirror || keep.Count == 0) return;
            foreach (var f in Sys.Files(to)) if (!keep.Contains(Sys.Rel(to, f))) plan.Removes.Add(f);
        }

        /// <summary>"SQmlLife (1).cpp" is the browser's name for a second download of SQmlLife.cpp.</summary>
        public static string CleanName(string file) { return Regex.Replace(Path.GetFileName(file), @"\s*\(\d+\)(?=\.[^.]+$|\.(Build|Target)\.cs$)", "", RegexOptions.IgnoreCase); }

        static List<string> Places(Project p, string name)
        {
            return new[] { "Source", "Plugins", "Config" }.SelectMany(d => Sys.Files(Path.Combine(p.Dir, d)))
                .Where(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        public static bool Known(Project p, string file) { return Places(p, CleanName(file)).Count == 1; }

        static Plan Loose(string[] files, Project p)
        {
            var plan = new Plan { What = files.Length == 1 ? CleanName(files[0]) : files.Length + " files" };
            foreach (var g in files.GroupBy(CleanName, StringComparer.OrdinalIgnoreCase))
            {
                string from = g.OrderByDescending(File.GetLastWriteTimeUtc).First(), name = g.Key;
                bool code = Sys.IsCode(name);
                if (!code && !name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) throw new Oops(name + " isn't a code file. Add pictures, sounds and models inside Unreal with its Import button.");
                var at = Places(p, name);
                if (at.Count > 1) throw new Oops("Your project has " + at.Count + " files named " + name + ", so Pit Crew can't tell which one to replace. Drop the whole folder or zip instead.");
                string to;
                if (at.Count == 1) to = at[0];
                else if (!code) throw new Oops("Your project has no " + name + " to replace.");
                else
                {
                    string stem = Path.GetFileNameWithoutExtension(name);
                    string twin = Sys.Files(Path.Combine(p.Dir, "Source")).FirstOrDefault(f => Sys.IsCode(f) && Path.GetFileNameWithoutExtension(f).Equals(stem, StringComparison.OrdinalIgnoreCase));
                    string mod = Sys.Files(Path.Combine(p.Dir, "Source")).Where(f => f.EndsWith(".Build.cs", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(f => Path.GetFileName(f).StartsWith(p.Name + ".", StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
                    if (twin == null && mod == null) throw new Oops("This project has no code folder to put " + name + " in.");
                    to = Path.Combine(Path.GetDirectoryName(twin ?? mod), name);
                }
                if (Path.GetFullPath(from).Equals(Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) continue;
                One(plan, from, to);
            }
            return plan;
        }

        // ---- doing it, with a way back

        public static string Store(Project p)
        {
            using (var h = SHA1.Create()) return Path.Combine(Sys.Home, "Backups", p.Name + "-" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(p.Dir.ToLowerInvariant()))).Replace("-", "").Substring(0, 6));
        }
        public static string LastBackup(Project p) { return Backups(p).FirstOrDefault(); }

        /// <summary>Every update that can still be taken back, newest first.</summary>
        public static string[] Backups(Project p)
        {
            string s = Store(p);
            return Directory.Exists(s) ? Directory.GetDirectories(s).Where(d => File.Exists(Path.Combine(d, "list.txt"))).OrderByDescending(d => d, StringComparer.Ordinal).ToArray() : new string[0];
        }

        /// <summary>"12/27 6:04 PM  Game.zip (3 files)"</summary>
        public static string Describe(string backup)
        {
            var l = File.ReadAllLines(Path.Combine(backup, "list.txt")); DateTime t;
            string when = DateTime.TryParseExact(Path.GetFileName(backup), "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("g") : Path.GetFileName(backup);
            int n = l.Count(x => x.StartsWith("old\t") || x.StartsWith("new\t"));
            return when + "  " + l.Where(x => x.StartsWith("what\t")).Select(x => x.Substring(5)).FirstOrDefault() + " (" + n + (n == 1 ? " file)" : " files)");
        }

        public static void Apply(Plan plan, Project p)
        {
            string b = Path.Combine(Store(p), DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")), old = Path.Combine(b, "files");
            Directory.CreateDirectory(old);
            var list = new List<string> { "what\t" + plan.What };
            foreach (var f in plan.Copies.Where(c => c.Replaces).Select(c => c.To).Concat(plan.Removes))
            {
                string r = Sys.Rel(p.Dir, f), to = Path.Combine(old, r);
                Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to, true); list.Add("old\t" + r);
            }
            foreach (var c in plan.Copies.Where(c => !c.Replaces)) list.Add("new\t" + Sys.Rel(p.Dir, c.To));
            File.WriteAllLines(Path.Combine(b, "list.txt"), list.ToArray());
            try
            {
                foreach (var c in plan.Copies) Put(c.From, c.To);
                foreach (var f in plan.Removes) Drop(f);
            }
            catch (Exception e)
            {
                Restore(b, p);
                throw new Oops("Some files couldn't be replaced, so your project was put back as it was.\n\n" + e.Message);
            }
            foreach (var d in Directory.GetDirectories(Store(p)).OrderByDescending(d => d, StringComparer.Ordinal).Skip(10)) try { Directory.Delete(d, true); } catch (Exception) { }
        }

        static void Put(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
            File.Copy(from, to, true);
            File.SetAttributes(to, FileAttributes.Normal);
            File.SetLastWriteTimeUtc(to, DateTime.UtcNow);   // zips keep old dates, and Unreal would think nothing changed
        }
        static void Drop(string f) { if (File.Exists(f)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } }

        public static string Restore(string backup, Project p)
        {
            string what = "";
            foreach (var l in File.ReadAllLines(Path.Combine(backup, "list.txt")))
            {
                int i = l.IndexOf('\t'); string k = l.Substring(0, i), v = l.Substring(i + 1);
                if (k == "what") what = v;
                else if (k == "old") { string s = Path.Combine(backup, "files", v), t = Path.Combine(p.Dir, v); if (!File.Exists(t) || !Sys.SameFile(s, t)) Put(s, t); }
                else if (k == "new") Drop(Path.Combine(p.Dir, v));
            }
            Directory.Delete(backup, true);
            return what;
        }

        // ---- watched folders

        static readonly Regex Marked = new Regex(@" compiled( \d+)?$", RegexOptions.IgnoreCase);
        static readonly Dictionary<string, bool> zips = new Dictionary<string, bool>();
        static Dictionary<string, string> lastLook = new Dictionary<string, string>();

        public static bool Inside(string dir, string path)
        {
            string d = Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return (Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).StartsWith(d, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Is this zip, unpacked copy or code file meant for this project? Nothing is unpacked to find out.</summary>
        public static bool ForProject(string path, Project p)
        {
            try
            {
                bool dir = Directory.Exists(path);
                if (Marked.IsMatch(dir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path)) || Inside(p.Dir, path) || Inside(path, p.Dir)) return false;
                string up = p.Name + ".uproject";
                if (dir) return File.Exists(Path.Combine(path, up)) || Directory.GetDirectories(path).Any(d => File.Exists(Path.Combine(d, up)) && !Inside(d, p.Dir));
                if (!Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase)) return Sys.IsCode(path) && Known(p, path);
                var i = new FileInfo(path); string key = path + "|" + i.Length + "|" + i.LastWriteTimeUtc.Ticks + "|" + up; bool yes;
                if (zips.TryGetValue(key, out yes)) return yes;
                using (var z = ZipFile.OpenRead(path)) yes = z.Entries.Any(e => e.FullName.Replace('\\', '/').Split('/').Last().Equals(up, StringComparison.OrdinalIgnoreCase));
                return zips[key] = yes;
            }
            catch (Exception) { return false; }      // still downloading, or not readable
        }

        public class Find { public string Path; public DateTime When; }

        /// <summary>The newest update in the watched folders. It has to look the same twice in a row, so half-copied files are left alone.</summary>
        public static Find Newest(Project p, IEnumerable<string> folders, Func<string, DateTime> since, ICollection<string> skip)
        {
            var hits = new List<Find>();
            foreach (var folder in folders.Where(Directory.Exists))
                try
                {
                    DateTime from = since(folder);
                    foreach (var i in new DirectoryInfo(folder).GetFileSystemInfos())
                    {
                        bool dir = (i.Attributes & FileAttributes.Directory) != 0;
                        if (!dir && !i.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) && !Sys.IsCode(i.Name)) continue;
                        // folders keep changing whenever someone works in them, so go by when they were made
                        DateTime t = dir || i.CreationTimeUtc > i.LastWriteTimeUtc ? i.CreationTimeUtc : i.LastWriteTimeUtc;
                        if (t > from && !skip.Contains(i.FullName, StringComparer.OrdinalIgnoreCase) && ForProject(i.FullName, p)) hits.Add(new Find { Path = i.FullName, When = t });
                    }
                }
                catch (Exception) { }                // a folder that can't be read shouldn't stop the others
            var look = new Dictionary<string, string>(); Find best = null;
            foreach (var h in hits.OrderByDescending(x => x.When))
            {
                string size; try { size = Directory.Exists(h.Path) ? Sys.Files(h.Path).Sum(f => new FileInfo(f).Length + 1).ToString() : new FileInfo(h.Path).Length.ToString(); } catch (Exception) { continue; }
                look[h.Path] = size; string was;
                if (best == null) { if (!lastLook.TryGetValue(h.Path, out was) || was != size) break; best = h; break; }
            }
            lastLook = look; return best;
        }

    }
}
