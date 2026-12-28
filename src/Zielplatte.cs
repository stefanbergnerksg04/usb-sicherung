using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace UsbSicherung
{
    /// <summary>
    /// Erkennt die Ziel-Festplatte unabhängig vom Laufwerksbuchstaben:
    /// Beim Einrichten wird auf der Platte die Datei \USB-Sicherung\ziel.kennung
    /// mit einer eindeutigen Kennung angelegt.
    /// </summary>
    public static class Zielplatte
    {
        public const string Hauptordner = "USB-Sicherung";
        private const string KennungsDatei = "ziel.kennung";

        public class Laufwerk
        {
            public string Wurzel;      // z. B. "E:\"
            public string Anzeige;     // z. B. "E: Backup (931 GB, 512 GB frei)"
            public bool IstSystem;
            public override string ToString() { return Anzeige; }
        }

        private static string KennungsPfad(string wurzel)
        {
            return Path.Combine(Path.Combine(wurzel, Hauptordner), KennungsDatei);
        }

        /// <summary>Alle Laufwerke, die als Ziel in Frage kommen.</summary>
        public static List<Laufwerk> MoeglicheLaufwerke()
        {
            var liste = new List<Laufwerk>();
            string system = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Removable && d.DriveType != DriveType.Fixed) continue;
                    var lw = new Laufwerk();
                    lw.Wurzel = d.RootDirectory.FullName;
                    lw.IstSystem = string.Equals(lw.Wurzel, system, StringComparison.OrdinalIgnoreCase);
                    string name = string.IsNullOrEmpty(d.VolumeLabel) ? "Ohne Namen" : d.VolumeLabel;
                    lw.Anzeige = lw.Wurzel.TrimEnd('\\') + "  " + name + "  (" + Groesse(d.TotalSize) + ", "
                                 + Groesse(d.AvailableFreeSpace) + " frei)" + (lw.IstSystem ? "  – Systemplatte" : "");
                    liste.Add(lw);
                }
                catch
                {
                }
            }
            return liste;
        }

        /// <summary>Sucht die Platte mit der Kennung. Gibt die Laufwerkswurzel zurück oder null.</summary>
        public static string Finden(string kennung)
        {
            if (string.IsNullOrEmpty(kennung)) return null;
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string datei = KennungsPfad(d.RootDirectory.FullName);
                    if (!File.Exists(datei)) continue;
                    if (string.Equals(LeseKennung(datei), kennung, StringComparison.OrdinalIgnoreCase))
                        return d.RootDirectory.FullName;
                }
                catch
                {
                }
            }
            return null;
        }

        private static string LeseKennung(string datei)
        {
            foreach (string zeile in File.ReadAllLines(datei, Encoding.UTF8))
            {
                if (zeile.StartsWith("KENNUNG=")) return zeile.Substring(8).Trim();
            }
            return null;
        }

        /// <summary>
        /// Richtet ein Laufwerk als Ziel ein. Hat es schon eine Kennung, wird sie übernommen
        /// (so bleibt eine vorhandene Sicherung nutzbar).
        /// </summary>
        public static string Einrichten(string wurzel, out string name)
        {
            string ordner = Path.Combine(wurzel, Hauptordner);
            Directory.CreateDirectory(ordner);
            string datei = KennungsPfad(wurzel);
            string kennung = File.Exists(datei) ? LeseKennung(datei) : null;
            if (string.IsNullOrEmpty(kennung))
            {
                kennung = Guid.NewGuid().ToString();
                File.WriteAllText(datei,
                    "KENNUNG=" + kennung + "\r\n" +
                    "ERSTELLT=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " auf " + Environment.MachineName + "\r\n" +
                    "Diese Datei kennzeichnet die Platte für die App USB-Sicherung. Bitte nicht löschen.\r\n",
                    Encoding.UTF8);
            }
            name = "Laufwerk " + wurzel.TrimEnd('\\');
            try
            {
                var d = new DriveInfo(wurzel);
                if (!string.IsNullOrEmpty(d.VolumeLabel)) name = d.VolumeLabel;
            }
            catch
            {
            }
            return kennung;
        }

        /// <summary>Größe und freier Platz eines Laufwerks. false, wenn es nicht lesbar ist.</summary>
        public static bool Kapazitaet(string wurzel, out long gesamt, out long frei)
        {
            gesamt = 0; frei = 0;
            try
            {
                var d = new DriveInfo(wurzel);
                if (!d.IsReady) return false;
                gesamt = d.TotalSize;
                frei = d.AvailableFreeSpace;
                return gesamt > 0;
            }
            catch
            {
                return false;
            }
        }

        public static string Groesse(long bytes)
        {
            double b = bytes;
            string[] einheiten = { "Byte", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (b >= 1024 && i < einheiten.Length - 1) { b /= 1024; i++; }
            return (i == 0 ? b.ToString("0") : b.ToString("0.#")) + " " + einheiten[i];
        }
    }
}
