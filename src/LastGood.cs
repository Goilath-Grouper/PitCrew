// A copy of the code as it was the last time it compiled, so a broken update can be put back.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PitCrew
{
    static class LastGood
    {
        public static string Dir(Project p, string kind = "Good") { return Path.Combine(Sys.Home, kind, Path.GetFileName(Intake.Store(p))); }

        /// <summary>The project file, its code and settings, and the same of its plugins. Game content is too big to copy and isn't touched.</summary>
        static IEnumerable<string> Files(string root)
        {
            foreach (var u in Directory.Exists(root) ? Directory.GetFiles(root, "*.uproject") : new string[0]) yield return u;
            var parts = new List<string> { Path.Combine(root, "Source"), Path.Combine(root, "Config") };
            var plugins = Path.Combine(root, "Plugins");
            if (Directory.Exists(plugins))
                foreach (var u in Directory.GetFiles(plugins, "*.uplugin", SearchOption.AllDirectories))
                {
                    yield return u;
                    parts.Add(Path.Combine(Path.GetDirectoryName(u), "Source")); parts.Add(Path.Combine(Path.GetDirectoryName(u), "Config"));
                }
            foreach (var d in parts) if (Directory.Exists(d)) foreach (var f in Sys.Files(d)) yield return f;
        }

        public static bool Has(Project p) { return Directory.Exists(Dir(p)); }

        public static void Save(Project p, string kind = "Good")
        {
            string to = Dir(p, kind), tmp = to + ".new";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            foreach (var f in Files(p.Dir).ToArray()) { string at = Path.Combine(tmp, Sys.Rel(p.Dir, f)); Directory.CreateDirectory(Path.GetDirectoryName(at)); File.Copy(f, at, true); }
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.Move(tmp, to);
        }

        /// <summary>What it takes to get back there. It goes through the usual apply, so it is backed up and can be undone.</summary>
        public static Plan Back(Project p)
        {
            var plan = new Plan { What = "Back to the last working version" };
            string good = Dir(p); var saved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Files(good).ToArray())
            {
                string rel = Sys.Rel(good, f), to = Path.Combine(p.Dir, rel); saved.Add(rel);
                if (!File.Exists(to)) plan.Copies.Add(new Copy { From = f, To = to });
                else if (!Sys.SameFile(f, to)) plan.Copies.Add(new Copy { From = f, To = to, Replaces = true });
            }
            plan.Removes.AddRange(Files(p.Dir).Where(f => !saved.Contains(Sys.Rel(p.Dir, f))).ToArray());
            return plan;
        }
    }
}
