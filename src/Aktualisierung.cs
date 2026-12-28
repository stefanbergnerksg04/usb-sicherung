using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Web.Script.Serialization;

namespace UsbSicherung
{
    /// <summary>
    /// Sucht auf GitHub nach einer neueren Version (neuestes "Release" des Projekts)
    /// und lädt auf Wunsch die MSI herunter.
    /// </summary>
    public static class Aktualisierung
    {
        public const string Projekt = "stefanbergnerksg04/usb-sicherung";

        /// <summary>Adresse der Abfrage; lässt sich zum Testen ersetzen (z. B. file:///...).</summary>
        public static string AbfrageAdresse = "https://api.github.com/repos/" + Projekt + "/releases/latest";

        public class Info
        {
            public Version Version;
            public string VersionText;   // z. B. "1.1.0"
            public string MsiAdresse;    // Download der MSI
            public string Seite;         // Seite der Version auf GitHub
            public string Hinweise;      // Text der Version
        }

        public static Version AktuelleVersion
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static string AktuelleVersionText
        {
            get { return AktuelleVersion.ToString(3); }
        }

        private static WebClient NeuerClient()
        {
            // GitHub verlangt TLS 1.2; .NET Framework schaltet das nicht immer von selbst ein.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var wc = new WebClient();
            wc.Encoding = System.Text.Encoding.UTF8;
            wc.Headers[HttpRequestHeader.UserAgent] = "USB-Sicherung/" + AktuelleVersionText;
            wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return wc;
        }

        /// <summary>Fragt die neueste Version ab. Gibt null zurück, wenn es keine neuere gibt.</summary>
        public static Info SucheNeuere()
        {
            Info neueste = Abfragen();
            if (neueste == null || neueste.Version == null) return null;
            return neueste.Version > AktuelleVersion ? neueste : null;
        }

        public static Info Abfragen()
        {
            string json;
            using (var wc = NeuerClient()) json = wc.DownloadString(AbfrageAdresse);
            return Auswerten(json);
        }

        public static Info Auswerten(string json)
        {
            var daten = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (daten == null) return null;
            var info = new Info();
            info.VersionText = Text(daten, "tag_name").TrimStart('v', 'V');
            Version v;
            if (!Version.TryParse(info.VersionText, out v)) return null;
            info.Version = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            info.Seite = Text(daten, "html_url");
            info.Hinweise = Text(daten, "body");
            var assets = daten.ContainsKey("assets") ? daten["assets"] as IEnumerable : null;
            if (assets != null)
            {
                foreach (var a in assets)
                {
                    var asset = a as Dictionary<string, object>;
                    if (asset == null) continue;
                    if (Text(asset, "name").EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                        info.MsiAdresse = Text(asset, "browser_download_url");
                }
            }
            return info;
        }

        private static string Text(Dictionary<string, object> d, string schluessel)
        {
            object o;
            return d.TryGetValue(schluessel, out o) && o != null ? o.ToString() : "";
        }

        /// <summary>Lädt die MSI in den Temp-Ordner und gibt den Pfad zurück.</summary>
        public static string MsiHerunterladen(Info info, DownloadProgressChangedEventHandler fortschritt)
        {
            if (string.IsNullOrEmpty(info.MsiAdresse)) throw new InvalidOperationException("Die neue Version enthält keine MSI-Datei.");
            string ziel = Path.Combine(Path.GetTempPath(), "USB-Sicherung-" + info.VersionText + ".msi");
            using (var wc = NeuerClient())
            {
                var fertig = new System.Threading.ManualResetEvent(false);
                Exception fehler = null;
                if (fortschritt != null) wc.DownloadProgressChanged += fortschritt;
                wc.DownloadFileCompleted += (s, e) => { fehler = e.Error; fertig.Set(); };
                wc.DownloadFileAsync(new Uri(info.MsiAdresse), ziel);
                fertig.WaitOne();
                if (fehler != null) throw fehler;
            }
            return ziel;
        }
    }
}
