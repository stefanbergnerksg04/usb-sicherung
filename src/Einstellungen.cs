using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace UsbSicherung
{
    /// <summary>Alle Einstellungen der App. Werden als XML im Konfigurationsordner gespeichert.</summary>
    public class Einstellungen
    {
        public List<string> Quellordner = new List<string>();

        /// <summary>Kennung (GUID) der eingerichteten Ziel-Festplatte.</summary>
        public string ZielKennung = "";
        public string ZielName = "";

        /// <summary>Zuletzt gesehene Größe/freier Platz der Ziel-Festplatte (für die Anzeige ohne Platte).</summary>
        public long ZielGesamt = 0;
        public long ZielFrei = 0;
        public DateTime ZielKapazitaetStand = DateTime.MinValue;

        public bool BeimHochfahren = false;
        public bool BeimHerunterfahren = false;
        public bool BeimAnstecken = true;

        /// <summary>So viele Tage bleiben alte Fassungen im Archiv.</summary>
        public int ArchivTage = 30;

        public DateTime LetzteSicherung = DateTime.MinValue;
        public bool LetzteSicherungErfolgreich = false;
        public DateTime LetzteErfolgreicheSicherung = DateTime.MinValue;

        [XmlIgnore]
        public bool IrgendeinAutomatik
        {
            get { return BeimHochfahren || BeimHerunterfahren || BeimAnstecken; }
        }

        // ---------------------------------------------------------------

        private static string konfigOrdner;

        public static string KonfigOrdner
        {
            get
            {
                if (string.IsNullOrEmpty(konfigOrdner))
                {
                    konfigOrdner = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "USB-Sicherung");
                }
                return konfigOrdner;
            }
            set { konfigOrdner = value; }
        }

        private static string Datei
        {
            get { return Path.Combine(KonfigOrdner, "einstellungen.xml"); }
        }

        public static Einstellungen Laden()
        {
            try
            {
                if (File.Exists(Datei))
                {
                    var xs = new XmlSerializer(typeof(Einstellungen));
                    using (var fs = File.OpenRead(Datei))
                    {
                        var e = (Einstellungen)xs.Deserialize(fs);
                        if (e.Quellordner == null) e.Quellordner = new List<string>();
                        if (e.ArchivTage < 1) e.ArchivTage = 30;
                        return e;
                    }
                }
            }
            catch (Exception ex)
            {
                Protokoll.Fehler("Einstellungen konnten nicht gelesen werden: " + ex.Message);
            }
            return new Einstellungen();
        }

        public void Speichern()
        {
            Directory.CreateDirectory(KonfigOrdner);
            string tmp = Datei + ".neu";
            var xs = new XmlSerializer(typeof(Einstellungen));
            using (var fs = File.Create(tmp))
            {
                xs.Serialize(fs, this);
            }
            if (File.Exists(Datei)) File.Replace(tmp, Datei, null);
            else File.Move(tmp, Datei);
        }
    }
}
