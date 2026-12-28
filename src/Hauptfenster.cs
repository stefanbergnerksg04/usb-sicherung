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
        private bool hinweisInfobereichGezeigt;

        // Zustand der Sicherung
        private volatile bool laeuft;
        private volatile bool abbruchGewuenscht;
        private Nachher nachher = Nachher.Nichts;
        private bool wartetAufPlatte;

        // Bedienelemente
        private ListBox lstQuellen;
        private Label lblZiel, lblStatus, lblLetzte;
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
            Protokoll.Info("App gestartet" + (autostart ? " (Autostart)" : "") + (Program.Testmodus ? " im Testmodus" : ""));
        }

        // ================================================================ Oberfläche

        private void Aufbauen()
        {
            Text = "USB-Sicherung" + (Program.Testmodus ? " (Testmodus)" : "");
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(660, 640);
            MinimumSize = new Size(560, 600);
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
            numTage.ValueChanged += delegate { if (laedt) return; einst.ArchivTage = (int)numTage.Value; Speichern(); };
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
            fortschritt = new ProgressBar { Dock = DockStyle.Top, Height = 16, Style = ProgressBarStyle.Blocks, MarqueeAnimationSpeed = 30 };
            lblStatus = new Label { AutoSize = true, Text = "Bereit.", AutoEllipsis = true, MaximumSize = new Size(620, 40) };
            lblLetzte = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };
            tS.Controls.Add(fortschritt);
            tS.Controls.Add(lblStatus);
            tS.Controls.Add(lblLetzte);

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
            menu.Items.AddRange(new ToolStripItem[] { mOeffnen, menuSichern, menuSichernAus, new ToolStripSeparator(), mBeenden });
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
                return;
            }
            string lw = Zielplatte.Finden(einst.ZielKennung);
            if (lw != null)
            {
                lblZiel.Text = einst.ZielName + " – angeschlossen als " + lw.TrimEnd('\\');
                lblZiel.ForeColor = Color.DarkGreen;
            }
            else
            {
                lblZiel.Text = einst.ZielName + " – zurzeit nicht angeschlossen";
                lblZiel.ForeColor = Color.DarkOrange;
            }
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
            einst.BeimHochfahren = chkHochfahren.Checked;
            einst.BeimHerunterfahren = chkHerunterfahren.Checked;
            einst.BeimAnstecken = chkAnstecken.Checked;
            Speichern();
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
                Speichern();
            }
        }

        private void OrdnerEntfernen()
        {
            if (lstQuellen.SelectedItems.Count == 0) { Hinweis("Bitte zuerst einen Ordner in der Liste markieren."); return; }
            var weg = new System.Collections.Generic.List<string>();
            foreach (var o in lstQuellen.SelectedItems) weg.Add((string)o);
            foreach (var w in weg) { einst.Quellordner.Remove(w); lstQuellen.Items.Remove(w); }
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
                        text => { try { BeginInvoke((Action)(() => lblStatus.Text = text)); } catch { } },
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

        private void KnoepfeSperren(bool aktiv)
        {
            btnSichern.Enabled = !aktiv;
            btnSichernAus.Enabled = !aktiv;
            btnEinrichten.Enabled = !aktiv;
            btnAbbrechen.Enabled = aktiv;
            menuSichern.Enabled = !aktiv;
            fortschritt.Style = aktiv ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
            fortschritt.Value = aktiv ? 0 : 100;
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
                if (!Visible) Sprechblase(erg.Meldung, erg.Erfolgreich ? ToolTipIcon.Info : ToolTipIcon.Warning);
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
            base.WndProc(ref m);
        }

        /// <summary>Hält das Herunterfahren an und zeigt Windows den Grund.</summary>
        private void Anhalten(string protokolltext)
        {
            Protokoll.Info(protokolltext);
            Native.ShutdownBlockReasonCreate(Handle, "Sicherung auf die USB-Festplatte läuft. Der PC wird danach automatisch beendet.");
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
