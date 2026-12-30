# Changelog / Änderungen

## 2.0.2 (2026-12-30)

### Improved / Verbessert
- **EN:** Every guide now gets its own title with the recorded apps and the time, e.g. "Guide Paint 2026-12-30, 15:51". When saving, Glut always suggests a file name that does not exist yet, so an older guide is not overwritten by accident.
- **DE:** Jede Anleitung bekommt jetzt einen eigenen Titel mit den aufgenommenen Programmen und der Uhrzeit, z. B. „Anleitung Paint vom 30.12.2026, 15:51“. Beim Speichern schlägt Glut immer einen Dateinamen vor, den es noch nicht gibt. So überschreibst du keine ältere Anleitung aus Versehen.

## 2.0.1 (2026-12-30)

### Improved / Verbessert
- **EN:** Guides: hide the orange click circles, in all steps ("Hide clicks") or in a single one ("Hide click"), and bring them back at any time. Glut remembers your choice for all steps for the next recording.
- **EN:** The circle is now just a ring, so the text inside stays readable. When you edit a step image, the circle no longer becomes part of the image.
- **DE:** Anleitungen: Die orangefarbenen Klick-Kreise lassen sich ausblenden, in allen Schritten („Klicks ausblenden“) oder in einem einzelnen („Klick ausblenden“), und jederzeit wieder zeigen. Die Wahl für alle Schritte merkt sich Glut für die nächste Aufnahme.
- **DE:** Der Kreis ist jetzt nur noch ein Ring, der Text darin bleibt lesbar. Beim Bearbeiten eines Schrittbilds wird der Kreis nicht mehr Teil des Bildes.

## 2.0.0 (2026-12-30)

### New / Neu
- **EN:** Step recorder: work as usual, and every click becomes an image with the spot circled and a suggested description such as "Click “Save” (Paint)". Start it from the tray menu or set your own hotkey. Glut records mouse clicks only, never keys.
- **EN:** Guide window: change the title and texts, reorder, delete or edit steps, and check everything for sensitive data.
- **EN:** Save the guide as a PDF or as a single HTML file, or send it to your AI, up to 32 steps.
- **DE:** Schritt-Rekorder: Arbeite wie gewohnt, und jeder Klick wird ein Bild mit eingekreister Stelle und einem Textvorschlag wie „Klick auf „Speichern“ (Paint)“. Starten kannst du ihn im Tray-Menü oder mit einem eigenen Hotkey. Glut zeichnet nur Mausklicks auf, nie Tasten.
- **DE:** Anleitungsfenster: Titel und Texte ändern, Schritte verschieben, löschen oder bearbeiten und alles auf sensible Daten prüfen.
- **DE:** Die Anleitung als PDF oder als eine einzelne HTML-Datei speichern oder an die KI senden, bis zu 32 Schritte.

## 1.10.1 (2026-12-30)

### Improved / Verbessert
- **EN:** Dragging out is easier: click "Drag", and a symbol on the image shows that it is ready. Then grab the image itself and drag it into another app. A small preview follows the mouse. Holding the button down and dragging still works.
- **DE:** Herausziehen ist einfacher: Klick auf „Ziehen“, und ein Symbol am Bild zeigt, dass es bereit ist. Dann greifst du das Bild selbst und ziehst es in ein anderes Programm. Eine kleine Vorschau läuft mit der Maus mit. Den Knopf gedrückt halten und ziehen geht weiterhin.

### Fixed / Behoben
- **EN:** With Windows display scaling (e.g. 125 %), the editor could show an image too large and cut off after opening. Saved and sent images were not affected.
- **DE:** Bei vergrößerter Windows-Anzeige (z. B. 125 %) konnte der Editor ein Bild nach dem Öffnen zu groß und abgeschnitten zeigen. Gespeicherte und gesendete Bilder waren nicht betroffen.

## 1.10.0 (2026-12-30)

