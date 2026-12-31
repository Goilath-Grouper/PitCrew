// Finds the browser version of a game, usually a zip that was downloaded, and tidies it so GitHub and itch.io can both take it.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace PitCrew
{
    static class WebBuild
    {
        static string Letters(string s) { return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }

        /// <summary>The folder inside the zip that holds index.html ("" for the top), or null when it isn't a web page.</summary>
        static string Root(string zip)
        {
            try
            {
                using (var z = ZipFile.OpenRead(zip))
                    return z.Entries.Select(e => e.FullName.Replace('\\', '/')).Where(n => n.Split('/').Length <= 2 && n.Split('/').Last().ToLowerInvariant() == "index.html")
                        .Select(n => n.Substring(0, n.Length - "index.html".Length)).OrderBy(n => n.Length).FirstOrDefault();
            }
            catch (IOException) { return null; }
            catch (InvalidDataException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>The newest browser version: a zip with "web" in its name, or the project's Web folder. Zips elsewhere must also carry the project's name.</summary>
        public static string Find(string dir, string name, string[] folders)
        {
            var found = new List<Tuple<string, DateTime>>();
            string folder = Itch.WebOf(dir);
            if (folder != null) found.Add(Tuple.Create(folder, File.GetLastWriteTimeUtc(Path.Combine(folder, "index.html"))));
            var own = new[] { dir, Path.Combine(dir, "Web"), Path.Combine(dir, "Saved", "Share") };
            foreach (var d in own.Concat(folders))
            {
                string[] zips; try { zips = Directory.GetFiles(d, "*.zip"); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                foreach (var f in zips)
                {
                    string n = Letters(Path.GetFileNameWithoutExtension(f));
                    if (n.Contains("web") && (own.Contains(d) || n.Contains(Letters(name))) && Root(f) != null) found.Add(Tuple.Create(f, File.GetLastWriteTimeUtc(f)));
                }
            }
            return found.OrderByDescending(x => x.Item2).Select(x => x.Item1).FirstOrDefault();
        }

        /// <summary>Makes "Name-Web.zip" in to, with index.html at the top. The original is left alone.</summary>
        public static string Pack(string source, string name, string to)
        {
            Directory.CreateDirectory(to);
            string safe = new string(name.Where(c => c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '_')).ToArray());
            string made = Path.Combine(to, (safe == "" ? "Game" : safe) + "-Web.zip");
            if (File.Exists(made)) File.Delete(made);
            if (Directory.Exists(source)) { ZipFile.CreateFromDirectory(source, made); return made; }
            string root = Root(source);
            if (root == null) throw new Oops(Path.GetFileName(source) + " has no index.html, so it isn't a browser version.");
            using (var from = ZipFile.OpenRead(source))
            using (var into = ZipFile.Open(made, ZipArchiveMode.Create))
                foreach (var e in from.Entries)
                {
                    string n = e.FullName.Replace('\\', '/');
                    if (!n.StartsWith(root, StringComparison.Ordinal) || n.EndsWith("/") || n.Substring(root.Length).Split('/').Contains("..")) continue;
                    var copy = into.CreateEntry(n.Substring(root.Length)); copy.LastWriteTime = e.LastWriteTime;
                    using (var a = e.Open()) using (var b = copy.Open()) a.CopyTo(b);
                }
            return made;
        }
    }
}
