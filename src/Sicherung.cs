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
        public bool FastVoll;
        public bool PlatzFehlt;
        public string Meldung = "";
    }

    /// <summary>Zwischenstand für die Anzeige.</summary>
    public class SicherungsStand
    {
        /// <summary>0–100, oder -1 solange noch gezählt wird.</summary>
        public int Prozent = -1;
        /// <summary>z. B. "37 % – 12,4 GB von 33,5 GB kopiert – noch etwa 14 Min."</summary>
        public string Zusammenfassung = "";
        /// <summary>Was gerade passiert, z. B. "Kopiere C:\...\foto.jpg"</summary>
        public string Aktion = "";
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
        private readonly Action<SicherungsStand> status;
        private readonly Func<bool> abbrechen;

        private string archivOrdner;
        private SicherungsErgebnis erg;
        private Stopwatch statusUhr = new Stopwatch();
        private Stopwatch gesamtUhr = new Stopwatch();

        // Für die Fortschrittsanzeige (aus der Vorab-Zählung)
        private const long DateiGewicht = 64 * 1024; // Aufwand pro Datei, umgerechnet in Bytes
        private int gesamtDateien;
        private long zuKopierenBytes;
        private long laufendeDateiBytes;              // schon kopierter Teil der aktuellen Datei
        private string letzteAktion = "";

        public Sicherung(Einstellungen einst, string zielWurzel, Action<SicherungsStand> status, Func<bool> abbrechen)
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

                // --- Vorab zählen, wie viel zu tun ist (nur Verzeichnisinfos, geht schnell)
                status(new SicherungsStand { Prozent = -1, Zusammenfassung = "Ermittle, was zu sichern ist …" });
                foreach (string quelle in einst.Quellordner)
                {
                    if (abbrechen()) break;
                    try
                    {
                        string q = Path.GetFullPath(quelle).TrimEnd('\\');
                        if (Directory.Exists(q)) Zaehlen(new DirectoryInfo(q), Path.Combine(aktuell, ZielName(q)));
                    }
                    catch { }
                }
                Protokoll.Info("Zu prüfen: " + gesamtDateien + " Dateien, davon zu kopieren: " + Zielplatte.Groesse(zuKopierenBytes));

                // --- Reicht der Platz? Sonst erst alte Archive aufräumen, dann notfalls abbrechen.
                if (!abbrechen() && !GenugPlatz())
                {
                    ArchivAufraeumen(Path.Combine(basis, "Archiv"));
                    if (!GenugPlatz())
                    {
                        erg.Meldung = "Nicht genug Platz auf der Festplatte: zu kopieren sind " + Zielplatte.Groesse(zuKopierenBytes)
                                      + ", frei sind nur " + Zielplatte.Groesse(FreierPlatz()) + ". Bitte Platz schaffen, z. B. "
                                      + "„Alte Fassungen aufbewahren“ verkürzen oder alte Archiv-Ordner löschen.";
                        Protokoll.Fehler(erg.Meldung);
                        erg.Fehler++;
                        erg.Abgebrochen = true;
                        erg.PlatzFehlt = true;
                    }
                }

                gesamtUhr.Start();
                Melden("", true);

                foreach (string quelle in einst.Quellordner)
                {
                    if (erg.Abgebrochen) break;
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
                    Melden("Sichere " + q, false);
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

            // Hinweis, wenn die Platte fast voll ist
            long gesamtPlatz, freiPlatz;
            if (Zielplatte.Kapazitaet(zielWurzel, out gesamtPlatz, out freiPlatz))
            {
                if (TestFreierPlatz >= 0) freiPlatz = TestFreierPlatz;
                einst.ZielGesamt = gesamtPlatz;
                einst.ZielFrei = freiPlatz;
                einst.ZielKapazitaetStand = DateTime.Now;
                if (freiPlatz < gesamtPlatz / 10)
                {
                    erg.FastVoll = true;
                    string hinweis = "Achtung: Die Festplatte ist fast voll, nur noch " + Zielplatte.Groesse(freiPlatz) + " frei.";
                    Protokoll.Warnung(hinweis);
                    erg.Meldung += " " + hinweis;
                }
            }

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

            // Inhalt des Zielordners: aus der Vorab-Zählung (dann wird die USB-Platte nur einmal gelesen)
            ZielInhalt zi;
            if (zielCache.TryGetValue(ziel, out zi)) zielCache.Remove(ziel);
            else zi = LeseZiel(ziel);
            if (!zi.Existiert)
            {
                if (File.Exists(ziel)) InsArchiv(ziel, relativ, false);
                Directory.CreateDirectory(ziel);
            }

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
                    if (zi.Ordner.Remove(f.Name)) InsArchiv(zielDatei, Path.Combine(relativ, f.Name), true);
                    Eintrag z;
                    bool vorhandenImZiel = zi.Dateien.TryGetValue(f.Name, out z);
                    if (vorhandenImZiel && IstUnveraendert(f, z))
                    {
                        Melden(null, false);
                        continue;
                    }

                    Melden("Kopiere " + f.FullName, false);
                    string tmp = zielDatei + TempEndung;
                    if (File.Exists(tmp)) LoeschenErzwingen(tmp);
                    // erst unter Hilfsnamen, damit nie eine halbe Datei liegen bleibt
                    if (!KopierenMitFortschritt(f.FullName, tmp))
                    {
                        if (File.Exists(tmp)) LoeschenErzwingen(tmp);
                        erg.Abgebrochen = true;
                        return;
                    }
                    if (vorhandenImZiel) InsArchiv(zielDatei, Path.Combine(relativ, f.Name), false);
                    File.Move(tmp, zielDatei);
                    erg.Kopiert++;
                    erg.Bytes += f.Length;
                    laufendeDateiBytes = 0;
                }
                catch (IOException ex)
                {
                    laufendeDateiBytes = 0;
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
                foreach (string name in zi.Dateien.Keys)
                {
                    string pfad = Path.Combine(ziel, name);
                    if (name.EndsWith(TempEndung, StringComparison.OrdinalIgnoreCase))
                    {
                        if (File.Exists(pfad)) LoeschenErzwingen(pfad);
                        continue;
                    }
                    if (!vorhanden.Contains(name)) InsArchiv(pfad, Path.Combine(relativ, name), false);
                }
                foreach (string name in zi.Ordner)
                {
                    if (!vorhandeneOrdner.Contains(name)) InsArchiv(Path.Combine(ziel, name), Path.Combine(relativ, name), true);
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
                    Melden("Entferne altes Archiv " + o.Name, true);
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

        /// <summary>Nur für Tests: tut so, als wäre so viel Platz frei (-1 = echten Wert nehmen).</summary>
        public static long TestFreierPlatz = -1;

        /// <summary>Sicherheitsabstand, damit die Platte nie randvoll wird.</summary>
        private const long Reserve = 100L * 1024 * 1024;

        private long FreierPlatz()
        {
            if (TestFreierPlatz >= 0) return TestFreierPlatz;
            long gesamt, frei;
            return Zielplatte.Kapazitaet(zielWurzel, out gesamt, out frei) ? frei : long.MaxValue;
        }

        private bool GenugPlatz()
        {
            return zuKopierenBytes + Reserve <= FreierPlatz();
        }

        /// <summary>Größe und Änderungszeit einer Datei auf der Ziel-Platte.</summary>
        private struct Eintrag
        {
            public long Laenge;
            public DateTime ZeitUtc;
        }

        /// <summary>Was in einem Zielordner liegt – einmal pro Ordner gelesen statt einzeln pro Datei.</summary>
        private class ZielInhalt
        {
            public bool Existiert;
            public Dictionary<string, Eintrag> Dateien = new Dictionary<string, Eintrag>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Ordner = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private readonly Dictionary<string, ZielInhalt> zielCache = new Dictionary<string, ZielInhalt>(StringComparer.OrdinalIgnoreCase);

        private static ZielInhalt LeseZiel(string ziel)
        {
            var zi = new ZielInhalt();
            var d = new DirectoryInfo(ziel);
            if (!d.Exists) return zi;
            zi.Existiert = true;
            foreach (var f in d.GetFiles())
                zi.Dateien[f.Name] = new Eintrag { Laenge = f.Length, ZeitUtc = f.LastWriteTimeUtc };
            foreach (var o in d.GetDirectories())
                zi.Ordner.Add(o.Name);
            return zi;
        }

        private static bool IstUnveraendert(FileInfo quelle, Eintrag ziel)
        {
            // gleiche Größe und Änderungszeit (2 s Toleranz wegen FAT/exFAT)
            return ziel.Laenge == quelle.Length &&
                   Math.Abs((ziel.ZeitUtc - quelle.LastWriteTimeUtc).TotalSeconds) <= 2;
        }

        /// <summary>Vorab-Zählung: wie viele Dateien gibt es und wie viele Bytes müssen kopiert werden?</summary>
        private void Zaehlen(DirectoryInfo quelle, string ziel)
        {
            if (abbrechen()) return;
            FileInfo[] dateien;
            DirectoryInfo[] ordner;
            try
            {
                dateien = quelle.GetFiles();
                ordner = quelle.GetDirectories();
            }
            catch { return; }

            ZielInhalt zi;
            try { zi = LeseZiel(ziel); }
            catch { zi = null; }
            if (zi != null) zielCache[ziel] = zi;

            foreach (var f in dateien)
            {
                gesamtDateien++;
                Eintrag z;
                if (zi == null || !zi.Dateien.TryGetValue(f.Name, out z) || !IstUnveraendert(f, z))
                    zuKopierenBytes += f.Length;
            }
            if (statusUhr.ElapsedMilliseconds >= 300)
            {
                statusUhr.Restart();
                status(new SicherungsStand
                {
                    Prozent = -1,
                    Zusammenfassung = "Ermittle, was zu sichern ist … " + gesamtDateien.ToString("N0") + " Dateien gefunden"
                });
            }
            foreach (var o in ordner)
            {
                if (Array.IndexOf(Ausgelassen, o.Name) >= 0) continue;
                if ((o.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                Zaehlen(o, Path.Combine(ziel, o.Name));
            }
        }

        /// <summary>Kopiert eine Datei und meldet dabei laufend den Fortschritt. false = abgebrochen.</summary>
        private bool KopierenMitFortschritt(string quelle, string ziel)
        {
            Native.CopyProgressRoutine rueckmeldung = (total, uebertragen, a, b, c, d, e, f, g) =>
            {
                laufendeDateiBytes = uebertragen;
                Melden(null, false);
                return abbrechen() ? Native.PROGRESS_CANCEL : Native.PROGRESS_CONTINUE;
            };
            int abbruch = 0;
            if (Native.CopyFileEx(quelle, ziel, rueckmeldung, IntPtr.Zero, ref abbruch, 0)) return true;

            int code = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            GC.KeepAlive(rueckmeldung);
            laufendeDateiBytes = 0;
            if (code == Native.ERROR_REQUEST_ABORTED) return false;
            throw new IOException(new System.ComponentModel.Win32Exception(code).Message, unchecked((int)0x80070000) | code);
        }

        /// <summary>Meldet den Stand an die Anzeige (höchstens alle 200 ms, außer sofort = true).</summary>
        private void Melden(string aktion, bool sofort)
        {
            if (aktion != null) letzteAktion = aktion;
            if (!sofort && statusUhr.ElapsedMilliseconds < 200) return;
            statusUhr.Restart();

            long gesamt = zuKopierenBytes + gesamtDateien * DateiGewicht;
            long kopiert = Math.Min(erg.Bytes + laufendeDateiBytes, zuKopierenBytes);
            long erledigt = kopiert + Math.Min(erg.Geprueft, gesamtDateien) * DateiGewicht;
            int prozent = gesamt > 0 ? (int)Math.Min(100, erledigt * 100 / gesamt) : 100;

            string text = prozent + " %";
            if (zuKopierenBytes > 0)
                text += " – " + Zielplatte.Groesse(kopiert) + " von " + Zielplatte.Groesse(zuKopierenBytes) + " kopiert";
            else
                text += " – " + erg.Geprueft.ToString("N0") + " von " + gesamtDateien.ToString("N0") + " Dateien geprüft";

            // Restzeit erst schätzen, wenn genug Erfahrung da ist
            double sek = gesamtUhr.Elapsed.TotalSeconds;
            if (sek >= 10 && erledigt > 0 && erledigt < gesamt)
            {
                double rest = sek * (gesamt - erledigt) / erledigt;
                text += " – noch etwa " + RestText(rest);
            }
            status(new SicherungsStand { Prozent = prozent, Zusammenfassung = text, Aktion = letzteAktion });
        }

        private static string RestText(double sekunden)
        {
            if (sekunden < 60) return "1 Min.";
            if (sekunden < 3600) return ((int)Math.Ceiling(sekunden / 60)) + " Min.";
            int std = (int)(sekunden / 3600);
            int min = (int)Math.Ceiling((sekunden - std * 3600) / 60);
            if (min == 60) { std++; min = 0; }
            return std + " Std. " + min + " Min.";
        }

        private static string Dauer(TimeSpan t)
        {
            if (t.TotalMinutes >= 1) return ((int)t.TotalMinutes) + " min " + t.Seconds + " s";
            return t.TotalSeconds.ToString("0.0") + " s";
        }
    }
}