### New / Neu
- **EN:** Drag out: hold the "Drag" button in the editor, or a screenshot in the history, and drop the image into an email, a chat or a folder. In the history all selected screenshots go along.
- **EN:** Cut out (X) in the editor: remove an unimportant strip and join the rest. Drag down to remove rows, sideways to remove columns. A dashed line marks the cut; hold Shift to leave it out.
- **EN:** Your own file names with date, time and a running number, e.g. `Customer_{date}_{no}`.
- **EN:** Save as WebP (lossless, usually smaller than PNG) or PDF (one page).
- **EN:** Read QR codes: text recognition now also reads QR codes, offline. The content is shown and copied, never opened.
- **DE:** Herausziehen: Halte im Editor den Knopf „Ziehen“ oder im Verlauf einen Screenshot fest und lass das Bild in einer E-Mail, einem Chat oder einem Ordner los. Im Verlauf kommen alle ausgewählten Screenshots mit.
- **DE:** Herausschneiden (X) im Editor: einen unwichtigen Streifen entfernen und den Rest zusammenfügen. Nach unten ziehen entfernt Zeilen, zur Seite Spalten. Eine gestrichelte Linie zeigt die Schnittstelle, mit Umschalt fällt sie weg.
- **DE:** Eigene Dateinamen mit Datum, Uhrzeit und fortlaufender Nummer, z. B. `Kunde_{datum}_{nr}`.
- **DE:** Speichern als WebP (verlustfrei, meist kleiner als PNG) oder PDF (eine Seite).
- **DE:** QR-Codes lesen: Die Texterkennung liest jetzt auch QR-Codes, offline. Der Inhalt wird gezeigt und kopiert, nie geöffnet.

## 1.9.0 (2026-12-28)

### New / Neu
- **EN:** Spotlight (H) in the editor: drag over what matters, and everything else is dimmed. Several areas are possible, and you can move and resize them later. Dimmed text stays readable, so redact what nobody should see.
- **EN:** Resize an image in the editor, by percentage or to a fixed width, e.g. for a website or an email. Undo brings back the full resolution.
- **DE:** Hervorheben (H) im Editor: Zieh über die wichtige Stelle, und alles andere wird abgedunkelt. Mehrere Stellen sind möglich, und du kannst sie später verschieben und in der Größe ändern. Abgedunkelter Text bleibt lesbar: Was niemand sehen soll, musst du schwärzen.
- **DE:** Bild im Editor verkleinern, prozentual oder auf eine feste Breite, z. B. für eine Webseite oder E-Mail. Rückgängig bringt die volle Auflösung zurück.

## 1.8.0 (2026-12-28)

### New / Neu
- **EN:** Search the history: type a word and Glut shows only the screenshots that contain it. Glut reads the text when you search and keeps it in memory only. Text you redact later is no longer found.
- **EN:** Save from the history: store one or several screenshots as files without opening the editor (Ctrl+S).
- **EN:** Pick a color: while selecting, the magnifier shows the color under the pointer, and `C` copies it as a hex value such as `#F28C28`.
- **DE:** Suche im Verlauf: Gib ein Wort ein, und Glut zeigt nur die Screenshots, auf denen es steht. Gelesen wird der Text erst beim Suchen, und er bleibt im Arbeitsspeicher. Was du später schwärzt, wird nicht mehr gefunden.
- **DE:** Speichern aus dem Verlauf: einen oder mehrere Screenshots als Datei ablegen, ohne den Editor zu öffnen (Strg+S).
- **DE:** Farbe ablesen: Bei der Auswahl zeigt die Lupe die Farbe unter dem Mauszeiger, und `C` kopiert sie als Hex-Wert wie `#F28C28`.

## 1.7.0 (2026-12-28)

### New / Neu
- **EN:** Correct tables in cells: "as table" now shows real rows and columns. Double-click changes a cell, and the matching part of the screenshot appears below, so misread characters are easy to spot. You can delete rows and columns; Ctrl+Z undoes everything.
- **EN:** Long lists: take several screenshots while scrolling, select them in the history and choose "Text". Tables with the same number of columns become one table, without repeated headers and duplicate rows. Tables in long scrolling captures are read completely, too.
- **DE:** Tabellen in Zellen korrigieren: „als tabelle“ zeigt jetzt echte Zeilen und Spalten. Ein Doppelklick ändert eine Zelle, und darunter erscheint die passende Stelle aus dem Screenshot. So fallen verlesene Zeichen schnell auf. Zeilen und Spalten lassen sich löschen, Strg+Z macht alles rückgängig.
- **DE:** Lange Listen: Mach beim Scrollen mehrere Screenshots, wähle sie im Verlauf aus und klick auf „Text“. Tabellen mit gleich vielen Spalten werden zu einer, ohne wiederholte Kopfzeilen und doppelte Zeilen. Auch Tabellen in langen Scrollaufnahmen werden vollständig gelesen.

## 1.6.1 (2026-12-28)

