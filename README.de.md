# Glut – Screenshots für Windows 11

**Deutsch** · [English](README.md)

Screenshot-App im dunklen Editor-Look mit eigenen Hotkeys und „An KI senden“ (Claude, ChatGPT, Gemini, Grok und mehr) ohne Zwischenspeichern.
Open Source unter der [MIT-Lizenz](LICENSE).

Die Oberfläche gibt es auf Deutsch und Englisch. Sie richtet sich nach der Windows-Sprache; ändern kannst du das ganz oben in den Einstellungen.

## Installation

1. Unter [Releases](https://github.com/ezlikeasundaymorning/glut-screenshot/releases/latest) die Datei `Glut-…-win-x64.zip` herunterladen.
2. In einen beliebigen Ordner entpacken, z. B. `C:\Programme\Glut` oder `C:\Tools\Glut`.
3. `Glut.exe` starten. Beim ersten Mal zeigt ein Willkommensfenster das Wichtigste. Glut läuft danach im Infobereich der Taskleiste (Rechtsklick auf das Symbol = Menü).

Es wird nichts installiert und kein .NET benötigt. Voraussetzung: Windows 10 (ab 2004) oder Windows 11, 64 Bit.

**Hinweis zur Windows-Warnung:** Glut ist nicht mit einem kostenpflichtigen Zertifikat signiert. Beim ersten Start kann
deshalb „Der Computer wurde durch Windows geschützt“ erscheinen. Dann auf **Weitere Informationen → Trotzdem ausführen**
klicken. Wer sichergehen will, kann Glut auch selbst aus dem Quellcode bauen (siehe unten).

**Mit Windows starten, Eintrag im Startmenü:** In den Einstellungen unter „// System“ einschalten.

**Updates:** Ebenfalls unter „// System“ kannst du nach einer neuen Version suchen, auf Wunsch einmal täglich automatisch (ab Werk aus).
Glut ruft dafür nur die Release-Seite auf GitHub auf (GitHub sieht dabei wie bei jedem Aufruf deine IP-Adresse) und lädt nichts selbst herunter. Zum Aktualisieren Glut beenden und beide `.exe`-Dateien ersetzen.

## Standard-Hotkeys (in den Einstellungen änderbar)

| Aktion | Hotkey |
|---|---|
| Bereich aufnehmen | Strg+Umschalt+1 |
| Aktives Fenster | Strg+Umschalt+2 |
| Ganzer Bildschirm | Strg+Umschalt+3 |
| Bereich → direkt an die KI | Strg+Umschalt+4 |
| Bereich → Text erkennen | Strg+Umschalt+5 |
| Verzögerte Aufnahme | Strg+Umschalt+6 |
| Verlauf öffnen | Strg+Umschalt+7 |
| Bereich → anheften | Strg+Umschalt+8 |
| Scrollaufnahme | Strg+Umschalt+9 |
| Schritt-Rekorder (Anleitung) | keiner, selbst vergeben |
| Bild aus Zwischenablage öffnen | keiner, selbst vergeben |

Bei der Auswahl: Ziehen = Bereich, Klick = das hervorgehobene Fenster, Eingabe = ganzer Monitor, Esc/Rechtsklick = abbrechen.
Eine Lupe neben dem Mauszeiger hilft, den Pixel genau zu treffen.

**Nachjustieren:** Beim Loslassen der Maus Umschalt gedrückt halten, dann bleibt der Bereich stehen. Kanten ziehen oder Pfeiltasten benutzen
(Umschalt+Pfeile = Größe, mit Strg 10 Pixel). Eingabe oder Doppelklick nimmt auf.

**Letzter Bereich:** `L` nimmt in der Auswahl noch einmal genau die Stelle vom letzten Mal, praktisch für Vorher-Nachher-Bilder.

**Farbe ablesen:** Die Lupe zeigt die Farbe unter dem Mauszeiger. `C` kopiert sie als Hex-Wert wie `#F28C28` und schließt die Auswahl.

**Kollisionen:** Ein Hotkey gilt systemweit, andere Programme bekommen die Taste dann nicht mehr. Die Einstellungen markieren Kombinationen, die Browser oder das Schreiben brauchen
(z. B. Strg+Umschalt+T), und „Störende ersetzen“ tauscht nur diese aus. Die Standardtasten stören Chrome, Edge und Firefox nicht, aber Google Tabellen und Google Docs nutzen
Strg+Umschalt+Ziffer zum Formatieren. Wenn du das brauchst, wähle „Hotkeys pausieren“ im Tray-Menü oder vergib andere Tasten.

Bis Version 0.2.1 lagen „direkt an die KI“, „Text erkennen“ und „Verzögerte Aufnahme“ auf Strg+Umschalt+C/T/D. Bereits gespeicherte Hotkeys bleiben, wie sie sind; welche gelten, steht in den Einstellungen und im Tray-Menü.

## Befehle im Terminal

`Glut.exe region` startet eine Aufnahme. Läuft Glut schon, übernimmt das laufende Programm den Befehl, sonst startet es.

`region` · `ai` (Bereich an die KI) · `ocr` · `pin` · `scroll` · `history` · `settings` · `quit`

Den Bereich wählst immer du selbst, hier mit `Strg+Klick` für ein Fenster und `Strg+Eingabe` für den ganzen Monitor. Befehle, die ohne Auswahl
aufnehmen, gibt es bewusst nicht: Sonst könnte ein anderes Programm oder eine KI mit Terminalzugriff unbemerkt deinen Bildschirm lesen.

## Editor

Tasten 1–9 = Pfeil, Rechteck, Text, Marker, Verpixeln, Schwärzen, Zuschneiden, Schrittnummer, Verschieben · E = Kreis, L = Linie, F = Freihand, H = Hervorheben, X = Herausschneiden ·
Strg+Z rückgängig · Strg+Y wiederholen · Entf löscht die mit „verschieben“ gewählte Markierung · Strg+C kopieren · Strg+S speichern · Strg+Eingabe an die KI · Strg+Mausrad Zoom.
− / + ändert die Strichstärke (auch Text und Schrittnummern) in drei Stufen; Glut merkt sie sich.

Umschalt beim Ziehen macht Kreise und Quadrate gleichmäßig und Linien und Pfeile gerade (45°-Schritte).
Gesetzten Text änderst du per Doppelklick mit „verschieben“ oder per Klick mit dem Textwerkzeug. Pfeiltasten verschieben die ausgewählte Markierung, mit Umschalt um 10 Pixel.

**Nachträglich ändern:** Mit „verschieben“ (9) eine Markierung anklicken und an den Griffen ziehen, um Größe oder Linienenden zu ändern. Farbe und Strichstärke rechts oben gelten dann auch für sie,
und Strg+D verdoppelt sie. Schwärzungen bleiben immer schwarz, Verpixeltes bleibt fest. Glut merkt sich die zuletzt benutzte Farbe.

**Hervorheben:** Zieh mit „hervorheben“ (H) über eine oder mehrere Stellen, und alles andere wird abgedunkelt. Abgedunkelter Text bleibt lesbar. Was niemand sehen soll, gehört geschwärzt.

**Verkleinern:** „verkleinern“ macht das Bild kleiner, auf 75 oder 50 % oder auf eine feste Breite. Markierungen werden dabei Teil des Bildes, Strg+Z bringt alles zurück.

**Herausschneiden:** „herausschneiden“ (X) entfernt einen unwichtigen Streifen und fügt den Rest zusammen. Nach unten ziehen entfernt Zeilen über die ganze Breite, zur Seite Spalten. Eine gestrichelte Linie zeigt die Schnittstelle, mit Umschalt fällt sie weg.

**In andere Programme ziehen:** Klick auf „Ziehen“. Ein Symbol am Bild zeigt, dass es bereit ist. Dann greifst du das Bild, ziehst es in eine E-Mail, einen Chat oder einen Ordner und lässt es dort los; eine kleine Vorschau läuft mit der Maus mit. Esc bricht ab. Im Verlauf ziehst du einen Screenshot, alle ausgewählten kommen mit.
Andere Programme erwarten eine Datei, deshalb legt Glut dafür eine im Temp-Ordner ab. Sie wird nach zehn Minuten, beim Beenden oder beim nächsten Start gelöscht. Wie beim Kopieren wird nicht auf sensible Daten geprüft.

**Speichern:** als PNG, JPG, WebP (verlustfrei) oder PDF. In den Einstellungen unter „// Speichern“ legst du eigene Dateinamen fest, z. B. `Kunde_{datum}_{nr}`; `{datum}`, `{zeit}` und `{nr}` (fortlaufende Nummer) füllt Glut aus.

**Vorhandene Bilder öffnen:** Rechtsklick auf das Tray-Symbol, dann „Bild aus Zwischenablage öffnen“ (ein Bild oder eine kopierte Bilddatei) oder „Bilddatei öffnen …“.
Danach kannst du sie wie einen Screenshot schwärzen, beschriften und senden. Glut übernimmt nur die Bildpunkte, Metadaten wie der Aufnahmeort eines Handyfotos gehen also nicht mit.
Höchstens 64 Megapixel; bei animierten Bildern nur das erste Bild.

## Text erkennen

`Strg+Umschalt+5` oder „Aa text kopieren“ im Editor erkennt den Text (offline, mit der Windows-Texterkennung) und kopiert ihn sofort.
Ein Klick auf die Meldung öffnet ihn im **Textfenster**. Dort kannst du ihn verbessern, umbrochene Zeilen verbinden, alles kopieren oder den Text
ohne Bild an deine KI senden (Strg+Eingabe), auch mit Vorlage. „Text“ im Verlauf liest mehrere ausgewählte Screenshots auf einmal.

**Tabellen:** Findet Glut eine Tabelle, bietet das Textfenster auch „als tabelle“ (Zeilen und Spalten wie im Bild, als Markdown für deine KI) und „für excel kopieren“
(mit Strg+V einfügen, ein Wert pro Zelle). Glut richtet sich nach den Gitterlinien im Bild und lässt Menüs und Leisten um die Tabelle weg. Ohne Linien zählen die Abstände zwischen den Wörtern, sehr enge Spalten musst du eventuell kurz nachbessern. Vergleiche Zahlen immer mit dem Bild: Die Windows-Texterkennung verliest kleine Schrift manchmal (46.279 als 46979).

**Zellen korrigieren:** „als tabelle“ zeigt die Tabelle in Zellen. Ein Doppelklick ändert eine Zelle, darunter erscheint zum Vergleich die passende Stelle aus dem Screenshot. „zeile löschen“ und „spalte löschen“ entfernen Überflüssiges, Entf leert Zellen, Strg+Z macht es rückgängig. „als text“ zeigt, was die KI bekommt.

**Lange Listen:** Mach beim Scrollen mehrere Screenshots, wähle sie im Verlauf aus und klick auf „Text“. Haben die Tabellen gleich viele Spalten, verbindet Glut sie vom ältesten zum neuesten und lässt wiederholte Kopfzeilen und doppelte Zeilen weg. Lass die Bilder um zwei bis drei Zeilen überlappen. Im Zweifel bleibt eine Zeile lieber doppelt stehen, als dass eine fehlt. Bei sehr langen Listen ist der Export aus dem ursprünglichen Programm zuverlässiger.

**QR-Codes** im Bild werden ebenfalls gelesen, offline. Ihr Inhalt steht unter dem Text; ein einzelner Code ohne Text wird unverändert kopiert. Glut öffnet Links nie selbst, prüf also die Adresse, bevor du es tust.

„Sensible daten ersetzen“ macht aus E-Mails, Passwörtern und deinen eigenen Begriffen Platzhalter wie `[E-Mail]`; Strg+Z macht es rückgängig.
Vor dem Senden prüft Glut den Text wie ein Bild und fragt bei Funden nach. Beim Kopieren wird nicht geprüft.

## Scrollaufnahme

Bereich aufziehen, dann selbst langsam nach unten scrollen. Glut nimmt laufend auf und setzt alles zu einem langen Bild zusammen.
„Fertig“ (oder der Hotkey noch einmal) beendet die Aufnahme, Esc bricht ab. Feste Kopf- und Fußzeilen erscheinen nur einmal.
Findet Glut keinen Anschluss, meldet es das: ein Stück zurückscrollen und langsamer weiter. Höchstens 16.000 px.

An eine KI geht ein sehr langes Bild in bis zu acht Abschnitten, sonst wäre der Text nach dem Verkleinern nicht mehr lesbar.

## Schritt-Rekorder

Macht aus deinen Klicks eine bebilderte Anleitung. Im Tray-Menü starten, dann arbeitest du wie gewohnt: Jeder Links- oder Rechtsklick wird ein Schritt mit einem Bild
des angeklickten Fensters, der orange eingekreisten Stelle und einem Textvorschlag. „Fertig“ (oder der Hotkey noch einmal) öffnet die Anleitung. Höchstens 100 Schritte.

Im Anleitungsfenster änderst du Titel und Texte, verschiebst oder löschst Schritte und bearbeitest Bilder. Verdecken die orangefarbenen Kreise etwas, blende sie aus:
„Klicks ausblenden“ neben dem Titel für alle Schritte, „Klick ausblenden“ für einen einzelnen. Danach:
- **Speichern** als PDF oder als eine einzelne HTML-Datei mit den Bildern darin. Der vorgeschlagene Dateiname kommt vom Titel und ist immer neu, ältere Anleitungen bleiben also erhalten.
- **An die KI senden**, z. B. um daraus eine ausformulierte Anleitung zu machen. Bis zu 8 Schritte gehen als einzelne Bilder, bis zu 32 in Sammelbildern.

**Datenschutz:** Glut zeichnet nur Mausklicks auf, keine Tasten. Die Bilder zeigen aber alles, was auf dem Bildschirm steht, auch getippten Text. Für die Beschreibungen
liest Glut die Beschriftung von Knöpfen, Menüs und Feldern, nicht den Inhalt von Eingabefeldern. Für Privates gibt es **Pause**. Alles bleibt im Arbeitsspeicher, bis du speicherst oder sendest,
und Claude kann die Schritte nicht von sich aus abrufen. Vor dem Senden prüft Glut Bilder und Texte auf sensible Daten (wenn in den Einstellungen eingeschaltet). Beim Speichern wird nicht
von selbst geprüft: Klicke vorher auf „Sensible Daten“.

Klicks in Programmen, die als Administrator laufen, sieht Glut nicht. Verrät ein Programm seine Beschriftungen nicht, nennt der Text nur das Programm.

## Anheften

Ein angehefteter Screenshot bleibt über allen Fenstern: per Hotkey, im Editor (Taste P) oder aus dem Verlauf.
Ziehen = verschieben, Mausrad = Größe, Strg+Mausrad = Deckkraft, Doppelklick = Editor, Rechtsklick = Menü, Esc = schließen.

## Verlauf

Glut behält die letzten 10 Screenshots im Arbeitsspeicher (einstellbar: nur letzter, 5, 10 oder 20; höchstens rund 400 MB).
Auf die Festplatte kommt davon nichts, und nach dem Beenden ist alles weg. Schwärzungen aus dem Editor gelten auch im Verlauf.

Im Verlaufsfenster: Anklicken = auswählen (auch mehrere), Doppelklick = im Editor öffnen, Entf = entfernen, Strg+Eingabe = an die KI senden.
**Suchen** (Strg+F) zeigt nur Screenshots, auf denen deine Wörter stehen. Glut liest den Text erst beim Suchen, auf deinem Rechner, und merkt ihn sich nur im Arbeitsspeicher. Kleine oder unscharfe Schrift kann fehlen.
**Speichern** (Strg+S) legt die ausgewählten Screenshots im Speicherordner ab, ohne vorhandene Dateien zu ersetzen.
**Vergleichen** setzt 2 bis 4 ausgewählte Screenshots zu einem Bild zusammen, ältester zuerst, mit Nummer und Uhrzeit. Glut wählt nebeneinander oder untereinander,
damit das Bild kompakt bleibt, und öffnet es im Editor. Schwärzungen bleiben erhalten. Höchstens 40 Megapixel.

Mehrere Bilder fügt Glut nacheinander ein, das älteste zuerst. Kommt dabei ein anderes Fenster nach vorn, hört Glut auf.

## An KI senden

Das Bild kommt über die Zwischenablage direkt ins Eingabefeld der KI, die du in den Einstellungen unter „// An KI senden“
auswählst: **Claude, ChatGPT, Gemini, Copilot, Grok, Perplexity, Le Chat (Mistral), DeepSeek, Meta AI, Qwen, Kimi, Poe**
oder ein eigenes Ziel (Prozess der App, Stichwort im Browser-Tab und/oder Web-Adresse).

Glut sucht zuerst die Desktop-App, dann ein Browserfenster, dessen aktiver Tab die KI zeigt. Ist beides nicht offen,
öffnet Glut die Webseite; das Bild liegt dann in der Zwischenablage und wird mit Strg+V eingefügt.
Im Browser zählt die Domain in der Adresszeile (z. B. `claude.ai`), ein Artikel über Claude ist also kein Ziel. Glut vergleicht sie nur
auf deinem Rechner und speichert sie nicht. Ist die Adresse nicht lesbar, entscheidet der Tab-Titel.
Es entsteht keine Datei, und das Bild ist vom Windows-Zwischenablageverlauf (Win+V) ausgenommen. Der vorherige Inhalt
der Zwischenablage wird danach wiederhergestellt, ebenfalls ohne Eintrag im Verlauf. Prompt-Vorlagen (z. B. „Erkläre diesen Fehler“) lassen sich mitsenden,
jede auch mit eigenem Hotkey.

Vorher prüft Glut per Texterkennung (offline) auf E-Mails, IBANs, Karten- und Telefonnummern, API-Schlüssel, private Schlüssel
und Passwörter (der Wert hinter einer Beschriftung wie `Passwort:`) und schlägt Schwärzungen vor.
Kann die Prüfung nicht laufen, wird nichts ohne Rückfrage gesendet. Solange im Editor gefundene Stellen offen sind, bleibt das Senden gesperrt.

**Eigene Begriffe:** In den Einstellungen unter „// An KI senden“ kannst du Namen, Kunden oder Projekte eintragen, einen pro Zeile. Glut behandelt sie dann
wie sensible Daten, auch wenn Claude einen Screenshot abruft. Groß- und Kleinschreibung ist egal; Begriffe bis 4 Zeichen zählen nur als ganzes Wort.
Die Liste steht unverschlüsselt in `settings.json` auf deinem Rechner, trage dort also keine Passwörter ein.

Die Prüfung ist eine Hilfe, keine Garantie: Die Texterkennung kann Wörter falsch lesen oder übersehen. Sieh dir das Bild selbst an, wenn es darauf ankommt.

## MCP-Server: Claude holt sich den Screenshot selbst

`publish\GlutMcp.exe` ist ein MCP-Server (stdio). Er fragt die laufende Glut-App über eine lokale Named Pipe,
die nur für den eigenen Windows-Benutzer erreichbar ist. Es entsteht keine Datei.

| Tool | Was es tut |
|---|---|
| `get_latest_screenshot` | Letzter Screenshot aus Glut (mit Editor-Markierungen) |
| `read_screenshot_text` | Nur der erkannte Text, ohne Bild (letzter Screenshot oder per Nummer) |
| `list_screenshots` | Verlauf auflisten: Nummer, Uhrzeit, Größe |
| `get_screenshot` | Einen älteren Screenshot per Nummer holen, z. B. für einen Vorher-Nachher-Vergleich |
| `capture_screenshot` | Neuer Screenshot: `mode=region` (du ziehst einen Bereich auf oder klickst mit Strg auf ein Fenster, Esc lehnt ab) oder `mode=screen` (ganzer Monitor, erst nach deiner Freigabe mit Strg+Eingabe) |

**Ältere Screenshots sind für Claude zunächst gesperrt.** Freigeben kannst du sie in den Einstellungen unter „An KI senden“ mit
„Claude darf auch ältere Screenshots aus dem Verlauf sehen“. Ohne Freigabe sieht Claude nur den letzten.

Bilder werden auf höchstens 1568 px verkleinert. Ist die Prüfung auf sensible Daten aktiv, werden Funde vorher
automatisch geschwärzt. Abschaltbar in den Einstellungen unter „An KI senden“. Der Server nutzt den offenen
MCP-Standard; getestet ist er mit Claude.

**In Claude Desktop eintragen:** Einstellungen → Entwickler → „Konfiguration bearbeiten“ und ergänzen:

```json
{
  "mcpServers": {
    "glut": {
      "command": "C:\\Pfad\\zu\\Glut\\GlutMcp.exe"
    }
  }
}
```

`C:\Pfad\zu\Glut` durch den Ordner ersetzen, in dem `GlutMcp.exe` liegt (in JSON jeden `\` verdoppeln).
Danach Claude Desktop neu starten.

**Für Claude Code:**
`claude mcp add --scope user glut -- "C:\Pfad\zu\Glut\GlutMcp.exe"`

## Selbst bauen

Voraussetzung: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (C#, WPF).

```
dotnet build Glut.csproj
dotnet run --project Glut.csproj -- --selftest <ordner>   # Selbsttest: schreibt bericht.txt + Fensterbilder

# Release wie im Download: baut, führt den Selbsttest aus und erstellt dist\Glut-…-win-x64.zip (braucht PowerShell 7)
pwsh .\build.ps1
```

GitHub Actions führt dasselbe Skript bei jedem Push und Pull Request aus. Ein Tag wie `v0.3.0` legt zusätzlich einen Release-Entwurf mit der ZIP an.
Die Versionsnummer steht in `Directory.Build.props`. Texte der Oberfläche stehen in beiden Sprachen nebeneinander: `Lang.T("deutsch", "english")`.

Aufbau: `Core/` (Aufnahme, Hotkeys, Texterkennung, Claude-Anbindung, MCP-Brücke), `Views/` (Fenster),
`Theme.xaml` (Farbschema „Glut“), `mcp/` (eigenständiger MCP-Server).

Einstellungen liegen in `%APPDATA%\Glut\settings.json`. Ist die Datei beschädigt, startet Glut mit Standardwerten und hebt die alte
daneben als `settings.defekt-….json` auf. Fehler stehen in `%APPDATA%\Glut\fehler.log` (nur lokal, ohne Bilder und erkannten Text). Screenshots bleiben im Arbeitsspeicher, solange du sie nicht
speicherst oder in ein anderes Programm ziehst.

## Fehler melden und Änderungen

Fehler kannst du [auf GitHub melden](https://github.com/ezlikeasundaymorning/glut-screenshot/issues/new/choose). Die Meldung ist öffentlich, prüfe Screenshots und Protokollauszüge vorher auf private Daten.
Was sich in jeder Version geändert hat, steht in [CHANGELOG.md](CHANGELOG.md).

## Unterstützen

Wenn dir Glut hilft, kannst du die Entwicklung unterstützen: [☕ Buy me a coffee](https://buymeacoffee.com/ezlikeasundaymorning)

## Lizenz

[MIT](LICENSE) © 2026 Alexander Janetzke

Glut nutzt [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT) für WebP und [ZXing.Net](https://github.com/micjahn/ZXing.Net) (Apache 2.0) für QR-Codes. Die Lizenztexte liegen in [licenses](licenses).
