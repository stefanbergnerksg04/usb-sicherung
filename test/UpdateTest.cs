using System;
using System.IO;

namespace UsbSicherung
{
    /// <summary>Test ohne Fenster für die Versionsprüfung. Aufruf: UpdateTest.exe "Arbeitsordner"</summary>
    internal static class UpdateTest
    {
        private static int fehler;

        private static void Pruefe(bool ok, string text)
        {
            Console.WriteLine((ok ? "  OK      " : "  FEHLER  ") + text);
            if (!ok) fehler++;
        }

        private static string Json(string tag, string msiAdresse)
        {
            return "{\"tag_name\":\"" + tag + "\",\"html_url\":\"https://example.invalid/seite\",\"body\":\"Neue Funktionen\"," +
                   "\"assets\":[{\"name\":\"USB-Sicherung.exe\",\"browser_download_url\":\"x\"}," +
                   "{\"name\":\"USB-Sicherung.msi\",\"browser_download_url\":\"" + msiAdresse + "\"}]}";
        }

        private static int Main(string[] args)
        {
            string ordner = args[0];
            Directory.CreateDirectory(ordner);
            Console.WriteLine("Eigene Version: " + Aktualisierung.AktuelleVersionText);

            // 1) Auswerten und Vergleichen
            var info = Aktualisierung.Auswerten(Json("v1.2.0", "https://example.invalid/a.msi"));
            Pruefe(info != null && info.VersionText == "1.2.0", "Versionsnummer aus \"v1.2.0\" gelesen");
            Pruefe(info != null && info.MsiAdresse == "https://example.invalid/a.msi", "MSI-Datei unter den Anhängen gefunden");
            Pruefe(info != null && info.Version > Aktualisierung.AktuelleVersion, "1.2.0 gilt als neuer");
            var gleich = Aktualisierung.Auswerten(Json("v" + Aktualisierung.AktuelleVersionText, "x"));
            Pruefe(gleich != null && !(gleich.Version > Aktualisierung.AktuelleVersion), "Gleiche Version gilt nicht als neuer");
            var alt = Aktualisierung.Auswerten(Json("v1.0.0", "x"));
            Pruefe(alt != null && alt.Version < Aktualisierung.AktuelleVersion, "1.0.0 gilt als älter");
            Pruefe(Aktualisierung.Auswerten("{\"tag_name\":\"Test\"}") == null, "Unsinnige Versionsnummer wird ignoriert");

            // 2) Abfrage + Download über Dateien
            string msi = Path.Combine(ordner, "neu.msi");
            File.WriteAllText(msi, "Test-MSI");
            string jsonDatei = Path.Combine(ordner, "latest.json");
            File.WriteAllText(jsonDatei, Json("v9.9.9", new Uri(msi).AbsoluteUri));
            Aktualisierung.AbfrageAdresse = new Uri(jsonDatei).AbsoluteUri;
            var neu = Aktualisierung.SucheNeuere();
            Pruefe(neu != null && neu.VersionText == "9.9.9", "Abfrage meldet neuere Version 9.9.9");
            int letzterProzent = -1;
            string geladen = Aktualisierung.MsiHerunterladen(neu, (s, e) => letzterProzent = e.ProgressPercentage);
            Pruefe(File.Exists(geladen) && File.ReadAllText(geladen) == "Test-MSI", "MSI heruntergeladen nach " + geladen);
            File.Delete(geladen);
            File.WriteAllText(jsonDatei, Json("v1.0.0", "x"));
            Pruefe(Aktualisierung.SucheNeuere() == null, "Ältere Version auf dem Server: keine Meldung");

            // 3) Echte Abfrage bei GitHub
            Aktualisierung.AbfrageAdresse = "https://api.github.com/repos/" + Aktualisierung.Projekt + "/releases/latest";
            try
            {
                var echt = Aktualisierung.Abfragen();
                Console.WriteLine("  INFO    GitHub antwortet: neueste Version " + (echt == null ? "?" : echt.VersionText)
                                  + ", MSI: " + (echt == null ? "?" : echt.MsiAdresse));
            }
            catch (Exception ex)
            {
                Console.WriteLine("  INFO    GitHub-Abfrage: " + ex.Message);
            }

            Console.WriteLine(fehler == 0 ? "Alle Prüfungen bestanden." : fehler + " Prüfung(en) fehlgeschlagen.");
            return fehler == 0 ? 0 : 1;
        }
    }
}
