# USB-Sicherung – Kurzanleitung

Die App sichert beliebig viele Ordner auf eine externe USB-Festplatte.

## Installieren

1. `ausgabe\USB-Sicherung.msi` doppelklicken und dem Assistenten folgen (braucht einmal Administratorrechte).
2. Die App liegt danach unter `C:\Program Files\USB-Sicherung` und im Startmenü als **USB-Sicherung**.
3. Deinstallieren geht über *Einstellungen → Apps*. Deine Sicherungen auf der Platte bleiben dabei erhalten.

## Einrichten (einmalig)

1. App öffnen.
2. **Hinzufügen …** und die Ordner auswählen, die gesichert werden sollen.
3. USB-Festplatte anstecken, **Festplatte einrichten …** klicken und die Platte auswählen.
   Die App legt darauf den Ordner `USB-Sicherung` mit der Datei `ziel.kennung` an. Daran erkennt sie die Platte
   wieder, auch wenn sie einen anderen Laufwerksbuchstaben bekommt. **Die Datei bitte nicht löschen.**
4. Unter **Automatisch sichern** ankreuzen, wann gesichert werden soll (siehe unten).
   Einstellungen werden sofort gespeichert.

## Wann wird gesichert?

| Auslöser | Was passiert |
|---|---|
| **Jetzt sichern** | Sofort, per Knopf (auch per Rechtsklick auf das Symbol neben der Uhr). |
| **Sichern und herunterfahren** | Erst sichern, danach fährt der PC herunter. Das ist der zuverlässigste Weg. |
| **Beim Hochfahren** | Etwa 45 Sekunden nach der Anmeldung. |
| **Beim Herunterfahren** | Gilt auch für Neustart und Abmelden. Die App hält Windows an und sichert; Windows zeigt dabei „Sicherung auf die USB-Festplatte läuft“. Danach macht Windows von selbst weiter – Neustart bleibt Neustart. **Nicht** auf „Trotzdem herunterfahren“ klicken, sonst bricht die Sicherung ab (die nächste holt den Rest nach). Klickst du dort „Abbrechen“, sichert die App weiter und fragt danach mit 15 Sekunden Countdown, ob heruntergefahren werden soll. |
| **Beim Anstecken** | Wenn die Platte angesteckt wird und heute noch keine erfolgreiche Sicherung lief. |

**Platte fehlt?** Bei automatischen Sicherungen erscheint ein Hinweis neben der Uhr, und die Sicherung startet von selbst,
sobald die Platte angesteckt wird. Beim Herunterfahren ohne Platte fährt der PC normal herunter (steht im Protokoll).

Damit die Automatik funktioniert, läuft die App nach der Anmeldung im Infobereich (Symbol neben der Uhr).
Ist kein automatischer Auslöser angekreuzt, startet sie dort gar nicht erst.
Das Fenster schließen heißt nur „ausblenden“; ganz beenden über Rechtsklick auf das Symbol → **Beenden**.

## Was liegt auf der Platte?

```
X:\USB-Sicherung\
   ziel.kennung                      Kennung der Platte
   PC-NAME\
      protokoll.txt                  kurzes Protokoll jeder Sicherung
      Aktuell\C\Users\...            immer der aktuelle Stand (normale Dateien, direkt nutzbar)
      Archiv\2026-12-28_101500\...   alte Fassungen geänderter oder gelöschter Dateien
```

- Kopiert werden nur neue oder geänderte Dateien, deshalb sind spätere Sicherungen schnell.
- Wird eine Datei geändert oder gelöscht, wandert die alte Fassung ins Archiv (Ordner mit Datum und Uhrzeit).
- Archiv-Ordner, die älter als die eingestellten Tage sind (Vorgabe 30), werden automatisch entfernt.
- Entfernst du einen Ordner aus der Liste, bleibt seine bisherige Sicherung auf der Platte liegen.

**Wiederherstellen:** Einfach im Explorer aus `Aktuell` oder `Archiv` zurückkopieren (Knopf **Sicherung öffnen**).

## Platz auf der Festplatte

Unter **Ziel-Festplatte** zeigt die App Größe, belegten und freien Platz mit einem Balken
(grün, ab 80 % belegt orange, ab 90 % rot). Ist die Platte nicht angesteckt, steht dort der zuletzt gesehene Stand.

- Vor dem Kopieren prüft die App, ob der Platz reicht. Wenn nicht, entfernt sie zuerst abgelaufene Archive;
  reicht es dann immer noch nicht, bricht sie mit einer Meldung ab, bevor etwas kopiert wird.
