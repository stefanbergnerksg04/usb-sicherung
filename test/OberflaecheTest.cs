using System;
using System.Drawing;
using System.Windows.Forms;

namespace UsbSicherung
{
    /// <summary>
    /// Zeichnet das Hauptfenster in eine Bilddatei, ohne es auf dem Bildschirm zu zeigen.
    /// Aufruf: OberflaecheTest.exe "Konfigordner" "Bilddatei.png"
    /// (mit /main:UsbSicherung.OberflaecheTest zusammen mit allen Dateien aus src bauen)
    /// </summary>
    internal static class OberflaecheTest
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Einstellungen.KonfigOrdner = args[0];
            Program.Testmodus = true;
            Application.EnableVisualStyles();
            var einst = Einstellungen.Laden();
            using (var f = new Hauptfenster(einst, false))
            {
                // weit außerhalb des Bildschirms anzeigen, ohne Eintrag in der Taskleiste
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-30000, -30000);
                f.ShowInTaskbar = false;
                f.Show();
                for (int i = 0; i < 20; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(25); }
                using (var bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(args[1]);
                }
            }
            return 0;
        }
    }
}
