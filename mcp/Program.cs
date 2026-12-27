using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace GlutMcp
{
    /// <summary>
    /// MCP-Server für Glut (stdio, JSON-RPC 2.0, eine Nachricht pro Zeile).
    /// Holt Screenshots über eine lokale Named Pipe von der laufenden Glut-App.
    /// Speichert nichts auf der Festplatte.
    /// </summary>
    internal static class Program
    {
        private const string PipeName = "Glut.Screenshot.Mcp";
        private const string ServerVersion = "0.2.2";
        private static readonly string[] KnownProtocols = { "2025-06-18", "2025-03-26", "2024-11-05" };

        private static TextWriter _out;

        private static async Task Main()
        {
            Console.InputEncoding = new UTF8Encoding(false);
            _out = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));

            string line;
            while ((line = await input.ReadLineAsync()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                JsonNode msg;
                try { msg = JsonNode.Parse(line); }
                catch { Send(Error(null, -32700, "Parse error")); continue; }

                var id = msg?["id"]?.DeepClone();
                var method = msg?["method"]?.GetValue<string>();
                if (method == null) continue;               // Antworten des Clients ignorieren
                bool isNotification = msg["id"] == null;

                try
                {
                    JsonNode result = method switch
                    {
                        "initialize" => Initialize(msg["params"]),
                        "ping" => new JsonObject(),
                        "tools/list" => ToolsList(),
                        "tools/call" => await CallTool(msg["params"]),
                        _ => null
                    };
                    if (isNotification) continue;
                    if (result == null) Send(Error(id, -32601, "Method not found: " + method));
                    else Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result });
                }
                catch (Exception ex)
                {
                    if (!isNotification) Send(Error(id, -32603, ex.Message));
                }
            }
        }

        private static void Send(JsonNode node)
        {
            lock (_out) _out.WriteLine(node.ToJsonString());
        }

        private static JsonObject Error(JsonNode id, int code, string message) => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message }
        };

        private static JsonNode Initialize(JsonNode p)
        {
            var requested = p?["protocolVersion"]?.GetValue<string>();
            var version = Array.IndexOf(KnownProtocols, requested) >= 0 ? requested : KnownProtocols[0];
            return new JsonObject
            {
                ["protocolVersion"] = version,
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                ["serverInfo"] = new JsonObject { ["name"] = "glut", ["version"] = ServerVersion },
                ["instructions"] = "Glut ist die Screenshot-App des Nutzers. Mit get_latest_screenshot siehst du den Screenshot, den der Nutzer zuletzt aufgenommen hat (z. B. wenn er sagt „schau dir meinen Screenshot an“). Mit capture_screenshot bittest du den Nutzer, jetzt einen Bereich auszuwählen."
            };
        }

        private static JsonNode ToolsList() => new JsonObject
        {
            ["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "get_latest_screenshot",
                    ["title"] = "Letzten Screenshot abrufen",
                    ["description"] = "Gibt den Screenshot zurück, den der Nutzer zuletzt mit Glut aufgenommen hat, inklusive Markierungen aus dem Editor. Nutze das, wenn der Nutzer sich auf „meinen Screenshot“, „das Bild“ oder „was ich gerade aufgenommen habe“ bezieht. Sensible Daten (E-Mail, IBAN, Telefon, API-Schlüssel) können vorher geschwärzt worden sein.",
                    ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
                    ["annotations"] = new JsonObject { ["readOnlyHint"] = true, ["openWorldHint"] = false }
                },
                new JsonObject
                {
                    ["name"] = "capture_screenshot",
                    ["title"] = "Neuen Screenshot anfordern",
                    ["description"] = "Nimmt jetzt einen neuen Screenshot auf. mode=\"region\" (Standard): Der Nutzer zieht einen Bereich auf und kann mit Esc ablehnen – die Antwort kommt erst danach. mode=\"screen\": bittet um den ganzen Monitor, der Nutzer muss das mit Strg+Eingabe erlauben. Nur aufrufen, wenn der Nutzer etwas auf seinem Bildschirm zeigen möchte.",
                    ["inputSchema"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["mode"] = new JsonObject
                            {
                                ["type"] = "string",
                                ["enum"] = new JsonArray("region", "screen"),
                                ["description"] = "region = Nutzer wählt Bereich (Standard), screen = ganzer Monitor (Nutzer muss zustimmen)"
                            }
                        }
                    },
                    ["annotations"] = new JsonObject { ["readOnlyHint"] = true, ["openWorldHint"] = false }
                }
            }
        };

        private static async Task<JsonNode> CallTool(JsonNode p)
        {
            var name = p?["name"]?.GetValue<string>();
            var args = p?["arguments"];
            string request = name switch
            {
                "get_latest_screenshot" => "{\"cmd\":\"latest\"}",
                "capture_screenshot" => JsonSerializer.Serialize(new { cmd = "capture", mode = args?["mode"]?.GetValue<string>() == "screen" ? "screen" : "region" }),
                _ => null
            };
            if (request == null) return ToolError("Unbekanntes Tool: " + name);

            // Bereichsauswahl wartet auf den Nutzer → großzügiges Zeitlimit
            var timeout = name == "capture_screenshot" ? TimeSpan.FromMinutes(3) : TimeSpan.FromSeconds(30);
            JsonNode reply;
            try { reply = await AskGlut(request, timeout); }
            catch (TimeoutException) { return ToolError("Glut läuft, hat aber nicht rechtzeitig geantwortet."); }
            catch (Exception) { return ToolError("Glut läuft nicht. Bitte den Nutzer, die Glut-App zu starten (Symbol im Infobereich der Taskleiste)."); }

            if (reply?["ok"]?.GetValue<bool>() != true)
                return ToolError(reply?["error"]?.GetValue<string>() ?? "Unbekannter Fehler in Glut.");

            int w = reply["width"].GetValue<int>(), h = reply["height"].GetValue<int>();
            int ow = reply["originalWidth"].GetValue<int>(), oh = reply["originalHeight"].GetValue<int>();
            int redacted = reply["redacted"]?.GetValue<int>() ?? 0;
            var info = new StringBuilder($"Screenshot vom {reply["takenAt"]}, {ow} × {oh} px");
            if (w != ow) info.Append($" (für die Übertragung auf {w} × {h} px verkleinert)");
            info.Append('.');
            if (redacted > 0) info.Append($" {redacted} sensible Stelle(n) wurden geschwärzt ({reply["redactedKinds"]}); schwarze Balken sind Absicht.");

            return new JsonObject
            {
                ["content"] = new JsonArray
                {
                    new JsonObject { ["type"] = "image", ["data"] = reply["data"].GetValue<string>(), ["mimeType"] = reply["mime"].GetValue<string>() },
                    new JsonObject { ["type"] = "text", ["text"] = info.ToString() }
                },
                ["isError"] = false
            };
        }

        private static JsonObject ToolError(string text) => new()
        {
            ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } },
            ["isError"] = true
        };

        private static async Task<JsonNode> AskGlut(string request, TimeSpan timeout)
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            // Verbindungs-Timeout heißt: Glut läuft nicht (kein TimeoutException, das steht für „antwortet nicht“)
            try { await pipe.ConnectAsync(1500); }
            catch (TimeoutException) { throw new IOException("Glut läuft nicht."); }
            var bytes = Encoding.UTF8.GetBytes(request + "\n");
            await pipe.WriteAsync(bytes);
            await pipe.FlushAsync();

            using var reader = new StreamReader(pipe, new UTF8Encoding(false));
            var readTask = reader.ReadLineAsync();
            if (await Task.WhenAny(readTask, Task.Delay(timeout)) != readTask) throw new TimeoutException();
            var line = await readTask;
            return line == null ? null : JsonNode.Parse(line);
        }
    }
}
