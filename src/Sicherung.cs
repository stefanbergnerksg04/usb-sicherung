using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace UsbSicherung
{
    public class SicherungsErgebnis
    {
        public int Geprueft;
        public int Kopiert;
        public int Archiviert;
        public int Fehler;
        public long Bytes;
        public bool Abgebrochen;
        public bool Erfolgreich;
        public string Meldung = "";
    }

    /// <summary>
    /// Sicherung nach dem Prinzip "Spiegel + Archiv":
    ///   X:\USB-Sicherung\PC-NAME\Aktuell\...   aktueller Stand der Quellordner
    ///   X:\USB-Sicherung\PC-NAME\Archiv\JJJJ-MM-TT_HHMMSS\...   alte Fassungen geänderter/gelöschter Dateien
    /// Kopiert werden nur neue oder geänderte Dateien (Größe oder Änderungszeit anders).
    /// </summary>
    public class Sicherung
    {
        private const string TempEndung = ".usbsicherung-tmp";
        private static readonly string[] Ausgelassen = { "$RECYCLE.BIN", "System Volume Information" };

        private readonly Einstellungen einst;
        private readonly string zielWurzel;
        private readonly Action<string> status;
        private readonly Func<bool> abbrechen;

        private string archivOrdner;
        private SicherungsErgebnis erg;
        private Stopwatch statusUhr = new Stopwatch();

        public Sicherung(Einstellungen einst, string zielWurzel, Action<string> status, Func<bool> abbrechen)
        {
            this.einst = einst;
            this.zielWurzel = zielWurzel;
            this.status = status ?? (s => { });
            this.abbrechen = abbrechen ?? (() => false);
        }

        public SicherungsErgebnis Ausfuehren(string ausloeser)
        {
            erg = new SicherungsErgebnis();
            var uhr = Stopwatch.StartNew();
            statusUhr.Start();

            string basis = Path.Combine(Path.Combine(zielWurzel, Zielplatte.Hauptordner), Environment.MachineName);
            string aktuell = Path.Combine(basis, "Aktuell");
            string stempel = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            archivOrdner = Path.Combine(Path.Combine(basis, "Archiv"), stempel);

            Protokoll.Info("Sicherung gestartet (" + ausloeser + ") nach " + zielWurzel);

            try
            {
                Directory.CreateDirectory(aktuell);
                foreach (string quelle in einst.Quellordner)
                {
                    if (abbrechen()) { erg.Abgebrochen = true; break; }
                    string q;
                    try { q = Path.GetFullPath(quelle).TrimEnd('\\'); }
                    catch { Fehler("Ungültiger Ordnername: " + quelle); continue; }

                    if (!Directory.Exists(q))
                    {
                        // Fehlt ein Quellordner, wird bewusst nichts archiviert.
                        Fehler("Quellordner nicht gefunden, übersprungen: " + q);
                        continue;
                    }
                    string ziel = Path.Combine(aktuell, ZielName(q));
                    Status("Sichere " + q);
                    Spiegeln(new DirectoryInfo(q), ziel, ZielName(q));
                }

                if (!erg.Abgebrochen) ArchivAufraeumen(Path.Combine(basis, "Archiv"));
            }
            catch (IOException ex)
            {
                if (IstPlatteVoll(ex)) erg.Meldung = "Die Ziel-Festplatte ist voll.";
                else erg.Meldung = "Fehler: " + ex.Message;
                Protokoll.Fehler(erg.Meldung);
                erg.Fehler++;
                erg.Abgebrochen = true;
            }
            catch (Exception ex)
            {
                erg.Meldung = "Fehler: " + ex.Message;
                Protokoll.Fehler(erg.Meldung);
                erg.Fehler++;
                erg.Abgebrochen = true;
            }

            uhr.Stop();
            erg.Erfolgreich = !erg.Abgebrochen && erg.Fehler == 0;
            string zusammenfassung = erg.Geprueft + " Dateien geprüft, " + erg.Kopiert + " kopiert ("
                                     + Zielplatte.Groesse(erg.Bytes) + "), " + erg.Archiviert + " ins Archiv, "
                                     + erg.Fehler + " Fehler, Dauer " + Dauer(uhr.Elapsed);
            if (erg.Abgebrochen && erg.Meldung == "") erg.Meldung = "Sicherung abgebrochen.";
            if (erg.Meldung == "")
                erg.Meldung = erg.Erfolgreich ? "Sicherung erfolgreich." : "Sicherung mit Fehlern beendet.";
            erg.Meldung += " " + zusammenfassung;

            if (erg.Erfolgreich) Protokoll.Info("Sicherung beendet: " + zusammenfassung);
            else Protokoll.Warnung("Sicherung beendet: " + erg.Meldung);

            Protokoll.AufPlatteSchreiben(Path.Combine(basis, "protokoll.txt"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  (" + ausloeser + ")  " + erg.Meldung + Environment.NewLine);

            einst.LetzteSicherung = DateTime.Now;
            einst.LetzteSicherungErfolgreich = erg.Erfolgreich;
            if (erg.Erfolgreich) einst.LetzteErfolgreicheSicherung = DateTime.Now;
            return erg;
        }

        /// <summary>C:\Users\Stefan\Dokumente  ->  C\Users\Stefan\Dokumente ;  \\server\freigabe -> UNC\server\freigabe</summary>
        public static string ZielName(string quelle)
        {
            if (quelle.StartsWith(@"\\")) return "UNC\\" + quelle.Substring(2);
            if (quelle.Length >= 2 && quelle[1] == ':')
            {
                string rest = quelle.Substring(2).TrimStart('\\');
                return rest.Length == 0 ? quelle.Substring(0, 1) : quelle.Substring(0, 1) + "\\" + rest;
            }
            return quelle.TrimStart('\\');
        }

        private void Spiegeln(DirectoryInfo quelle, string ziel, string relativ)
        {
            if (abbrechen()) { erg.Abgebrochen = true; return; }

            if (File.Exists(ziel)) InsArchiv(ziel, relativ, false);
            Directory.CreateDirectory(ziel);

            // --- Dateien ---
            FileInfo[] dateien;
            DirectoryInfo[] ordner;
            try
            {
                dateien = quelle.GetFiles();
                ordner = quelle.GetDirectories();
            }
            catch (Exception ex)
            {
                Fehler("Ordner nicht lesbar: " + quelle.FullName + " (" + ex.Message + ")");
                return;
            }

            var vorhanden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in dateien)
            {
                if (abbrechen()) { erg.Abgebrochen = true; return; }
                vorhanden.Add(f.Name);
                erg.Geprueft++;
                string zielDatei = Path.Combine(ziel, f.Name);
                try
                {
                    if (Directory.Exists(zielDatei)) InsArchiv(zielDatei, Path.Combine(relativ, f.Name), true);
                    var z = new FileInfo(zielDatei);
                    if (z.Exists && z.Length == f.Length &&
                        Math.Abs((z.LastWriteTimeUtc - f.LastWriteTimeUtc).TotalSeconds) <= 2)
                        continue; // unverändert (2 s Toleranz wegen FAT/exFAT)

                    Status("Kopiere " + f.FullName);
                    string tmp = zielDatei + TempEndung;
                    if (File.Exists(tmp)) LoeschenErzwingen(tmp);
                    File.Copy(f.FullName, tmp, true);   // erst unter Hilfsnamen, damit nie eine halbe Datei liegen bleibt
                    if (z.Exists) InsArchiv(zielDatei, Path.Combine(relativ, f.Name), false);
                    File.Move(tmp, zielDatei);
                    erg.Kopiert++;
                    erg.Bytes += f.Length;
                }
                catch (IOException ex)
                {
                    if (IstPlatteVoll(ex)) throw;
                    Fehler("Datei nicht gesichert: " + f.FullName + " (" + ex.Message + ")");
                }
                catch (Exception ex)
                {
                    Fehler("Datei nicht gesichert: " + f.FullName + " (" + ex.Message + ")");
                }
            }

            // --- Unterordner ---
            var vorhandeneOrdner = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in ordner)
            {
                if (abbrechen()) { erg.Abgebrochen = true; return; }
                if (Array.IndexOf(Ausgelassen, o.Name) >= 0) continue;
                // Verknüpfungen/Abzweigungen (z. B. "Eigene Musik") nicht verfolgen, sonst drohen Schleifen.
                if ((o.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                vorhandeneOrdner.Add(o.Name);
                Spiegeln(o, Path.Combine(ziel, o.Name), Path.Combine(relativ, o.Name));
            }
            if (erg.Abgebrochen) return;

            // --- In der Quelle gelöschte Dateien/Ordner ins Archiv ---
            try
            {
                var zielOrdner = new DirectoryInfo(ziel);
                foreach (var f in zielOrdner.GetFiles())
                {
                    if (f.Name.EndsWith(TempEndung, StringComparison.OrdinalIgnoreCase)) { LoeschenErzwingen(f.FullName); continue; }
                    if (!vorhanden.Contains(f.Name)) InsArchiv(f.FullName, Path.Combine(relativ, f.Name), false);
                }
                foreach (var o in zielOrdner.GetDirectories())
                {
                    if (!vorhandeneOrdner.Contains(o.Name)) InsArchiv(o.FullName, Path.Combine(relativ, o.Name), true);
                }
            }
            catch (IOException ex)
            {
                if (IstPlatteVoll(ex)) throw;
                Fehler("Aufräumen fehlgeschlagen in " + ziel + " (" + ex.Message + ")");
            }
            catch (Exception ex)
            {
                Fehler("Aufräumen fehlgeschlagen in " + ziel + " (" + ex.Message + ")");
            }
        }

        /// <summary>Verschiebt eine Datei oder einen Ordner aus "Aktuell" ins heutige Archiv.</summary>
        private void InsArchiv(string pfad, string relativ, bool istOrdner)
        {
            string ziel = Path.Combine(archivOrdner, relativ);
            Directory.CreateDirectory(Path.GetDirectoryName(ziel));
            if (File.Exists(ziel) || Directory.Exists(ziel))
                ziel = ziel + "_" + DateTime.Now.ToString("HHmmssfff");
            if (istOrdner)
            {
                Directory.Move(pfad, ziel);
                erg.Archiviert += ZaehleDateien(ziel);
            }
            else
            {
                File.Move(pfad, ziel);
                erg.Archiviert++;
            }
        }

        private static int ZaehleDateien(string ordner)
        {
            try { return Directory.GetFiles(ordner, "*", SearchOption.AllDirectories).Length; }
            catch { return 0; }
        }

        /// <summary>Löscht Archiv-Ordner, die älter als die eingestellte Anzahl Tage sind.</summary>
        private void ArchivAufraeumen(string archiv)
        {
            if (!Directory.Exists(archiv)) return;
            DateTime grenze = DateTime.Now.AddDays(-einst.ArchivTage);
            foreach (var o in new DirectoryInfo(archiv).GetDirectories())
            {
                DateTime datum;
                if (!DateTime.TryParseExact(o.Name, "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out datum)) continue;
                if (datum >= grenze) continue;
                try
                {
                    Status("Entferne altes Archiv " + o.Name);
                    OrdnerLoeschenErzwingen(o);
                    Protokoll.Info("Altes Archiv entfernt: " + o.Name);
                }
                catch (Exception ex)
                {
                    Fehler("Altes Archiv nicht entfernt: " + o.Name + " (" + ex.Message + ")");
                }
            }
        }

        private static void OrdnerLoeschenErzwingen(DirectoryInfo o)
        {
            foreach (var f in o.GetFiles("*", SearchOption.AllDirectories))
                f.Attributes = FileAttributes.Normal;
            o.Delete(true);
        }

        private static void LoeschenErzwingen(string datei)
        {
            File.SetAttributes(datei, FileAttributes.Normal);
            File.Delete(datei);
        }

        private static bool IstPlatteVoll(IOException ex)
        {
            int code = System.Runtime.InteropServices.Marshal.GetHRForException(ex) & 0xFFFF;
            return code == 112 || code == 39; // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL
        }

        private void Fehler(string text)
        {
            erg.Fehler++;
            Protokoll.Fehler(text);
        }

        private void Status(string text)
        {
            if (statusUhr.ElapsedMilliseconds < 150) return;
            statusUhr.Restart();
            status(text);
        }

        private static string Dauer(TimeSpan t)
        {
            if (t.TotalMinutes >= 1) return ((int)t.TotalMinutes) + " min " + t.Seconds + " s";
            return t.TotalSeconds.ToString("0.0") + " s";
        }
    }
}
