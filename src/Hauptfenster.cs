using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Thread = System.Threading.Thread;
using WinTimer = System.Windows.Forms.Timer;

namespace UsbSicherung
{
    internal class Hauptfenster : Form
    {
        private readonly Einstellungen einst;
        private readonly bool autostart;
        private bool ersteAnzeige = true;
        private bool beenden;
        private bool herunterfahrenFreigegeben;
        /// <summary>true = Windows wartet gerade auf uns (Herunterfahren/Neustart/Abmelden angehalten).</summary>
        private bool windowsWartet;
        private bool hinweisInfobereichGezeigt;

        // Zustand der Sicherung
        private volatile bool laeuft;
        private volatile bool abbruchGewuenscht;
        private Nachher nachher = Nachher.Nichts;
        private bool wartetAufPlatte;

        // Bedienelemente
        private ListBox lstQuellen;
        private Label lblZiel, lblKapazitaet, lblFortschritt, lblStatus, lblLetzte;
        private Kapazitaetsbalken balken;
        private CheckBox chkHochfahren, chkHerunterfahren, chkAnstecken;
        private NumericUpDown numTage;
        private Button btnSichern, btnSichernAus, btnAbbrechen, btnEinrichten;
        private ProgressBar fortschritt;
        private NotifyIcon symbol;
        private ToolStripMenuItem menuSichern, menuSichernAus;

        private readonly WinTimer uiUhr = new WinTimer { Interval = 5000 };
        private readonly WinTimer startUhr = new WinTimer();
        private readonly WinTimer pruefUhr = new WinTimer { Interval = 20000 };
        private readonly WinTimer ansteckUhr = new WinTimer { Interval = 3000 };
        private readonly WinTimer updateUhr = new WinTimer();

        // Neue Version
        private LinkLabel lnkUpdate;
        private Aktualisierung.Info neueVersion;
        private string gemeldeteVersion;
        private volatile bool updateLaeuft;

        public Hauptfenster(Einstellungen einst, bool autostart)
        {
            this.einst = einst;
            this.autostart = autostart;
            Aufbauen();
            WerteAnzeigen();

            uiUhr.Tick += delegate { if (Visible) ZielAnzeigen(); };
            uiUhr.Start();
            pruefUhr.Tick += delegate { PruefeAngesteckt(); };
            ansteckUhr.Tick += delegate { ansteckUhr.Stop(); PruefeAngesteckt(); };

            if (autostart && einst.BeimHochfahren)
            {
                // Etwas warten, damit Windows nach dem Anmelden erst fertig startet.
                startUhr.Interval = Program.Testmodus ? 3000 : 45000;
                startUhr.Tick += delegate { startUhr.Stop(); StarteSicherung("Hochfahren", true, Nachher.Nichts); };
                startUhr.Start();
            }
            // Nach neuer Version suchen: kurz nach dem Start, danach einmal am Tag.
            updateUhr.Interval = Program.Testmodus ? 2000 : 30000;
            updateUhr.Tick += delegate
            {
                updateUhr.Interval = 24 * 60 * 60 * 1000;
                SucheNeueVersion(false);
            };
            updateUhr.Start();

            Protokoll.Info("App gestartet, Version " + Aktualisierung.AktuelleVersionText
                           + (autostart ? " (Autostart)" : "") + (Program.Testmodus ? " im Testmodus" : ""));
        }

        // ================================================================ Oberfläche

