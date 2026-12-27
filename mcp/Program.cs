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
        private static readonly string ServerVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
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
                ["instructions"] = "Glut is the screenshot app of the user. get_latest_screenshot shows you the screenshot the user took last (e.g. when they say \"look at my screenshot\", in any language). capture_screenshot asks the user to select a region now."
            };
        }

        private static JsonNode ToolsList() => new JsonObject
        {
            ["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "get_latest_screenshot",
                    ["title"] = "Get latest screenshot",
                    ["description"] = "Returns the screenshot the user last took with Glut, including annotations made in the editor. Use it when the user refers to \"my screenshot\", \"the image\" or \"what I just captured\". Sensitive data (email, IBAN, phone number, API keys) may have been redacted first.",
                    ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
                    ["annotations"] = new JsonObject { ["readOnlyHint"] = true, ["openWorldHint"] = false }
                },
                new JsonObject
                {
                    ["name"] = "capture_screenshot",
                    ["title"] = "Request a new screenshot",
                    ["description"] = "Takes a new screenshot now. mode=\"region\" (default): the user drags a region or picks a window and can decline with Esc; the reply only arrives afterwards. mode=\"screen\": asks for the whole monitor, which the user has to allow with Ctrl+Enter. Only call this when the user wants to show something on their screen.",
                    ["inputSchema"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["mode"] = new JsonObject
                            {
                                ["type"] = "string",
                                ["enum"] = new JsonArray("region", "screen"),
                                ["description"] = "region = user selects a region (default), screen = whole monitor (user has to agree)"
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
            if (request == null) return ToolError("Unknown tool: " + name);

            // Bereichsauswahl wartet auf den Nutzer → großzügiges Zeitlimit
            var timeout = name == "capture_screenshot" ? TimeSpan.FromMinutes(3) : TimeSpan.FromSeconds(30);
            JsonNode reply;
            try { reply = await AskGlut(request, timeout); }
            catch (TimeoutException) { return ToolError("Glut is running but did not answer in time."); }
            catch (Exception) { return ToolError("Glut is not running. Ask the user to start the Glut app (icon in the notification area of the taskbar)."); }

            if (reply?["ok"]?.GetValue<bool>() != true)
                return ToolError(reply?["error"]?.GetValue<string>() ?? "Unknown error in Glut.");

            int w = reply["width"].GetValue<int>(), h = reply["height"].GetValue<int>();
            int ow = reply["originalWidth"].GetValue<int>(), oh = reply["originalHeight"].GetValue<int>();
            int redacted = reply["redacted"]?.GetValue<int>() ?? 0;
            var info = new StringBuilder($"Screenshot taken {reply["takenAt"]}, {ow} × {oh} px");
            if (w != ow) info.Append($" (scaled down to {w} × {h} px for transfer)");
            info.Append('.');
            if (redacted > 0) info.Append($" {redacted} sensitive item(s) were redacted ({reply["redactedKinds"]}); the black bars are intentional.");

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
            catch (TimeoutException) { throw new IOException("Glut is not running."); }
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
