using System;
using System.IO;
using System.Text;

namespace UsbSicherung
{
    /// <summary>Schreibt das Protokoll (protokoll.txt im Konfigurationsordner).</summary>
    public static class Protokoll
    {
        private static readonly object sperre = new object();
        private const long MaxGroesse = 2 * 1024 * 1024;

        public static string Datei
        {
            get { return Path.Combine(Einstellungen.KonfigOrdner, "protokoll.txt"); }
        }

        public static void Info(string text) { Schreiben("INFO   ", text); }
        public static void Warnung(string text) { Schreiben("WARNUNG", text); }
        public static void Fehler(string text) { Schreiben("FEHLER ", text); }

        private static void Schreiben(string art, string text)
        {
            string zeile = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + art + "  " + text + Environment.NewLine;
            lock (sperre)
            {
                try
                {
                    Directory.CreateDirectory(Einstellungen.KonfigOrdner);
                    Kuerzen();
                    File.AppendAllText(Datei, zeile, Encoding.UTF8);
                }
                catch
                {
                    // Protokoll darf nie die Sicherung stoppen.
                }
            }
        }

        /// <summary>Hält das Protokoll klein: ist es zu groß, bleibt nur die zweite Hälfte.</summary>
        private static void Kuerzen()
        {
            var fi = new FileInfo(Datei);
            if (!fi.Exists || fi.Length < MaxGroesse) return;
            string[] zeilen = File.ReadAllLines(Datei, Encoding.UTF8);
            int ab = zeilen.Length / 2;
            var rest = new string[zeilen.Length - ab];
            Array.Copy(zeilen, ab, rest, 0, rest.Length);
            File.WriteAllLines(Datei, rest, Encoding.UTF8);
        }

        /// <summary>Hängt Zeilen zusätzlich an eine Protokolldatei auf der Ziel-Festplatte an.</summary>
        public static void AufPlatteSchreiben(string datei, string text)
        {
            try
            {
                File.AppendAllText(datei, text, Encoding.UTF8);
            }
            catch
            {
            }
        }
    }
}