### Fixed / Behoben
- **EN:** Tables with grid lines (Google Sheets, Excel, many websites) now follow those lines. Narrow columns stay apart, and menus, the address bar, the taskbar and the A B C / 1 2 3 bars no longer end up in the table.
- **EN:** "Copy for Excel" now brings column widths, line wrapping and a bold header row. Phone numbers keep their leading 0, and "1-5" no longer turns into a date.
- **EN:** Short entries such as "CA" or "7.2" are missed less often, and text in large screenshots is read more accurately.
- **DE:** Bei Tabellen mit Gitterlinien (Google Tabellen, Excel, viele Webseiten) richtet sich Glut jetzt nach diesen Linien. Enge Spalten bleiben getrennt, und Menüs, Adressleiste, Taskleiste sowie die Leisten A B C / 1 2 3 landen nicht mehr in der Tabelle.
- **DE:** „Für excel kopieren“ bringt jetzt Spaltenbreiten, Zeilenumbruch und eine fette Kopfzeile mit. Telefonnummern behalten ihre führende 0, und „1-5“ wird nicht mehr zum Datum.
- **DE:** Kurze Einträge wie „CA“ oder „7,2“ werden seltener übersehen, und Text in großen Screenshots wird genauer gelesen.

## 1.6.0 (2026-12-28)

### New / Neu
- **EN:** The settings show which hotkeys get in the way of browsers or typing, for example Ctrl+A or Ctrl+Shift+T. "Replace clashing ones" swaps only those. If you still use such keys, Glut tells you once at startup.
- **EN:** "Pause hotkeys" in the tray menu gives all keys back to other apps until you resume.
- **DE:** Die Einstellungen zeigen, welche Hotkeys Browser oder das Schreiben stören, zum Beispiel Strg+A oder Strg+Umschalt+T. „Störende ersetzen“ tauscht nur diese aus. Wer noch solche Tasten benutzt, bekommt beim Start einmal einen Hinweis.
- **DE:** „Hotkeys pausieren“ im Tray-Menü gibt alle Tasten für andere Programme frei, bis du fortsetzt.

### Fixed / Behoben
- **EN:** Tables with wrapped cells, as on many websites, are now recognized. Words split at the line break are joined again.
- **DE:** Tabellen mit umbrochenen Zellen, wie auf vielen Webseiten, werden jetzt erkannt. Am Zeilenende getrennte Wörter werden wieder verbunden.

## 1.5.0 (2026-12-28)

### New / Neu
- **EN:** Tables: if the recognized text contains a table, click the message and choose "as table". Rows and columns are then arranged as in the image, ready to send to your AI (Markdown). "Copy for Excel" puts only the table in the clipboard, so it lands in separate cells.
- **EN:** Claude also gets tables as tables when it reads the text of a screenshot (MCP).
- **DE:** Tabellen: Enthält der erkannte Text eine Tabelle, klick auf die Meldung und wähle „als tabelle“. Zeilen und Spalten stehen dann wie im Bild und lassen sich so an die KI senden (Markdown). „Für excel kopieren“ kopiert nur die Tabelle, sie landet in einzelnen Zellen.
- **DE:** Auch Claude bekommt Tabellen als Tabelle, wenn es den Text eines Screenshots liest (MCP).

## 1.4.0 (2026-12-28)

### New / Neu
- **EN:** Change annotations after drawing them: pick "move" (9), click an annotation and drag its handles to resize it or to move one end of a line or arrow. Hold Shift for squares, circles and straight lines.
- **EN:** Color and thickness at the top right now also apply to the selected annotation. Redaction bars always stay black.
- **EN:** Ctrl+D duplicates the selected annotation. A step number gets the next number.
- **EN:** Two new colors, blue and black. Glut remembers the last color you used.
- **DE:** Markierungen nachträglich ändern: „verschieben“ (9) wählen, eine Markierung anklicken und an den Griffen ziehen, für die Größe oder das Ende einer Linie oder eines Pfeils. Mit Umschalt werden Formen gleichmäßig und Linien gerade.
- **DE:** Farbe und Strichstärke rechts oben gelten jetzt auch für die ausgewählte Markierung. Schwärzungen bleiben immer schwarz.
- **DE:** Strg+D verdoppelt die ausgewählte Markierung. Eine Schrittnummer bekommt die nächste Zahl.
- **DE:** Zwei neue Farben, Blau und Schwarz. Glut merkt sich die zuletzt benutzte Farbe.

