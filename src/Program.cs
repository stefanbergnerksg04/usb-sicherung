using System;
using System.Threading;
using System.Windows.Forms;

namespace UsbSicherung
{
    /// <summary>
    /// Start der App.
    ///   USB-Sicherung.exe                  Fenster öffnen
    ///   USB-Sicherung.exe /autostart       beim Anmelden (Infobereich, ggf. Sicherung beim Hochfahren)
    ///   USB-Sicherung.exe /sichern         ohne Fenster sichern und beenden (Rückgabewert: 0 ok, 1 Fehler, 2 Platte fehlt, 3 nichts eingerichtet)
    ///   USB-Sicherung.exe /einrichten E:   Laufwerk E: als Ziel einrichten
    ///   /konfig "Ordner"                   anderen Ordner für Einstellungen und Protokoll nutzen (zum Testen)
    ///   /testmodus                         fährt den PC nie wirklich herunter und installiert keine Updates (zum Testen)
    ///   /updatequelle "Adresse"            andere Adresse für die Versionsprüfung (zum Testen)
    /// </summary>
    internal static class Program
    {
        public static bool Testmodus;
        public static int ZeigenNachricht;

        [STAThread]
        private static int Main(string[] args)
        {
            bool autostart = false, sichern = false;
            string einrichten = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "/autostart") autostart = true;
                else if (a == "/sichern") sichern = true;
                else if (a == "/testmodus") Testmodus = true;
                else if (a == "/konfig" && i + 1 < args.Length) Einstellungen.KonfigOrdner = args[++i];
                else if (a == "/einrichten" && i + 1 < args.Length) einrichten = args[++i];
                else if (a == "/updatequelle" && i + 1 < args.Length) Aktualisierung.AbfrageAdresse = args[++i];
            }

            if (einrichten != null) return Einrichten(einrichten);
            if (sichern) return OhneFensterSichern();

            ZeigenNachricht = Native.RegisterWindowMessage("USB-Sicherung-Fenster-zeigen");
            bool neu;
            string mutexName = "Local\\USB-Sicherung-" + Einstellungen.KonfigOrdner.GetHashCode().ToString("X");
            using (var mutex = new Mutex(true, mutexName, out neu))
            {
                if (!neu)
                {
                    // Läuft schon: vorhandenes Fenster nach vorne holen.
                    if (!autostart) Native.PostMessage(Native.HWND_BROADCAST, ZeigenNachricht, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                var einst = Einstellungen.Laden();
                if (autostart && !einst.IrgendeinAutomatik) return 0; // nichts Automatisches eingestellt

                // Möglichst früh vom Herunterfahren erfahren.
                Native.SetProcessShutdownParameters(0x3FF, 0);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Hauptfenster(einst, autostart));
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        private static int Einrichten(string laufwerk)
        {
            string wurzel = laufwerk.TrimEnd('\\');
            if (wurzel.Length == 1) wurzel += ":";
            wurzel += "\\";
            try
            {
                var einst = Einstellungen.Laden();
                string name;
                einst.ZielKennung = Zielplatte.Einrichten(wurzel, out name);
                einst.ZielName = name;
                einst.Speichern();
                Protokoll.Info("Ziel-Festplatte eingerichtet: " + name + " (" + wurzel + ")");
                return 0;
            }
            catch (Exception ex)
            {
                Protokoll.Fehler("Einrichten fehlgeschlagen: " + ex.Message);
                return 1;
            }
        }

        private static int OhneFensterSichern()
        {
            var einst = Einstellungen.Laden();
            if (einst.Quellordner.Count == 0 || string.IsNullOrEmpty(einst.ZielKennung))
            {
                Protokoll.Warnung("Sicherung nicht möglich: keine Ordner oder keine Ziel-Festplatte eingerichtet.");
                return 3;
            }
            string ziel = Zielplatte.Finden(einst.ZielKennung);
            if (ziel == null)
            {
                Protokoll.Warnung("Ziel-Festplatte \"" + einst.ZielName + "\" nicht gefunden – Sicherung ausgelassen.");
                return 2;
            }
            var erg = new Sicherung(einst, ziel, null, null).Ausfuehren("Befehlszeile");
            try { einst.Speichern(); } catch { }
            return erg.Erfolgreich ? 0 : 1;
        }
    }
}
