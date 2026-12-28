// Two short tunes: up for a compile that worked, down for one that didn't.
using System;
using System.IO;
using System.Media;
using System.Text;

namespace PitCrew
{
    static class Sound
    {
        public static byte[] Wave(params int[] notes)
        {
            const int rate = 22050; int each = rate * 16 / 100, total = each * notes.Length;
            var m = new MemoryStream(); var w = new BinaryWriter(m);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + total * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(total * 2);
            foreach (var hz in notes)
                for (int i = 0; i < each; i++)
                {
                    double fade = Math.Min(1, Math.Min(i, each - i) / 300.0);        // no clicks between notes
                    w.Write((short)(Math.Sin(2 * Math.PI * hz * i / rate) * 7000 * fade));
                }
            return m.ToArray();
        }

        public static void Play(bool worked)
        {
            try { new SoundPlayer(new MemoryStream(worked ? Wave(523, 659, 784, 1047) : Wave(392, 311, 196))).Play(); }
            catch (Exception) { }          // no sound card is no reason to stop
        }
    }
}