## 1.3.0 (2026-12-28)

### New / Neu
- **EN:** Text window: after recognizing text (Ctrl+Shift+5 or "Aa copy text" in the editor), click the message to check and edit the text, then copy it or send it to your AI without the image.
- **EN:** Sensitive data in the text can be replaced with placeholders such as `[email]`. Before sending, Glut checks the text just like it checks images.
- **EN:** "Join lines" turns wrapped lines into running text.
- **EN:** "Text" in the history recognizes the text of one or more screenshots at once, each with its time.
- **DE:** Textfenster: Nach der Texterkennung (Strg+Umschalt+5 oder „Aa text kopieren“ im Editor) die Meldung anklicken, den Text prüfen und bearbeiten, dann kopieren oder ohne Bild an die KI senden.
- **DE:** Sensible Daten im Text lassen sich durch Platzhalter wie `[E-Mail]` ersetzen. Vor dem Senden prüft Glut den Text genauso wie Bilder.
- **DE:** „Zeilen verbinden“ macht aus umbrochenen Zeilen Fließtext.
- **DE:** „Text“ im Verlauf erkennt den Text eines oder mehrerer Screenshots auf einmal, jeweils mit Uhrzeit.

## 1.2.0 (2026-12-28)

### New / Neu
- **EN:** Three new tools in the editor: circle/ellipse (E), line (L) and freehand pen (F). Hold Shift for circles, squares and straight lines.
- **EN:** Change text you have already placed: double-click it with "move", or click it with the text tool.
- **EN:** Move a selected annotation with the arrow keys, 10 pixels at a time with Shift.
- **EN:** Compare: join 2 to 4 screenshots from the history in one image, for example before and after. Each gets a number and its time, and redactions stay in place.
- **DE:** Drei neue Werkzeuge im Editor: Kreis/Ellipse (E), Linie (L) und Freihand (F). Mit Umschalt werden Kreise, Quadrate und Linien gerade.
- **DE:** Schon gesetzten Text ändern: Doppelklick mit „verschieben“ oder Klick mit dem Textwerkzeug.
- **DE:** Eine ausgewählte Markierung mit den Pfeiltasten verschieben, mit Umschalt um 10 Pixel.
- **DE:** Vergleichen: 2 bis 4 Screenshots aus dem Verlauf in einem Bild zusammensetzen, z. B. vorher und nachher. Jeder bekommt eine Nummer und die Uhrzeit, Schwärzungen bleiben erhalten.

### Fixed / Behoben
- **EN:** The editor often cut off small screenshots because the toolbar takes up several rows. The window now grows to fit, and "100 %" really is 100 % with Windows display scaling.
- **DE:** Der Editor schnitt kleine Screenshots oft ab, weil die Werkzeugleiste mehrere Zeilen braucht. Das Fenster wird jetzt passend höher, und „100 %“ sind auch bei vergrößerter Windows-Anzeige wirklich 100 %.

## 1.1.0 (2026-12-28)

### New / Neu
- **EN:** The check for sensitive data now also finds passwords and PINs behind a label such as `Password:`, logins in web addresses, private keys and more kinds of API keys (GitHub, GitLab, Stripe, npm, Hugging Face, SendGrid).
- **EN:** Your own terms: list names, customers or projects in the settings, and Glut treats them like sensitive data.
- **EN:** Open existing images from the clipboard or a file, then redact, annotate and send them. Metadata such as the location is not passed on.
- **DE:** Die Prüfung auf sensible Daten findet jetzt auch Passwörter und PINs hinter einer Beschriftung wie `Passwort:`, Zugangsdaten in Web-Adressen, private Schlüssel und weitere Arten von API-Schlüsseln (GitHub, GitLab, Stripe, npm, Hugging Face, SendGrid).
- **DE:** Eigene Begriffe: Trage in den Einstellungen Namen, Kunden oder Projekte ein, und Glut behandelt sie wie sensible Daten.
- **DE:** Vorhandene Bilder aus der Zwischenablage oder einer Datei öffnen, dann schwärzen, beschriften und senden. Metadaten wie der Aufnahmeort gehen nicht mit.

## 1.0.0 (2026-12-28)

