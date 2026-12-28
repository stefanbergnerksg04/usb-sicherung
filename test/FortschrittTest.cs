using System;
using System.IO;
using System.Collections.Generic;

namespace UsbSicherung
{
    /// <summary>
    /// Test ohne Fenster: prüft Prozentanzeige und Abbrechen mitten in einer großen Datei.
    /// Aufruf: FortschrittTest.exe "Konfigordner" "Zielwurzel" [abbrechenBeiProzent] [vorgetäuschterFreierPlatzInBytes]
    ///         (-1 = nicht abbrechen bzw. echten freien Platz nehmen)
    /// </summary>
    internal static class FortschrittTest
    {
        private static int Main(string[] args)
        {
            Einstellungen.KonfigOrdner = args[0];
            var einst = Einstellungen.Laden();
            long abbruchNach = args.Length > 2 ? long.Parse(args[2]) : -1;
            if (args.Length > 3) Sicherung.TestFreierPlatz = long.Parse(args[3]);
            var staende = new List<SicherungsStand>();
            SicherungsStand letzter = null;
            Sicherung s = null;
            s = new Sicherung(einst, args[1],
                st => { staende.Add(st); letzter = st; Console.WriteLine(st.Prozent.ToString().PadLeft(4) + "  " + st.Zusammenfassung); },
                () => abbruchNach >= 0 && letzter != null && letzter.Prozent >= abbruchNach);
            var erg = s.Ausfuehren("Fortschrittstest");
            Console.WriteLine("ERGEBNIS: " + erg.Meldung);

            // Prüfungen
            int vorher = -1; bool steigend = true, zwischenwerte = false;
            foreach (var st in staende)
            {
                if (st.Prozent < 0) continue;
                if (st.Prozent < vorher) steigend = false;
                if (st.Prozent > 0 && st.Prozent < 100) zwischenwerte = true;
                vorher = st.Prozent;
            }
            Console.WriteLine("PRUEFUNG steigend=" + steigend + " zwischenwerte=" + zwischenwerte + " abgebrochen=" + erg.Abgebrochen
                              + " platzFehlt=" + erg.PlatzFehlt + " fastVoll=" + erg.FastVoll + " kopiert=" + erg.Kopiert);
            return 0;
        }
    }
}