        private void Aufbauen()
        {
            Text = "USB-Sicherung " + Aktualisierung.AktuelleVersionText + (Program.Testmodus ? " (Testmodus)" : "");
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(660, 720);
            MinimumSize = new Size(560, 680);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var haupt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };
            haupt.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // --- Quellordner
            var grpQuellen = new GroupBox { Text = "Diese Ordner werden gesichert", Dock = DockStyle.Fill, Padding = new Padding(8) };
            var tQ = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            tQ.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tQ.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lstQuellen = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, SelectionMode = SelectionMode.MultiExtended };
            var fQ = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill };
            var btnHinzu = new Button { Text = "Hinzufügen …", Width = 130, Height = 30 };
            btnHinzu.Click += delegate { OrdnerHinzufuegen(); };
            var btnEntf = new Button { Text = "Entfernen", Width = 130, Height = 30 };
            btnEntf.Click += delegate { OrdnerEntfernen(); };
            fQ.Controls.Add(btnHinzu);
            fQ.Controls.Add(btnEntf);
            tQ.Controls.Add(lstQuellen, 0, 0);
            tQ.Controls.Add(fQ, 1, 0);
            grpQuellen.Controls.Add(tQ);

            // --- Ziel
            var grpZiel = new GroupBox { Text = "Ziel-Festplatte", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8) };
            var tZ = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
            tZ.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tZ.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lblZiel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, MaximumSize = new Size(440, 0) };
            btnEinrichten = new Button { Text = "Festplatte einrichten …", AutoSize = true, Height = 30 };
            btnEinrichten.Click += delegate { PlatteEinrichten(); };
            tZ.Controls.Add(lblZiel, 0, 0);
            tZ.Controls.Add(btnEinrichten, 1, 0);
            balken = new Kapazitaetsbalken { Dock = DockStyle.Fill, Height = 12, Margin = new Padding(3, 8, 3, 2), Visible = false };
            lblKapazitaet = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 3) };
            tZ.Controls.Add(balken, 0, 1);
            tZ.SetColumnSpan(balken, 2);
            tZ.Controls.Add(lblKapazitaet, 0, 2);
            tZ.SetColumnSpan(lblKapazitaet, 2);
            grpZiel.Controls.Add(tZ);

            // --- Automatik
            var grpAuto = new GroupBox { Text = "Automatisch sichern", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8) };
            var fA = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            chkHochfahren = new CheckBox { Text = "Beim Hochfahren (kurz nach der Anmeldung)", AutoSize = true };
            chkHerunterfahren = new CheckBox { Text = "Beim Herunterfahren (Windows wartet, bis die Sicherung fertig ist)", AutoSize = true };
            chkAnstecken = new CheckBox { Text = "Beim Anstecken der Festplatte, wenn heute noch nicht gesichert wurde", AutoSize = true };
            foreach (var c in new[] { chkHochfahren, chkHerunterfahren, chkAnstecken })
            {
                c.CheckedChanged += delegate { AutomatikGeaendert(); };
                fA.Controls.Add(c);
            }
            var fTage = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
            fTage.Controls.Add(new Label { Text = "Alte Fassungen geänderter oder gelöschter Dateien aufbewahren:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 0) });
            numTage = new NumericUpDown { Minimum = 1, Maximum = 3650, Width = 70 };
            numTage.ValueChanged += delegate
            {
                if (laedt) return;
                einst.ArchivTage = (int)numTage.Value;
                Protokoll.Info("Einstellung geändert: Alte Fassungen aufbewahren = " + einst.ArchivTage + " Tage");
                Speichern();
            };
            fTage.Controls.Add(numTage);
            fTage.Controls.Add(new Label { Text = "Tage", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 0) });
            fA.Controls.Add(fTage);
            grpAuto.Controls.Add(fA);

            // --- Knöpfe
            var fK = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 4) };
            btnSichern = new Button { Text = "Jetzt sichern", AutoSize = true, Height = 34, Padding = new Padding(10, 0, 10, 0), Font = new Font(Font, FontStyle.Bold) };
            btnSichern.Click += delegate { StarteSicherung("Knopf", false, Nachher.Nichts); };
            btnSichernAus = new Button { Text = "Sichern und herunterfahren", AutoSize = true, Height = 34 };
            btnSichernAus.Click += delegate { StarteSicherung("Sichern und herunterfahren", false, Nachher.Herunterfahren); };
            btnAbbrechen = new Button { Text = "Abbrechen", AutoSize = true, Height = 34, Enabled = false };
            btnAbbrechen.Click += delegate { abbruchGewuenscht = true; btnAbbrechen.Enabled = false; lblStatus.Text = "Wird abgebrochen …"; };
            var btnProtokoll = new Button { Text = "Protokoll", AutoSize = true, Height = 34 };
            btnProtokoll.Click += delegate { ProtokollOeffnen(); };
            var btnOrdner = new Button { Text = "Sicherung öffnen", AutoSize = true, Height = 34 };
            btnOrdner.Click += delegate { SicherungOeffnen(); };
            fK.Controls.AddRange(new Control[] { btnSichern, btnSichernAus, btnAbbrechen, btnProtokoll, btnOrdner });

            // --- Status
            var tS = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true };
            fortschritt = new ProgressBar { Dock = DockStyle.Top, Height = 16, Style = ProgressBarStyle.Blocks, MarqueeAnimationSpeed = 30, Maximum = 100 };
            lblFortschritt = new Label { AutoSize = true, Text = "", Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 4, 3, 0) };
            lblStatus = new Label { AutoSize = true, Text = "Bereit.", AutoEllipsis = true, MaximumSize = new Size(620, 40) };
            lblLetzte = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };
            lnkUpdate = new LinkLabel { AutoSize = true, Visible = false, Margin = new Padding(3, 6, 3, 0) };
            lnkUpdate.LinkClicked += delegate { Aktualisieren(); };
            tS.Controls.Add(fortschritt);
            tS.Controls.Add(lblFortschritt);
            tS.Controls.Add(lblStatus);
            tS.Controls.Add(lblLetzte);
            tS.Controls.Add(lnkUpdate);

            haupt.Controls.Add(grpQuellen, 0, 0);
            haupt.Controls.Add(grpZiel, 0, 1);
            haupt.Controls.Add(grpAuto, 0, 2);
            haupt.Controls.Add(fK, 0, 3);
            haupt.Controls.Add(tS, 0, 4);
            Controls.Add(haupt);

            // --- Symbol im Infobereich (neben der Uhr)
            var menu = new ContextMenuStrip();
            var mOeffnen = new ToolStripMenuItem("Öffnen", null, delegate { Zeigen(); });
            mOeffnen.Font = new Font(mOeffnen.Font, FontStyle.Bold);
            menuSichern = new ToolStripMenuItem("Jetzt sichern", null, delegate { StarteSicherung("Infobereich", false, Nachher.Nichts); });
            menuSichernAus = new ToolStripMenuItem("Sichern und herunterfahren", null, delegate { StarteSicherung("Sichern und herunterfahren", false, Nachher.Herunterfahren); });
            var mBeenden = new ToolStripMenuItem("Beenden", null, delegate { Beenden(); });
            var mUpdate = new ToolStripMenuItem("Nach neuer Version suchen", null, delegate { SucheNeueVersion(true); });
            menu.Items.AddRange(new ToolStripItem[] { mOeffnen, menuSichern, menuSichernAus, new ToolStripSeparator(), mUpdate, mBeenden });
            symbol = new NotifyIcon { Text = "USB-Sicherung", ContextMenuStrip = menu, Visible = true };
            try { symbol.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { symbol.Icon = SystemIcons.Application; }
            symbol.DoubleClick += delegate { Zeigen(); };
        }

        private bool laedt;

        private void WerteAnzeigen()
        {
            laedt = true;
            try { WerteInFelder(); }
            finally { laedt = false; }
        }

        private void WerteInFelder()
        {
            lstQuellen.Items.Clear();
            foreach (var q in einst.Quellordner) lstQuellen.Items.Add(q);
            chkHochfahren.Checked = einst.BeimHochfahren;
            chkHerunterfahren.Checked = einst.BeimHerunterfahren;
            chkAnstecken.Checked = einst.BeimAnstecken;
            numTage.Value = Math.Max(1, Math.Min(3650, einst.ArchivTage));
            ZielAnzeigen();
            LetzteAnzeigen();
        }

        private void ZielAnzeigen()
        {
            if (string.IsNullOrEmpty(einst.ZielKennung))
            {
                lblZiel.Text = "Noch keine Festplatte eingerichtet.";
                lblZiel.ForeColor = Color.DarkRed;
                balken.Visible = false;
                lblKapazitaet.Text = "";
                return;
            }
            string lw = Zielplatte.Finden(einst.ZielKennung);
            if (lw != null)
            {
                lblZiel.Text = einst.ZielName + " – angeschlossen als " + lw.TrimEnd('\\');
                lblZiel.ForeColor = Color.DarkGreen;
                long gesamt, frei;
                if (Zielplatte.Kapazitaet(lw, out gesamt, out frei))
                {
                    // Stand merken, damit er auch ohne angesteckte Platte angezeigt werden kann
                    einst.ZielGesamt = gesamt;
                    einst.ZielFrei = frei;
                    einst.ZielKapazitaetStand = DateTime.Now;
                }
                KapazitaetAnzeigen(false);
            }
            else
            {
                lblZiel.Text = einst.ZielName + " – zurzeit nicht angeschlossen";
                lblZiel.ForeColor = Color.DarkOrange;
                KapazitaetAnzeigen(true);
            }
        }

        private void KapazitaetAnzeigen(bool alterStand)
        {
            if (einst.ZielGesamt <= 0)
            {
                balken.Visible = false;
                lblKapazitaet.Text = "";
                return;
            }
            long belegt = einst.ZielGesamt - einst.ZielFrei;
            int prozent = (int)Math.Round(belegt * 100.0 / einst.ZielGesamt);
            balken.Anteil = belegt / (double)einst.ZielGesamt;
            balken.Blass = alterStand;
            balken.Visible = true;
            string text = "Größe " + Zielplatte.Groesse(einst.ZielGesamt) + " – belegt " + Zielplatte.Groesse(belegt)
                          + " (" + prozent + " %) – frei " + Zielplatte.Groesse(einst.ZielFrei);
            if (alterStand) text = "Zuletzt gesehen am " + einst.ZielKapazitaetStand.ToString("dd.MM.yyyy HH:mm") + " Uhr: " + text;
            else if (prozent >= 90) text += " – fast voll!";
            lblKapazitaet.Text = text;
            lblKapazitaet.ForeColor = !alterStand && prozent >= 90 ? Color.Firebrick : SystemColors.GrayText;
        }

        private void LetzteAnzeigen()
        {
            if (einst.LetzteSicherung == DateTime.MinValue) lblLetzte.Text = "Letzte Sicherung: noch keine";
            else lblLetzte.Text = "Letzte Sicherung: " + einst.LetzteSicherung.ToString("dd.MM.yyyy HH:mm") + " Uhr – "
                                  + (einst.LetzteSicherungErfolgreich ? "erfolgreich" : "mit Fehlern (siehe Protokoll)");
        }

        private void AutomatikGeaendert()
        {
            if (laedt) return;
            if (einst.BeimHochfahren != chkHochfahren.Checked) EinstellungProtokollieren("Beim Hochfahren", chkHochfahren.Checked);
            if (einst.BeimHerunterfahren != chkHerunterfahren.Checked) EinstellungProtokollieren("Beim Herunterfahren", chkHerunterfahren.Checked);
            if (einst.BeimAnstecken != chkAnstecken.Checked) EinstellungProtokollieren("Beim Anstecken", chkAnstecken.Checked);
            einst.BeimHochfahren = chkHochfahren.Checked;
            einst.BeimHerunterfahren = chkHerunterfahren.Checked;
            einst.BeimAnstecken = chkAnstecken.Checked;
            Speichern();
        }

        private static void EinstellungProtokollieren(string name, bool an)
        {
            Protokoll.Info("Einstellung geändert: " + name + " = " + (an ? "an" : "aus"));
        }

        private void Speichern()
        {
            try { einst.Speichern(); }
            catch (Exception ex) { Protokoll.Fehler("Einstellungen nicht gespeichert: " + ex.Message); }
        }

        private void OrdnerHinzufuegen()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Welcher Ordner soll gesichert werden?", ShowNewFolderButton = false })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string neu = dlg.SelectedPath.TrimEnd('\\');
                if (neu.Length == 2) neu += "\\";
                foreach (var q in einst.Quellordner)
                {
                    string a = q.TrimEnd('\\') + "\\", b = neu.TrimEnd('\\') + "\\";
                    if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                    { Hinweis("Dieser Ordner ist schon in der Liste."); return; }
                    if (b.StartsWith(a, StringComparison.OrdinalIgnoreCase))
                    { Hinweis("Dieser Ordner liegt in „" + q + "“ und wird damit schon gesichert."); return; }
                }
                einst.Quellordner.Add(neu);
                lstQuellen.Items.Add(neu);
                Protokoll.Info("Einstellung geändert: Ordner hinzugefügt: " + neu);
                Speichern();
            }
        }

        private void OrdnerEntfernen()
        {
            if (lstQuellen.SelectedItems.Count == 0) { Hinweis("Bitte zuerst einen Ordner in der Liste markieren."); return; }
            var weg = new System.Collections.Generic.List<string>();
            foreach (var o in lstQuellen.SelectedItems) weg.Add((string)o);
            foreach (var w in weg)
            {
                einst.Quellordner.Remove(w);
                lstQuellen.Items.Remove(w);
                Protokoll.Info("Einstellung geändert: Ordner entfernt: " + w);
            }
            Speichern();
            Hinweis("Entfernt. Die bisherige Sicherung dieser Ordner bleibt auf der Festplatte erhalten.");
        }

        private void PlatteEinrichten()
        {
            using (var dlg = new EinrichtenDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string name;
                    einst.ZielKennung = Zielplatte.Einrichten(dlg.GewaehltesLaufwerk, out name);
                    einst.ZielName = name;
                    Speichern();
                    Protokoll.Info("Ziel-Festplatte eingerichtet: " + name + " (" + dlg.GewaehltesLaufwerk + ")");
                    ZielAnzeigen();
                    Hinweis("Die Festplatte „" + name + "“ ist eingerichtet.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Die Festplatte konnte nicht eingerichtet werden:\r\n" + ex.Message, Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ProtokollOeffnen()
        {
            if (!File.Exists(Protokoll.Datei)) { Hinweis("Es gibt noch kein Protokoll."); return; }
            try { Process.Start("notepad.exe", "\"" + Protokoll.Datei + "\""); } catch { }
        }

        private void SicherungOeffnen()
        {
            string lw = Zielplatte.Finden(einst.ZielKennung);
            if (lw == null) { Hinweis("Die Ziel-Festplatte ist nicht angeschlossen."); return; }
            string ordner = Path.Combine(Path.Combine(lw, Zielplatte.Hauptordner), Environment.MachineName);
            if (!Directory.Exists(ordner)) ordner = Path.Combine(lw, Zielplatte.Hauptordner);
            try { Process.Start("explorer.exe", "\"" + ordner + "\""); } catch { }
        }

        private void Hinweis(string text)
        {
            MessageBox.Show(this, text, "USB-Sicherung", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void Sprechblase(string text, ToolTipIcon art)
        {
            try { symbol.ShowBalloonTip(8000, "USB-Sicherung", text, art); } catch { }
        }

        // ================================================================ Sicherung

        /// <summary>Startet die Sicherung im Hintergrund. automatisch = von einem Auslöser, nicht per Knopf.</summary>
        private void StarteSicherung(string ausloeser, bool automatisch, Nachher danach)
        {
            if (laeuft)
            {
                if (danach != Nachher.Nichts) nachher = danach; // läuft schon: danach herunterfahren
                if (!automatisch) Hinweis(danach != Nachher.Nichts
                    ? "Die Sicherung läuft schon. Danach wird der PC heruntergefahren."
                    : "Die Sicherung läuft schon.");
                return;
            }
            if (einst.Quellordner.Count == 0 || string.IsNullOrEmpty(einst.ZielKennung))
            {
                const string t = "Bitte zuerst Ordner auswählen und die Ziel-Festplatte einrichten.";
                Protokoll.Warnung("Sicherung (" + ausloeser + ") nicht möglich: keine Ordner oder keine Ziel-Festplatte eingerichtet.");
                if (automatisch) Sprechblase(t, ToolTipIcon.Warning); else { Zeigen(); Hinweis(t); }
                return;
            }
            string ziel = Zielplatte.Finden(einst.ZielKennung);
            if (ziel == null)
            {
                if (automatisch)
                {
                    Protokoll.Warnung("Sicherung (" + ausloeser + "): Festplatte \"" + einst.ZielName + "\" nicht gefunden – wird nachgeholt, sobald sie angesteckt wird.");
                    wartetAufPlatte = true;
                    pruefUhr.Start();
                    Sprechblase("Die Festplatte „" + einst.ZielName + "“ ist nicht angeschlossen. Die Sicherung startet, sobald du sie ansteckst.", ToolTipIcon.Warning);
                }
                else
                {
                    Protokoll.Warnung("Sicherung (" + ausloeser + "): Festplatte \"" + einst.ZielName + "\" nicht gefunden.");
                    Zeigen();
                    Hinweis("Die Festplatte „" + einst.ZielName + "“ ist nicht angeschlossen.\r\nBitte anstecken und noch einmal versuchen.");
                }
                return;
            }

            wartetAufPlatte = false;
            pruefUhr.Stop();
            laeuft = true;
            abbruchGewuenscht = false;
            nachher = danach;
            KnoepfeSperren(true);
            lblStatus.Text = "Sicherung läuft …";
            if (automatisch) Sprechblase("Sicherung auf „" + einst.ZielName + "“ läuft …", ToolTipIcon.Info);

            var t2 = new Thread(delegate ()
            {
                SicherungsErgebnis erg;
                try
                {
                    var s = new Sicherung(einst, ziel,
                        stand => { try { BeginInvoke((Action)(() => StandAnzeigen(stand))); } catch { } },
                        () => abbruchGewuenscht);
                    erg = s.Ausfuehren(ausloeser);
                }
                catch (Exception ex)
                {
                    erg = new SicherungsErgebnis { Meldung = "Fehler: " + ex.Message };
                    Protokoll.Fehler("Unerwarteter Fehler: " + ex);
                }
                try { BeginInvoke((Action)(() => SicherungFertig(erg))); } catch { }
            });
            t2.IsBackground = true;
            t2.Start();
        }

        private void StandAnzeigen(SicherungsStand stand)
        {
            if (!laeuft) return;
            if (stand.Prozent < 0)
            {
                if (fortschritt.Style != ProgressBarStyle.Marquee) fortschritt.Style = ProgressBarStyle.Marquee;
            }
            else
            {
                if (fortschritt.Style != ProgressBarStyle.Blocks) fortschritt.Style = ProgressBarStyle.Blocks;
                fortschritt.Value = Math.Max(0, Math.Min(100, stand.Prozent));
                symbol.Text = "USB-Sicherung – " + stand.Prozent + " %";
            }
            lblFortschritt.Text = stand.Zusammenfassung;
            if (!string.IsNullOrEmpty(stand.Aktion)) lblStatus.Text = stand.Aktion;
        }

        private void KnoepfeSperren(bool aktiv)
        {
            btnSichern.Enabled = !aktiv;
            btnSichernAus.Enabled = !aktiv;
            btnEinrichten.Enabled = !aktiv;
            btnAbbrechen.Enabled = aktiv;
            menuSichern.Enabled = !aktiv;
            fortschritt.Style = aktiv ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
            fortschritt.Value = aktiv ? 0 : 100;
            if (!aktiv) lblFortschritt.Text = "";
            symbol.Text = aktiv ? "USB-Sicherung – Sicherung läuft" : "USB-Sicherung";
        }

        private void SicherungFertig(SicherungsErgebnis erg)
        {
            laeuft = false;
            KnoepfeSperren(false);
            Speichern();
            lblStatus.Text = erg.Meldung;
            LetzteAnzeigen();
            ZielAnzeigen();

            if (nachher == Nachher.Nichts)
            {
                bool warnung = !erg.Erfolgreich || erg.FastVoll;
                if (!Visible) Sprechblase(erg.Meldung, warnung ? ToolTipIcon.Warning : ToolTipIcon.Info);
                else if (erg.PlatzFehlt || erg.FastVoll)
                    MessageBox.Show(this, erg.Meldung, "USB-Sicherung", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var art = nachher;
            nachher = Nachher.Nichts;
            if (erg.Abgebrochen && abbruchGewuenscht)
            {
                // Selbst abgebrochen: nicht herunterfahren.
                Native.ShutdownBlockReasonDestroy(Handle);
                return;
            }
            if (windowsWartet)
            {
                // Windows wartet noch: App beenden, dann führt Windows aus, was ursprünglich gewählt wurde
                // (Herunterfahren bleibt Herunterfahren, Neustart bleibt Neustart).
                windowsWartet = false;
                Native.ShutdownBlockReasonDestroy(Handle);
                Protokoll.Info("Sicherung fertig – Windows setzt " +
                               (art == Nachher.Abmelden ? "das Abmelden" : "das Herunterfahren bzw. den Neustart") + " fort.");
                if (Program.Testmodus)
                {
                    lblStatus.Text = "Testmodus: Hier würde sich die App jetzt beenden, und Windows macht weiter.";
                    return;
                }
                herunterfahrenFreigegeben = true;
                beenden = true;
                Close();
                return;
            }
            // Per Knopf "Sichern und herunterfahren" oder Windows-Bildschirm abgebrochen: selbst nachfragen.
            Zeigen();
            using (var dlg = new HerunterfahrenDialog(art, erg.Meldung))
            {
                dlg.ShowDialog(this);
                Native.ShutdownBlockReasonDestroy(Handle);
                if (dlg.Ergebnis == Nachher.Nichts)
                {
                    Protokoll.Info("Herunterfahren nach der Sicherung abgebrochen.");
                    return;
                }
                WindowsBeenden(dlg.Ergebnis);
            }
        }

        private void WindowsBeenden(Nachher art)
        {
            string arg = art == Nachher.NeuStarten ? "/r /t 0" : art == Nachher.Abmelden ? "/l" : "/s /t 0";
            if (Program.Testmodus)
            {
                Protokoll.Info("TESTMODUS: würde jetzt Windows beenden (shutdown " + arg + ")");
                lblStatus.Text = "Testmodus: Hier würde der PC jetzt " +
                                 (art == Nachher.NeuStarten ? "neu starten." : art == Nachher.Abmelden ? "abmelden." : "herunterfahren.");
                return;
            }
            Protokoll.Info("Windows wird beendet (shutdown " + arg + ")");
            herunterfahrenFreigegeben = true;
            try
            {
                var psi = new ProcessStartInfo("shutdown.exe", arg) { CreateNoWindow = true, UseShellExecute = false };
                Process.Start(psi);
            }
            catch (Exception ex) { Protokoll.Fehler("Herunterfahren fehlgeschlagen: " + ex.Message); }
            // Läuft noch ein von Windows angehaltenes Herunterfahren, geht es weiter, sobald die App beendet ist.
            Beenden();
        }

        private void PruefeAngesteckt()
        {
            if (laeuft || string.IsNullOrEmpty(einst.ZielKennung)) return;
            if (Zielplatte.Finden(einst.ZielKennung) == null) return;
            if (wartetAufPlatte)
                StarteSicherung("Festplatte angesteckt (nachgeholt)", true, Nachher.Nichts);
            else if (einst.BeimAnstecken && einst.LetzteErfolgreicheSicherung.Date < DateTime.Today)
                StarteSicherung("Festplatte angesteckt", true, Nachher.Nichts);
        }

        // ================================================================ Neue Version

        /// <summary>Fragt im Hintergrund bei GitHub nach. manuell = vom Menü, dann auch "keine neue Version" melden.</summary>
        private void SucheNeueVersion(bool manuell)
        {
            if (updateLaeuft) return;
            var t = new Thread(delegate ()
            {
                Aktualisierung.Info info = null;
                string fehler = null;
                try { info = Aktualisierung.SucheNeuere(); }
                catch (Exception ex) { fehler = ex.Message; }
                try { BeginInvoke((Action)(() => NeueVersionErgebnis(info, fehler, manuell))); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void NeueVersionErgebnis(Aktualisierung.Info info, string fehler, bool manuell)
        {
            if (fehler != null)
            {
                // Ohne Internet ist das normal; nur bei Nachfrage melden.
                if (manuell) { Zeigen(); Hinweis("Die Suche nach einer neuen Version hat nicht geklappt:\r\n" + fehler); }
                return;
            }
            if (info == null)
            {
                if (manuell) { Zeigen(); Hinweis("Du hast die neueste Version (" + Aktualisierung.AktuelleVersionText + ")."); }
                return;
            }
            neueVersion = info;
            lnkUpdate.Text = "Neue Version " + info.VersionText + " verfügbar – jetzt aktualisieren";
            lnkUpdate.LinkArea = new LinkArea(lnkUpdate.Text.IndexOf("jetzt"), "jetzt aktualisieren".Length);
            lnkUpdate.Visible = true;
            if (gemeldeteVersion != info.VersionText)
            {
                gemeldeteVersion = info.VersionText;
                Protokoll.Info("Neue Version verfügbar: " + info.VersionText);
                if (!manuell) Sprechblase("Neue Version " + info.VersionText + " verfügbar. Zum Aktualisieren das Fenster öffnen.", ToolTipIcon.Info);
            }
            if (manuell) { Zeigen(); Aktualisieren(); }
        }

        private void Aktualisieren()
        {
            if (neueVersion == null || updateLaeuft) return;
            if (laeuft) { Hinweis("Bitte warte, bis die Sicherung fertig ist."); return; }
            string frage = "Version " + neueVersion.VersionText + " herunterladen und installieren?\r\n\r\n" +
                           "Die App wird dafür beendet. Nach der Installation startet sie wieder.";
            if (!string.IsNullOrEmpty(neueVersion.Hinweise))
                frage += "\r\n\r\nNeu in dieser Version:\r\n" + neueVersion.Hinweise;
            if (MessageBox.Show(this, frage, "USB-Sicherung – neue Version", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            updateLaeuft = true;
            btnSichern.Enabled = btnSichernAus.Enabled = false;
            lnkUpdate.Enabled = false;
            lblFortschritt.Text = "Lade Version " + neueVersion.VersionText + " herunter …";
            var info = neueVersion;
            var t = new Thread(delegate ()
            {
                string datei = null, fehler = null;
                try
                {
                    datei = Aktualisierung.MsiHerunterladen(info, (s, e) =>
                    {
                        try { BeginInvoke((Action)(() => lblFortschritt.Text = "Lade Version " + info.VersionText + " herunter … " + e.ProgressPercentage + " %")); } catch { }
                    });
                }
                catch (Exception ex) { fehler = ex.Message; }
                try { BeginInvoke((Action)(() => HerunterladenFertig(info, datei, fehler))); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void HerunterladenFertig(Aktualisierung.Info info, string datei, string fehler)
        {
            updateLaeuft = false;
            btnSichern.Enabled = btnSichernAus.Enabled = true;
            lnkUpdate.Enabled = true;
            lblFortschritt.Text = "";
            if (fehler != null)
            {
                Protokoll.Fehler("Neue Version konnte nicht heruntergeladen werden: " + fehler);
                Hinweis("Die neue Version konnte nicht heruntergeladen werden:\r\n" + fehler);
                return;
            }
            Protokoll.Info("Neue Version " + info.VersionText + " heruntergeladen, Installation startet: " + datei);
            if (Program.Testmodus)
            {
                lblStatus.Text = "Testmodus: Hier würde jetzt die Installation von " + Path.GetFileName(datei) + " starten.";
                return;
            }
            try
            {
                Process.Start("msiexec.exe", "/i \"" + datei + "\"");
            }
            catch (Exception ex)
            {
                Hinweis("Die Installation konnte nicht gestartet werden:\r\n" + ex.Message);
                return;
            }
            beenden = true;
            Close();
        }

        // ================================================================ Windows-Nachrichten

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.ZeigenNachricht && Program.ZeigenNachricht != 0)
            {
                Zeigen();
                return;
            }
            if (m.Msg == Native.WM_DEVICECHANGE && m.WParam.ToInt64() == Native.DBT_DEVICEARRIVAL)
            {
                ansteckUhr.Stop();
                ansteckUhr.Start(); // kurz warten, bis Windows die Platte eingebunden hat
            }
            else if (m.Msg == Native.WM_QUERYENDSESSION && !herunterfahrenFreigegeben)
            {
                bool abmelden = (m.LParam.ToInt64() & Native.ENDSESSION_LOGOFF) != 0;
                Nachher art = abmelden ? Nachher.Abmelden : Nachher.Herunterfahren;
                if (laeuft)
                {
                    nachher = art;
                    Anhalten("Windows will beenden – laufende Sicherung wird erst fertig.");
                    m.Result = IntPtr.Zero;
                    return;
                }
                if (einst.BeimHerunterfahren && einst.Quellordner.Count > 0 && Zielplatte.Finden(einst.ZielKennung) != null)
                {
                    Anhalten("Sicherung beim " + (abmelden ? "Abmelden" : "Herunterfahren") + " gestartet.");
                    m.Result = IntPtr.Zero;
                    BeginInvoke((Action)(() => StarteSicherung(abmelden ? "Abmelden" : "Herunterfahren", true, art)));
                    return;
                }
                if (einst.BeimHerunterfahren)
                    Protokoll.Warnung("Herunterfahren: Ziel-Festplatte nicht angeschlossen – keine Sicherung.");
            }
            else if (m.Msg == Native.WM_ENDSESSION && m.WParam != IntPtr.Zero)
            {
                if (laeuft) Protokoll.Warnung("Windows wurde beendet, bevor die Sicherung fertig war (\"Trotzdem herunterfahren\"). Die nächste Sicherung holt den Rest nach.");
            }
            else if (m.Msg == Native.WM_ENDSESSION && m.WParam == IntPtr.Zero && windowsWartet)
            {
                // Auf dem Windows-Bildschirm "Abbrechen" geklickt: Windows wartet nicht mehr.
                windowsWartet = false;
                if (laeuft) Protokoll.Info("Herunterfahren auf dem Windows-Bildschirm abgebrochen – nach der Sicherung fragt die App nach.");
            }
            base.WndProc(ref m);
        }

        /// <summary>Hält das Herunterfahren an und zeigt Windows den Grund.</summary>
        private void Anhalten(string protokolltext)
        {
            Protokoll.Info(protokolltext);
            windowsWartet = true;
            Native.ShutdownBlockReasonCreate(Handle, "Sicherung auf die USB-Festplatte läuft. Danach macht Windows automatisch weiter.");
        }

        // ================================================================ Fenster / Infobereich

        protected override void SetVisibleCore(bool value)
        {
            if (ersteAnzeige)
            {
                ersteAnzeige = false;
                if (autostart)
                {
                    if (!IsHandleCreated) CreateHandle();
                    base.SetVisibleCore(false);
                    return;
                }
            }
            base.SetVisibleCore(value);
        }

        private void Zeigen()
        {
            if (!IsHandleCreated) CreateHandle();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            Native.SetForegroundWindow(Handle);
            ZielAnzeigen();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !beenden)
            {
                if (einst.IrgendeinAutomatik || laeuft)
                {
                    e.Cancel = true;
                    Hide();
                    if (!hinweisInfobereichGezeigt)
                    {
                        hinweisInfobereichGezeigt = true;
                        Sprechblase(laeuft ? "Die Sicherung läuft im Hintergrund weiter."
                                           : "Die App läuft im Infobereich neben der Uhr weiter, damit die automatische Sicherung funktioniert.",
                                    ToolTipIcon.Info);
                    }
                    return;
                }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            symbol.Visible = false;
            symbol.Dispose();
            base.OnFormClosed(e);
        }

        private void Beenden()
        {
            if (laeuft && !herunterfahrenFreigegeben)
            {
                if (MessageBox.Show(this, "Die Sicherung läuft noch. Wirklich abbrechen und beenden?", "USB-Sicherung",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                abbruchGewuenscht = true;
            }
            beenden = true;
            Close();
        }
    }
}