### Privacy fixes / Datenschutz
- **EN:** After sending to an AI, Glut put your previous clipboard content back without protection. A password copied from a password manager could end up in the Windows clipboard history (Win+V). Now it stays out of the history and the cloud.
- **EN:** "Send to AI" in the editor sent the image unredacted while the warning about sensitive items was still open. Now you decide first: redact or ignore.
- **EN:** Cropping dropped open warnings about sensitive items. The cropped image is now checked again before sending.
- **DE:** Nach dem Senden an eine KI legte Glut den vorherigen Inhalt der Zwischenablage ungeschützt zurück. Ein Passwort aus einem Passwortmanager konnte so im Windows-Verlauf (Win+V) landen. Jetzt bleibt es aus Verlauf und Cloud heraus.
- **DE:** „An KI senden“ im Editor schickte das Bild ungeschwärzt los, solange der Hinweis auf sensible Stellen noch offen war. Jetzt entscheidest du zuerst: schwärzen oder ignorieren.
- **DE:** Zuschneiden ließ offene Hinweise auf sensible Stellen verschwinden. Der Ausschnitt wird jetzt vor dem Senden neu geprüft.

### Fixed / Behoben
- **EN:** Scrolling capture could repeat a piece of the page when the window was only half redrawn at the moment of capture.
- **EN:** Switching tools or windows while dragging in the editor could leave stray marks or block undo. Esc now cancels only the drag.
- **EN:** Saving no longer overwrites a file from another screenshot taken in the same second.
- **EN:** Enter or Space while dragging a region no longer captures the whole monitor.
- **EN:** The MCP server no longer stops on batch requests, and extremely narrow images are scaled down safely.
- **DE:** Die Scrollaufnahme konnte ein Stück der Seite doppelt zeigen, wenn das Fenster im Moment der Aufnahme erst halb neu gezeichnet war.
- **DE:** Ein Werkzeug- oder Fensterwechsel mitten im Ziehen konnte im Editor Reste hinterlassen oder Rückgängig blockieren. Esc bricht jetzt nur das Ziehen ab.
- **DE:** Speichern überschreibt keine Datei eines anderen Screenshots aus derselben Sekunde mehr.
- **DE:** Eingabe oder Leertaste während des Aufziehens nimmt nicht mehr den ganzen Monitor auf.
- **DE:** Der MCP-Server bricht bei Sammelanfragen nicht mehr ab, und extrem schmale Bilder werden sicher verkleinert.

## 0.9.0 (2026-12-27)

### New / Neu
- **EN:** A welcome window on first launch shows the key hotkeys and lets you pick your AI. Everything else in it is optional and off.
- **EN:** Terminal commands such as `Glut.exe region`; a running Glut takes them over. You always pick the region yourself.
- **EN:** Optional Start menu entry. Starting Glut again opens the settings.
- **DE:** Ein Willkommensfenster beim ersten Start zeigt die wichtigsten Hotkeys und die Auswahl der KI. Alles Weitere darin ist freiwillig und aus.
- **DE:** Befehle im Terminal wie `Glut.exe region`; ein laufendes Glut übernimmt sie. Den Bereich wählst du immer selbst.
- **DE:** Eintrag im Startmenü auf Wunsch. Ein zweiter Start öffnet die Einstellungen.

## 0.8.0 (2026-12-27)

### New / Neu
- **EN:** Look for new versions in the settings, on demand or once a day (off by default). Glut only opens the download page and never downloads by itself.
- **EN:** Press `L` while selecting to capture exactly the same region as last time.
- **DE:** In den Einstellungen nach neuen Versionen suchen, auf Knopfdruck oder einmal täglich (ab Werk aus). Glut öffnet nur die Download-Seite und lädt nichts selbst herunter.
- **DE:** `L` nimmt in der Auswahl noch einmal genau den letzten Bereich auf.

## 0.7.0 (2026-12-27)

### New / Neu
- **EN:** Fine-tune the selection: hold Shift while releasing the mouse, then drag the edges or use the arrow keys. Enter captures.
- **EN:** Three line thicknesses in the editor (keys − / +), also for text and step numbers.
- **EN:** Safer sending to an AI in the browser: the domain in the address bar decides, not just the tab title. It is only compared locally and never stored.
- **DE:** Auswahl nachjustieren: beim Loslassen der Maus Umschalt halten, dann Kanten ziehen oder Pfeiltasten benutzen. Eingabe nimmt auf.
- **DE:** Drei Strichstärken im Editor (Tasten − / +), auch für Text und Schrittnummern.
- **DE:** Sichereres Senden an eine KI im Browser: Es zählt die Domain in der Adresszeile, nicht nur der Tab-Titel. Sie wird nur lokal verglichen und nie gespeichert.