- Sind nach einer Sicherung weniger als 10 % frei, erscheint ein Hinweis (auch im Protokoll).

## Fortschritt

Vor dem Kopieren zählt die App kurz, was zu tun ist („Ermittle, was zu sichern ist …“). Danach zeigt sie Prozent,
kopierte Datenmenge und die geschätzte Restzeit. **Abbrechen** geht jederzeit, auch mitten in einer großen Datei;
halbe Dateien bleiben dabei nicht liegen.

## Neue Versionen

Die App sieht kurz nach dem Start und danach einmal am Tag auf GitHub nach, ob es eine neue Version gibt.
Dann erscheint neben der Uhr ein Hinweis und unten im Fenster der Link **jetzt aktualisieren**: Die App lädt die
neue MSI herunter, beendet sich und startet die Installation (Bestätigung wie gewohnt).
Von Hand: Rechtsklick auf das Symbol neben der Uhr → **Nach neuer Version suchen**.
Ohne Internet passiert einfach nichts.

## Protokoll

Knopf **Protokoll** öffnet das ausführliche Protokoll (`%APPDATA%\USB-Sicherung\protokoll.txt`).
Dort stehen auch Dateien, die nicht gesichert werden konnten, z. B. weil ein Programm sie gerade gesperrt hatte,
und jede Änderung an den Einstellungen (z. B. „Einstellung geändert: Beim Herunterfahren = an“).

## Grenzen

- Geöffnete, gesperrte Dateien (z. B. eine laufende Outlook-PST) werden übersprungen und im Protokoll gemeldet.
- Wird Windows durch ein Update zwangsweise neu gestartet, kann die Sicherung beim Herunterfahren nicht laufen.
- Verknüpfte Ordner („Abzweigungen“ wie *Eigene Musik* im Profil) werden nicht verfolgt.

---

## Für Entwickler: Bauen und Testen

Voraussetzungen (kostenlos): .NET 8 SDK und WiX 5.

```powershell
winget install Microsoft.DotNet.SDK.8
dotnet tool install --global wix --version 5.0.2
wix extension add -g WixToolset.UI.wixext/5.0.2
```

WiX bewusst in Version 5: Ab Version 6 verlangt WiX eine Wartungsgebühr.
Die EXE wird mit dem in Windows eingebauten C#-Compiler gebaut (.NET Framework 4.8, auf jedem Windows 10/11 vorhanden).

```powershell
.\bauen.ps1            # EXE und MSI nach .\ausgabe
.\bauen.ps1 -NurExe    # nur die EXE
.\test\test.ps1        # automatischer Test mit Testordnern und Test-Laufwerk statt echter Platte
```

Neue Version veröffentlichen:
1. Versionsnummer in `src\AssemblyInfo.cs`, `src\app.manifest` **und** `installer\Produkt.wxs` erhöhen, dann `.\bauen.ps1`.
2. Änderungen committen und pushen.
3. Auf GitHub eine Version („Release“) anlegen, deren Name mit `v` und der Nummer beginnt, und die MSI anhängen:
   `gh release create v1.2.0 ausgabe\USB-Sicherung.msi --title "USB-Sicherung 1.2.0" --notes "Was ist neu"`
   Der Text hinter `--notes` erscheint in der App bei der Frage, ob aktualisiert werden soll.

Die installierten Apps finden die neue Version dann von selbst. Die Installation ersetzt die alte Version automatisch.
Die Versionsprüfung funktioniert nur, solange das GitHub-Projekt öffentlich ist.

Weitere Tests ohne sichtbares Fenster: `test\FortschrittTest.cs` (Prozentanzeige, Abbrechen, Platzprüfung),
`test\UpdateTest.cs` (Versionsprüfung) und `test\OberflaecheTest.cs` (zeichnet das Fenster in eine Bilddatei);
Aufruf steht jeweils oben in der Datei.

Befehlszeile der EXE (für Tests und Aufgabenplanung):
`/sichern` (ohne Fenster; Rückgabewert 0 = ok, 1 = Fehler, 2 = Platte fehlt, 3 = nichts eingerichtet),
`/einrichten E:`, `/konfig "Ordner"` (andere Einstellungen), `/testmodus` (fährt nie wirklich herunter, installiert keine Updates),
`/updatequelle "Adresse"` (andere Adresse für die Versionsprüfung).

| Ordner | Inhalt |
|---|---|
| `src\` | Programmcode (C#, WinForms) |
| `installer\` | MSI-Beschreibung für WiX |
| `test\` | automatischer Test |
| `werkzeuge\` | Skript zum Erzeugen des Programmsymbols |
| `ausgabe\` | gebaute EXE und MSI |
