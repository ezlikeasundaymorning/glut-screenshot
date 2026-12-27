using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Glut.Core
{
    /// <summary>Ein Eintrag in der Liste des Verlaufs (ohne Bild).</summary>
    public record McpShot(int Id, string TakenAt, int Width, int Height, bool OpenInEditor);

    /// <summary>Weiterer Abschnitt eines langen Bildes.</summary>
    public record McpImage(string Mime, string Data);

    /// <summary>Antwort an den MCP-Server (eine JSON-Zeile).</summary>
    public class McpReply
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public int Id { get; set; }
        public List<McpShot> Shots { get; set; }
        public string Text { get; set; }
        public string Mime { get; set; }
        public string Data { get; set; }
        public List<McpImage> MoreParts { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int OriginalWidth { get; set; }
        public int OriginalHeight { get; set; }
        public string TakenAt { get; set; }
        public int Redacted { get; set; }
        public string RedactedKinds { get; set; }

        public static McpReply Fail(string msg) => new() { Ok = false, Error = msg };
    }

    /// <summary>
    /// Lokale Named Pipe, über die GlutMcp.exe den letzten Screenshot abfragt.
    /// Nur Prozesse desselben Windows-Benutzers können sich verbinden (PipeOptions.CurrentUserOnly).
    /// </summary>
    public sealed class McpBridge : IDisposable
    {
        public const string PipeName = "Glut.Screenshot.Mcp";
        /// <summary>Kennung für Befehle eines zweiten Glut-Starts (siehe <see cref="AppCommands"/>).</summary>
        public const string AppCommand = "app";
        private readonly string _pipeName;
        private readonly CancellationTokenSource _cts = new();
        private readonly Func<string, string, int, Task<McpReply>> _handler;
        private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public McpBridge(Func<string, string, int, Task<McpReply>> handler, string pipeName = PipeName) => (_handler, _pipeName) = (handler, pipeName);

        public void Start() => Task.Run(Loop);

        private async Task Loop()
        {
            while (!_cts.IsCancellationRequested)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(_cts.Token);
                    var s = server;
                    server = null;
                    _ = Task.Run(() => Handle(s));
                }
                catch (OperationCanceledException) { server?.Dispose(); return; }
                catch { server?.Dispose(); await Task.Delay(500); }
            }
        }

        private async Task Handle(NamedPipeServerStream pipe)
        {
            using (pipe)
            {
                McpReply reply;
                try
                {
                    using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);
                    var line = await reader.ReadLineAsync();
                    using var doc = JsonDocument.Parse(line ?? "{}");
                    var cmd = doc.RootElement.TryGetProperty("cmd", out var c) ? c.GetString() : "";
                    var mode = doc.RootElement.TryGetProperty("mode", out var m) ? m.GetString() : "region";
                    var id = doc.RootElement.TryGetProperty("id", out var n) && n.TryGetInt32(out var number) ? number : 0;
                    // Aufnahmen und Fenster müssen im UI-Thread laufen
                    reply = await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => _handler(cmd, mode, id)).Task.Unwrap();
                }
                catch (Exception ex) { Log.Error("MCP-Anfrage", ex); reply = McpReply.Fail("Glut: " + ex.Message); }

                try
                {
                    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(reply, Json) + "\n");
                    await pipe.WriteAsync(bytes);
                    await pipe.FlushAsync();
                    pipe.WaitForPipeDrain();
                }
                catch { /* Client hat schon aufgelegt */ }
            }
        }

        public void Dispose() => _cts.Cancel();
    }
}