## 0.6.0 (2026-12-27)

### New / Neu
- **EN:** Scrolling capture (Ctrl+Shift+9): drag a region, scroll down slowly yourself, and Glut joins everything into one long image (up to 16,000 px).
- **EN:** Pin screenshots on top of all windows (Ctrl+Shift+8, key P in the editor, or from the history).
- **EN:** Very long images are sent to the AI in readable sections, and text recognition reads them at full resolution.
- **EN:** A damaged settings file is kept and reported instead of being silently replaced. Local error log without images or recognized text.
- **DE:** Scrollaufnahme (Strg+Umschalt+9): Bereich aufziehen, selbst langsam nach unten scrollen, Glut setzt alles zu einem langen Bild zusammen (bis 16.000 px).
- **DE:** Screenshots über allen Fenstern anheften (Strg+Umschalt+8, Taste P im Editor oder aus dem Verlauf).
- **DE:** Sehr lange Bilder gehen in lesbaren Abschnitten an die KI, und die Texterkennung liest sie in voller Auflösung.
- **DE:** Eine beschädigte Einstellungsdatei wird aufgehoben und gemeldet statt still ersetzt. Lokales Fehlerprotokoll ohne Bilder und erkannten Text.

## 0.5.0 (2026-12-27)

### New / Neu
- **EN:** History (Ctrl+Shift+7): Glut keeps the last screenshots in memory (10 by default, never on disk). Reopen them in the editor or remove them.
- **EN:** Send several images to your AI at once. Each one is checked for sensitive data first (if enabled), and sending stops if another window comes to the front.
- **EN:** New MCP tools: `read_screenshot_text`, `list_screenshots` and `get_screenshot`. Older screenshots are locked until you allow them in the settings.
- **DE:** Verlauf (Strg+Umschalt+7): Glut behält die letzten Screenshots im Arbeitsspeicher (Standard: 10, nie auf der Festplatte). Du kannst sie wieder im Editor öffnen oder entfernen.
- **DE:** Mehrere Bilder auf einmal an die KI senden. Jedes wird vorher auf sensible Daten geprüft (falls aktiviert), und das Senden stoppt, wenn ein anderes Fenster nach vorn kommt.
- **DE:** Neue MCP-Werkzeuge: `read_screenshot_text`, `list_screenshots` und `get_screenshot`. Ältere Screenshots sind gesperrt, bis du sie in den Einstellungen freigibst.

## 0.4.0 (2026-12-27)

### New / Neu
- **EN:** Editor: move or delete annotations (key 9, Del), redo (Ctrl+Y) and numbered steps (key 8).
- **EN:** Selection: a magnifier next to the pointer, and one click captures the highlighted window.
- **EN:** After you move or delete an annotation, the check for sensitive data (if enabled) runs again before sending.
- **EN:** When an AI asks for a screenshot, only Ctrl+click releases a window.
- **DE:** Editor: Markierungen verschieben oder löschen (Taste 9, Entf), Wiederholen (Strg+Y) und Schrittnummern (Taste 8).
- **DE:** Auswahl: Lupe neben dem Mauszeiger, und ein Klick nimmt das hervorgehobene Fenster auf.
- **DE:** Nach dem Verschieben oder Löschen einer Markierung läuft die Prüfung auf sensible Daten (falls aktiviert) vor dem Senden erneut.
- **DE:** Fragt eine KI nach einem Screenshot, gibt nur Strg+Klick ein Fenster frei.

## 0.3.0 (2026-12-27)

### New / Neu
- **EN:** The user interface is now available in **English** and German. It follows your Windows language; you can change it at the top of the settings.
- **EN:** Glut now runs on .NET 10, which receives current security updates.
- **EN:** The MCP server describes its tools in English.
- **EN:** Builds are created and tested automatically on GitHub. The ZIP below comes straight from that build.
- **DE:** Die Oberfläche gibt es jetzt auf Deutsch und **Englisch**. Sie richtet sich nach der Windows-Sprache; ändern kannst du das ganz oben in den Einstellungen.
- **DE:** Glut läuft jetzt auf .NET 10 mit aktuellen Sicherheitsupdates.
- **DE:** Der MCP-Server beschreibt seine Tools auf Englisch.
- **DE:** Glut wird automatisch auf GitHub gebaut und getestet. Die ZIP unten stammt direkt aus diesem Build.

