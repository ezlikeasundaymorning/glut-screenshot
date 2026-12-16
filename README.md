# Glut – Screenshots für Windows 11

Screenshot-App im dunklen Editor-Look mit eigenen Hotkeys und „An Claude senden“ ohne Zwischenspeichern.

**Starten:** `publish\Glut.exe` (braucht die .NET 8 Desktop Runtime). Glut läuft im Infobereich der Taskleiste.

## Standard-Hotkeys (in den Einstellungen änderbar)

| Aktion | Hotkey |
|---|---|
| Bereich aufnehmen | Strg+Umschalt+1 |
| Aktives Fenster | Strg+Umschalt+2 |
| Ganzer Bildschirm | Strg+Umschalt+3 |
| Bereich → direkt an Claude | Strg+Umschalt+C |
| Bereich → Text erkennen | Strg+Umschalt+T |
| Verzögerte Aufnahme | Strg+Umschalt+D |

Bei der Auswahl: Eingabe = ganzer Monitor, Esc/Rechtsklick = abbrechen.

## Editor

Tasten 1–7 = Pfeil, Rechteck, Text, Marker, Verpixeln, Schwärzen, Zuschneiden ·
Strg+Z rückgängig · Strg+C kopieren · Strg+S speichern · Strg+Eingabe an Claude · Strg+Mausrad Zoom.

## An Claude senden

Das Bild kommt über die Zwischenablage direkt ins Eingabefeld der Claude-Desktop-App.
Es entsteht keine Datei, und das Bild ist vom Windows-Zwischenablageverlauf (Win+V) ausgenommen.
Vorher prüft Glut per Texterkennung (offline) auf E-Mails, IBANs, Telefonnummern und API-Schlüssel und schlägt Schwärzungen vor.

## MCP-Server: Claude holt sich den Screenshot selbst

`publish\GlutMcp.exe` ist ein MCP-Server (stdio). Er fragt die laufende Glut-App über eine lokale Named Pipe,
die nur für den eigenen Windows-Benutzer erreichbar ist. Es entsteht keine Datei.

| Tool | Was es tut |
|---|---|
| `get_latest_screenshot` | Letzter Screenshot aus Glut (mit Editor-Markierungen) |
| `capture_screenshot` | Neuer Screenshot: `mode=region` (du ziehst einen Bereich auf, Esc lehnt ab) oder `mode=screen` |

Bilder werden auf höchstens 1568 px verkleinert. Ist die Prüfung auf sensible Daten aktiv, werden Funde vorher
automatisch geschwärzt. Abschaltbar in den Einstellungen unter „An Claude senden“.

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

## Entwicklung

```
dotnet build
dotnet run -- --selftest <ordner>   # automatischer Selbsttest, schreibt bericht.txt + Fensterbilder
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Einstellungen liegen in `%APPDATA%\Glut\settings.json`.
