using System;
using System.Drawing;
using System.Windows.Forms;

namespace UsbSicherung
{
    public enum Nachher { Nichts, Herunterfahren, NeuStarten, Abmelden }

    /// <summary>Nach der Sicherung: Countdown bis zum Herunterfahren mit der Möglichkeit abzubrechen.</summary>
    internal class HerunterfahrenDialog : Form
    {
        public Nachher Ergebnis;
        private int rest = 15;
        private readonly Label text;
        private readonly Timer uhr;
        private readonly Nachher vorgabe;
        private readonly string meldung;

        public HerunterfahrenDialog(Nachher vorgabe, string meldung)
        {
            this.vorgabe = vorgabe;
            this.meldung = meldung;
            Ergebnis = vorgabe;

            Text = "USB-Sicherung";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Segoe UI", 9.75f);
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var tabelle = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            text = new Label { AutoSize = true, MaximumSize = new Size(460, 0), Margin = new Padding(3, 3, 3, 12) };
            tabelle.Controls.Add(text);

            var knoepfe = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            string jetzt = vorgabe == Nachher.Abmelden ? "Jetzt abmelden" : "Jetzt herunterfahren";
            knoepfe.Controls.Add(Knopf(jetzt, vorgabe == Nachher.NeuStarten ? Nachher.Herunterfahren : vorgabe));
            knoepfe.Controls.Add(Knopf("Neu starten", Nachher.NeuStarten));
            knoepfe.Controls.Add(Knopf("Abbrechen", Nachher.Nichts));
            tabelle.Controls.Add(knoepfe);
            Controls.Add(tabelle);

            uhr = new Timer { Interval = 1000 };
            uhr.Tick += delegate
            {
                rest--;
                if (rest <= 0) { uhr.Stop(); Ergebnis = this.vorgabe; Close(); }
                else Aktualisieren();
            };
            Aktualisieren();
            Shown += delegate { uhr.Start(); Activate(); };
        }

        private void Aktualisieren()
        {
            string was = vorgabe == Nachher.Abmelden ? "abgemeldet" :
                         vorgabe == Nachher.NeuStarten ? "neu gestartet" : "heruntergefahren";
            text.Text = meldung + "\r\n\r\nDer PC wird in " + rest + " Sekunden " + was + ".";
        }

        private Button Knopf(string beschriftung, Nachher wert)
        {
            var b = new Button { Text = beschriftung, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
            b.Click += delegate { uhr.Stop(); Ergebnis = wert; Close(); };
            return b;
        }
    }

    /// <summary>Balken für die Belegung der Festplatte: grün, ab 80 % orange, ab 90 % rot.</summary>
    internal class Kapazitaetsbalken : Control
    {
        private double anteil;
        private bool blass;

        public Kapazitaetsbalken()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        /// <summary>Belegter Anteil 0..1</summary>
        public double Anteil
        {
            get { return anteil; }
            set { anteil = Math.Max(0, Math.Min(1, value)); Invalidate(); }
        }

        /// <summary>true = alter Stand (Platte nicht angesteckt), wird blasser gezeichnet.</summary>
        public bool Blass
        {
            get { return blass; }
            set { blass = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var hinten = new SolidBrush(Color.FromArgb(230, 230, 230)))
                e.Graphics.FillRectangle(hinten, r);
            Color farbe = anteil >= 0.9 ? Color.FromArgb(200, 40, 40)
                        : anteil >= 0.8 ? Color.FromArgb(230, 140, 20)
                        : Color.FromArgb(40, 150, 80);
            if (blass) farbe = Color.FromArgb(110, farbe);
            int breite = (int)Math.Round((Width - 1) * anteil);
            if (breite > 0)
                using (var vorne = new SolidBrush(farbe))
                    e.Graphics.FillRectangle(vorne, 0, 0, breite, Height - 1);
            using (var rand = new Pen(Color.FromArgb(180, 180, 180)))
                e.Graphics.DrawRectangle(rand, r);
        }
    }

    /// <summary>Auswahl des Laufwerks, das als Ziel-Festplatte eingerichtet wird.</summary>
    internal class EinrichtenDialog : Form
    {
        public string GewaehltesLaufwerk;
        private readonly ComboBox auswahl;

        public EinrichtenDialog()
        {
            Text = "Ziel-Festplatte einrichten";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Segoe UI", 9.75f);
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var tabelle = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            tabelle.Controls.Add(new Label
            {
                AutoSize = true, MaximumSize = new Size(480, 0), Margin = new Padding(3, 3, 3, 10),
                Text = "Stecke die USB-Festplatte an und wähle sie aus. Die App legt darauf den Ordner " +
                       "„USB-Sicherung“ mit einer Kennungsdatei an. Daran erkennt sie die Platte später wieder, " +
                       "auch wenn sie einen anderen Laufwerksbuchstaben bekommt."
            });

            auswahl = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 480 };
            tabelle.Controls.Add(auswahl);

            var knoepfe = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 12, 0, 0) };
            var neuLaden = new Button { Text = "Neu suchen", AutoSize = true };
            neuLaden.Click += delegate { Fuellen(); };
            var ok = new Button { Text = "Einrichten", AutoSize = true };
            ok.Click += delegate { OkGeklickt(); };
            var abbr = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
            knoepfe.Controls.Add(neuLaden);
            knoepfe.Controls.Add(ok);
            knoepfe.Controls.Add(abbr);
            tabelle.Controls.Add(knoepfe);
            Controls.Add(tabelle);
            AcceptButton = ok;
            CancelButton = abbr;
            Fuellen();
        }

        private void Fuellen()
        {
            auswahl.Items.Clear();
            foreach (var lw in Zielplatte.MoeglicheLaufwerke())
            {
                auswahl.Items.Add(lw);
                if (auswahl.SelectedIndex < 0 && !lw.IstSystem) auswahl.SelectedItem = lw;
            }
            if (auswahl.Items.Count > 0 && auswahl.SelectedIndex < 0) auswahl.SelectedIndex = 0;
        }

        private void OkGeklickt()
        {
            var lw = auswahl.SelectedItem as Zielplatte.Laufwerk;
            if (lw == null)
            {
                MessageBox.Show(this, "Bitte ein Laufwerk auswählen.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (lw.IstSystem && MessageBox.Show(this,
                    "Das ist die Systemplatte des PCs. Eine Sicherung dorthin schützt nicht vor einem Defekt der Platte.\r\n\r\nTrotzdem verwenden?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            GewaehltesLaufwerk = lw.Wurzel;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
