# Glut – Screenshots for Windows 11

[Deutsch](README.de.md) · **English**

A screenshot app with a dark code-editor look, custom hotkeys and "Send to AI" (Claude, ChatGPT, Gemini, Grok and more) without saving a file.
Open source under the [MIT License](LICENSE).

The user interface is available in English and German. It follows your Windows language; you can change it at the top of the settings.

## Installation

1. Download `Glut-…-win-x64.zip` from [Releases](https://github.com/ezlikeasundaymorning/glut-screenshot/releases/latest).
2. Extract it to any folder, e.g. `C:\Tools\Glut`.
3. Run `Glut.exe`. The first time, a welcome window shows the essentials. Glut then lives in the notification area of the taskbar (right-click the icon for the menu).

Nothing gets installed and no .NET runtime is required. Requirements: Windows 10 (2004 or later) or Windows 11, 64-bit.

**About the Windows warning:** Glut is not signed with a paid code-signing certificate. On first launch Windows may show
"Windows protected your PC". Click **More info → Run anyway**. If you prefer, you can build Glut from source yourself (see below).

**Start with Windows, Start menu entry:** enable them in the settings under "// System".

**Updates:** also under "// System" you can look for a new version, or have Glut do it once a day (off by default).
Glut only requests the release page on GitHub (which sees your IP address, as with any visit) and downloads nothing by itself. To update, quit Glut and replace both `.exe` files.

## Default hotkeys (changeable in the settings)

| Action | Hotkey |
|---|---|
| Capture region | Ctrl+Shift+1 |
| Active window | Ctrl+Shift+2 |
| Full screen | Ctrl+Shift+3 |
| Region → straight to your AI | Ctrl+Shift+4 |
| Region → recognize text (OCR) | Ctrl+Shift+5 |
| Delayed capture | Ctrl+Shift+6 |
| Open history | Ctrl+Shift+7 |
| Region → pin on top | Ctrl+Shift+8 |
| Scrolling capture | Ctrl+Shift+9 |
| Step recorder (guide) | none, set your own |
| Open image from clipboard | none, set your own |

While selecting: drag = region, click = the highlighted window, Enter = whole monitor, Esc/right-click = cancel.
A magnifier next to the pointer helps you hit the exact pixel.

**Fine-tuning:** hold Shift while releasing the mouse and the region stays in place. Drag its edges or use the arrow keys
(Shift+arrows = size, with Ctrl 10 pixels). Enter or a double-click captures it.

**Last region:** press `L` while selecting to capture exactly the same spot as last time, handy for before-and-after shots.

**Pick a color:** the magnifier shows the color under the pointer. `C` copies it as a hex value such as `#F28C28` and closes the selection.

Every hotkey can be set freely. Glut warns you if a combination is used twice or already taken by another app.

**Clashes:** a hotkey works system-wide, so other apps no longer receive that key. The settings mark combinations that browsers or typing need
(such as Ctrl+Shift+T), and "Replace clashing ones" swaps only those. The defaults don't clash with Chrome, Edge or Firefox, but Google Sheets and Google Docs use
Ctrl+Shift+digit for formatting. If you need that, choose "Pause hotkeys" in the tray menu or set other keys.

Up to version 0.2.1, "straight to the AI", "recognize text" and "delayed capture" were on Ctrl+Shift+C/T/D. Hotkeys you already saved stay as they are; the settings and the tray menu show which ones apply.

## Terminal commands

`Glut.exe region` starts a capture. If Glut is already running, the running app takes over the command; otherwise it starts.

`region` · `ai` (region to your AI) · `ocr` · `pin` · `scroll` · `history` · `settings` · `quit`

You always pick the region yourself, here with `Ctrl+click` for a window and `Ctrl+Enter` for the whole monitor. Commands that capture without
a selection are left out on purpose: otherwise another program, or an AI with terminal access, could read your screen unnoticed.

## Editor

Keys 1–9 = arrow, rectangle, text, highlighter, pixelate, redact, crop, step number, move · E = ellipse, L = line, F = freehand pen, H = spotlight, X = cut out ·
Ctrl+Z undo · Ctrl+Y redo · Del deletes the annotation selected with "move" · Ctrl+C copy · Ctrl+S save · Ctrl+Enter send to your AI · Ctrl+mouse wheel zoom.
− / + changes the line thickness (also text and step numbers) in three steps; Glut remembers it.

Hold Shift while dragging for circles and squares, and for straight lines and arrows (45° steps).
To change text you have placed, double-click it with "move" or click it with the text tool. The arrow keys move the selected annotation, 10 pixels at a time with Shift.

**Change annotations later:** click one with "move" (9) and drag its handles to change its size or the ends of a line. Color and thickness at the top right then apply to it as well,
and Ctrl+D duplicates it. Redaction bars always stay black, pixelated areas stay put. Glut remembers the last color you used.

**Spotlight:** drag over one or more areas with "spotlight" (H), and everything else is dimmed. Dimmed text stays readable, so use "redact" for anything nobody should see.

**Resize:** "resize" makes the image smaller, to 75 or 50 % or to a fixed width. Annotations become part of the image; Ctrl+Z brings everything back.

**Cut out:** "cut out" (X) removes an unimportant strip and joins the rest. Drag down to remove rows across the full width, sideways to remove columns. A dashed line marks the cut; hold Shift to leave it out.

**Drag into other apps:** click "Drag". A symbol on the image shows that it is ready. Then grab the image, drag it into an email, a chat or a folder and let go; a small preview follows the mouse. Esc cancels. In the history, drag a screenshot; all selected ones go along.
Other apps expect a file, so Glut puts one in your temp folder for this. It is deleted after ten minutes, when you quit Glut or at the next start. Dragging, like copying, does not check for sensitive data.

**Saving:** PNG, JPG, WebP (lossless) or PDF. In the settings under "// Saving" you can set your own file names, e.g. `Customer_{date}_{no}`; Glut fills in `{date}`, `{time}` and `{no}` (running number).

**Open existing images:** right-click the tray icon and choose "Open image from clipboard" (an image or a copied image file) or "Open image file …".
You can then redact, annotate and send them like a screenshot. Glut only takes the pixels, so metadata such as the location of a phone photo is not passed on.
Up to 64 megapixels; for animated images only the first frame.

## Recognizing text

`Ctrl+Shift+5` or "Aa copy text" in the editor recognizes the text (offline, using Windows text recognition) and copies it right away.
Click the message to open it in the **text window**. There you can correct it, join wrapped lines, copy everything or send the text to your AI
without the image (Ctrl+Enter), also with a template. "Text" in the history reads several selected screenshots at once.

**Tables:** if Glut finds a table, the text window also offers "as table" (rows and columns as in the image, as Markdown for your AI) and "copy for Excel"
(paste with Ctrl+V, one value per cell). It follows the grid lines in the image and leaves out menus and bars around the table. Without lines it goes by the spacing between words, so very narrow columns may need a quick correction. Always compare numbers with the image: Windows text recognition sometimes misreads small print (46.279 as 46979).

**Correcting cells:** "as table" shows the table in cells. Double-click changes a cell, and the matching part of the screenshot appears below for comparison. "delete row" and "delete column" remove what you don't need, Del empties cells, Ctrl+Z undoes it. "as text" shows what your AI receives.

**Long lists:** take several screenshots while scrolling, select them in the history and choose "Text". If the tables have the same number of columns, Glut joins them from oldest to newest and leaves out repeated headers and duplicate rows. Let the images overlap by two or three rows. If in doubt, Glut keeps a row twice rather than losing one. For very long lists, the export of the original program is more reliable.

**QR codes** in the image are read as well, offline. Their content appears below the text; a single code without any text is copied as it is. Glut never opens links itself, so check the address before you do.

"Replace sensitive data" turns emails, passwords and your own terms into placeholders such as `[email]`; Ctrl+Z undoes it.
Before sending, Glut checks the text just like an image and asks you if it finds something. Copying is not checked.

## Scrolling capture

Drag a region, then scroll down slowly yourself. Glut keeps capturing and joins everything into one long image.
"Done" (or the hotkey again) finishes, Esc cancels. Fixed headers and footers appear only once.
If Glut loses track, it tells you: scroll back a little and continue more slowly. 16,000 px at most.

A very long image goes to an AI in up to eight sections; otherwise the text would be unreadable after downscaling.

## Step recorder

Turns your clicks into an illustrated guide. Start it from the tray menu, then work as usual: every left or right click becomes one step with an image
of the clicked window, the spot circled in orange, and a suggested description. "Done" (or the hotkey again) opens the guide. 100 steps at most.

In the guide window you change the title and texts, move or delete steps and edit images. If the orange circles cover something, hide them:
"Hide clicks" next to the title for all steps, "Hide click" for a single one. Then:
- **Save** as a PDF or as a single HTML file with the images inside. The suggested file name comes from the title and is always a new one, so older guides are kept.
- **Send to your AI**, e.g. to have it write a polished guide. Up to 8 steps go as single images, up to 32 grouped.

**Privacy:** Glut records mouse clicks only, no keys. But the images show whatever is on screen, including text you typed. For the descriptions
Glut reads the labels of buttons, menus and fields, not the content of input fields. Use **Pause** for private things. Everything stays in memory until you save or send,
and Claude cannot fetch the steps on its own. Before sending, Glut checks images and texts for sensitive data (if switched on in the settings). Saving does not check by itself:
click "Sensitive data" first.

Glut cannot see clicks in apps that run as administrator. If an app does not reveal its labels, the description only names the app.

## Pinning

A pinned screenshot stays on top of all windows: by hotkey, in the editor (key P) or from the history.
Drag = move, mouse wheel = size, Ctrl+mouse wheel = opacity, double-click = editor, right-click = menu, Esc = close.

## History

Glut keeps the last 10 screenshots in memory (adjustable: latest only, 5, 10 or 20; about 400 MB at most).
None of it is written to disk, and it is all gone when you quit. Redactions made in the editor also apply in the history.

In the history window: click = select (also several), double-click = open in the editor, Del = remove, Ctrl+Enter = send to your AI.
**Search** (Ctrl+F) shows only screenshots that contain your words. Glut reads the text when you search, on your computer, and keeps it in memory only. Small or blurry text can be missed.
**Save** (Ctrl+S) stores the selected screenshots in your save folder, without replacing existing files.
**Compare** joins 2 to 4 selected screenshots in one image, oldest first, each with a number and its time. Glut places them side by side or on top of each other,
whichever keeps the image compact, and opens the result in the editor. Redactions stay in place. Up to 40 megapixels.

Several images are pasted one after another, oldest first. If another window comes to the front meanwhile, Glut stops.

## Send to AI

The image goes via the clipboard straight into the input field of the AI you picked in the settings under
"// Send to AI": **Claude, ChatGPT, Gemini, Copilot, Grok, Perplexity, Le Chat (Mistral), DeepSeek, Meta AI, Qwen, Kimi, Poe**
or your own target (app process, browser tab keyword and/or web address).

In a browser, the domain in the address bar counts (e.g. `claude.ai`), so an article about Claude is not a target. Glut only compares it
on your computer and does not store it. If the address cannot be read, the tab title decides.

Glut first looks for the desktop app, then for a browser window whose active tab shows the AI. If neither is open,
it opens the web page and leaves the image in the clipboard for you to paste with Ctrl+V.
No file is created, and the image is excluded from the Windows clipboard history (Win+V). Your previous clipboard
content is restored afterwards, also without an entry in the history. Prompt templates (e.g. "Explain this error") can be sent along, each with its own hotkey.

Before sending, Glut runs offline text recognition to look for e-mail addresses, IBANs, card and phone numbers, API keys, private keys
and passwords (the value after a label such as `Password:`), and suggests redacting them. If the check cannot run, nothing is sent without asking you. While findings are still open in the editor, sending stays locked.

**Your own terms:** in the settings under "// Send to AI" you can list names, customers or projects, one per line. Glut then treats them like
sensitive data, also when Claude fetches a screenshot. Upper and lower case do not matter; terms of up to 4 characters only count as a whole word.
The list is stored unencrypted in `settings.json` on your computer, so do not enter passwords there.

The check is an aid, not a guarantee: text recognition can misread or miss words. Look at the image yourself when it matters.

## MCP server: let Claude fetch the screenshot itself

`GlutMcp.exe` (next to `Glut.exe`) is an MCP server (stdio). It talks to the running Glut app through a local named pipe
that only your own Windows user can access. No file is created.

| Tool | What it does |
|---|---|
| `get_latest_screenshot` | Latest screenshot from Glut (including editor annotations) |
| `read_screenshot_text` | Only the recognized text, without the image (latest screenshot or by number) |
| `list_screenshots` | List the history: number, time, size |
| `get_screenshot` | Get an older screenshot by number, e.g. for a before/after comparison |
| `capture_screenshot` | New screenshot: `mode=region` (you drag a region or Ctrl+click a window, Esc declines) or `mode=screen` (whole monitor, only after you allow it with Ctrl+Enter) |

**Older screenshots are locked for Claude by default.** You can allow them in the settings under "Send to AI" with
"Claude may also see older screenshots from the history". Otherwise Claude only sees the latest one.

Images are scaled down to at most 1568 px. If the sensitive-data check is enabled, findings are redacted automatically
first. Access can be switched off in the settings under "Send to AI". The server speaks the open
MCP standard; it has been tested with Claude.

**Add to Claude Desktop:** Settings → Developer → "Edit Config" and add:

```json
{
  "mcpServers": {
    "glut": {
      "command": "C:\\Path\\to\\Glut\\GlutMcp.exe"
    }
  }
}
```

Replace `C:\Path\to\Glut` with the folder containing `GlutMcp.exe` (double every `\` in JSON).
Then restart Claude Desktop.

**For Claude Code:**
`claude mcp add --scope user glut -- "C:\Path\to\Glut\GlutMcp.exe"`

## Building from source

Requirement: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (C#, WPF).

```
dotnet build Glut.csproj
dotnet run --project Glut.csproj -- --selftest <folder>   # self-test: writes bericht.txt + window images

# Release like the download: builds, runs the self-test and creates dist\Glut-…-win-x64.zip (needs PowerShell 7)
pwsh .\build.ps1
```

GitHub Actions runs the same script on every push and pull request. A tag like `v0.3.0` also creates a draft release with the ZIP.
The version number is in `Directory.Build.props`. UI texts are written in both languages side by side: `Lang.T("deutsch", "english")`.

Structure: `Core/` (capture, hotkeys, OCR, Claude integration, MCP bridge), `Views/` (windows),
`Theme.xaml` ("Glut" color scheme), `mcp/` (standalone MCP server).

Settings are stored in `%APPDATA%\Glut\settings.json`. If the file is damaged, Glut starts with the defaults and keeps the old one
next to it as `settings.defekt-….json`. Errors are logged in `%APPDATA%\Glut\fehler.log` (local only, no images or recognized text). Screenshots stay in memory unless you save them or drag them into another app.

## Report a bug, see what changed

You can [report bugs on GitHub](https://github.com/ezlikeasundaymorning/glut-screenshot/issues/new/choose). Reports are public, so check screenshots and log excerpts for private data first.
[CHANGELOG.md](CHANGELOG.md) lists what changed in each version.

## Support

If Glut is useful to you, you can support its development: [☕ Buy me a coffee](https://buymeacoffee.com/ezlikeasundaymorning)

## License

[MIT](LICENSE) © 2026 Alexander Janetzke

Glut uses [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT) for WebP and [ZXing.Net](https://github.com/micjahn/ZXing.Net) (Apache 2.0) for QR codes. Their license texts are in [licenses](licenses).