## 0.2.2 (2026-12-27)

### Privacy fixes / Datenschutz
- **EN:** Pixelating over a redacted area could reveal the original again. Fixed.
- **EN:** If text recognition was unavailable, images were sent unchecked without notice. Now nothing is sent or handed to Claude without asking you. "Send to AI" in the editor now runs the check too.
- **EN:** The "latest screenshot" for the MCP server now always includes your redactions, even if you just close the editor.
- **EN:** Via MCP, the whole screen is only captured after you allow it with Ctrl+Enter.
- **DE:** Verpixeln über einer geschwärzten Stelle konnte das Original wieder zeigen. Behoben.
- **DE:** Ohne Texterkennung wurde ungeprüft gesendet, ohne Hinweis. Jetzt wird nichts ohne Rückfrage gesendet oder an Claude übergeben. Auch „An KI“ im Editor prüft jetzt vorher.
- **DE:** Der „letzte Screenshot“ für den MCP-Server enthält immer deine Schwärzungen, auch wenn du den Editor einfach schließt.
- **DE:** Über MCP wird der ganze Bildschirm nur noch nach deiner Freigabe mit Strg+Eingabe aufgenommen.

### Changed / Geändert
- **EN:** The editor asks before closing with unsaved annotations.
- **EN:** New default hotkeys Ctrl+Shift+4/5/6 (send to AI, OCR, delayed) instead of Ctrl+Shift+C/T/D, which browsers and terminals use. Hotkeys you already saved are kept.
- **DE:** Der Editor fragt nach, bevor er mit ungesicherten Markierungen schließt.
- **DE:** Neue Standard-Hotkeys Strg+Umschalt+4/5/6 (an die KI, Text erkennen, verzögert) statt C/T/D, die Browser und Terminals selbst brauchen. Bereits gespeicherte Hotkeys bleiben.

## 0.2.1 (2026-12-25)

### Fixed / Behoben
- **EN:** Checkboxes in the settings could be toggled by clicking the empty space to the right of the text. Now only the box and its text are clickable.
- **DE:** Häkchen in den Einstellungen ließen sich durch einen Klick in den leeren Bereich rechts vom Text umschalten. Jetzt sind nur noch Kästchen und Text klickbar.

## 0.2.0 (2026-12-20)

### New / Neu
- **EN:** **Send to any AI** – choose in the settings under "// An KI senden": Claude, ChatGPT, Gemini, Copilot, Grok, Perplexity, Le Chat (Mistral), DeepSeek, Meta AI, Qwen, Kimi, Poe, or your own target. Glut looks for the desktop app, then for a browser window whose active tab shows the AI; otherwise it opens the web page and keeps the image in the clipboard.
- **DE:** **An jede KI senden** – Auswahl in den Einstellungen unter „// An KI senden“: Claude, ChatGPT, Gemini, Copilot, Grok, Perplexity, Le Chat (Mistral), DeepSeek, Meta AI, Qwen, Kimi, Poe oder ein eigenes Ziel. Glut sucht die Desktop-App, dann einen Browser-Tab; sonst wird die Webseite geöffnet und das Bild bleibt in der Zwischenablage.

The MCP server (`GlutMcp.exe`) still works with Claude only. / Der MCP-Server funktioniert weiterhin nur mit Claude.

### Fixed / Behoben
- **EN:** "Capture active window" from the tray menu captured the taskbar instead of your window. Hidden, minimized and tiny helper windows are now skipped, and maximized windows are clipped to the screen.
- **DE:** „Aktives Fenster aufnehmen“ über das Tray-Menü nahm die Taskleiste statt deines Fensters auf. Versteckte, minimierte und winzige Hilfsfenster werden jetzt übersprungen, maximierte Fenster auf den Bildschirm begrenzt.

## 0.1.1 (2026-12-20)

Bugfix release.

### Fixed / Behoben
- **EN:** Region selection could occasionally fail with the error *"NaN" is not a valid value for property "X2"* when the mouse moved while the overlay was opening.
- **DE:** Die Bereichsauswahl konnte gelegentlich mit dem Fehler *„NaN“ ist kein gültiger Wert für die Eigenschaft „X2“* abbrechen, wenn sich die Maus beim Öffnen bewegte.

## 0.1.0 (2026-12-16)

First public version. / Erste öffentliche Version.
