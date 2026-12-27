// The record of what Pit Crew did, kept in Documents so it can be handed to Claude when something goes wrong.
using System;
using System.IO;
using System.Text;

namespace PitCrew
{
    static class Log
    {
        public static string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Give to Claude.txt");
        public static bool On = true;
        internal static long Limit = 4000000;
        static readonly object gate = new object();

        /// <summary>Adds lines with the time on the first. Never gets in the app's way: if it can't be written, it isn't.</summary>
        public static void Write(string text)
        {
            if (!On) return;
            lock (gate)
            {
                try
                {
                    // keep the newer half once it gets big, so it stays small enough to send
                    var i = new FileInfo(File);
                    if (i.Exists && i.Length > Limit)
                    {
                        var all = System.IO.File.ReadAllText(File); int cut = all.IndexOf('\n', all.Length / 2);
                        System.IO.File.WriteAllText(File, "(older entries removed)\r\n" + all.Substring(cut + 1), Encoding.UTF8);
                    }
                    System.IO.File.AppendAllText(File, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text.TrimEnd().Replace("\r\n", "\n").Replace("\n", "\r\n    ") + "\r\n", Encoding.UTF8);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
            }
        }
    }
}
