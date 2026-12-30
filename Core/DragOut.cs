using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>
    /// Bilder mit der Maus in andere Programme ziehen. Die erwarten eine Datei, deshalb liegt beim Ziehen kurz eine
    /// im Temp-Ordner. Sie verschwindet nach zehn Minuten, beim Beenden oder spätestens beim nächsten Start.
    /// </summary>
    public static class DragOut
    {
        private static readonly string Root = Path.Combine(Path.GetTempPath(), "Glut-Ziehen");
        private static readonly TimeSpan Keep = TimeSpan.FromMinutes(10), KeepUnused = TimeSpan.FromMinutes(1);
        private static readonly List<string> Folders = new();

        /// <summary>Wurde die Maus weit genug bewegt, dass es kein Klick mehr ist?</summary>
        public static bool IsDrag(Point from, Point to) =>
            Math.Abs(to.X - from.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(to.Y - from.Y) >= SystemParameters.MinimumVerticalDragDistance;

        /// <summary>Startet das Ziehen und wartet, bis losgelassen wird. true = ein Programm hat die Bilder angenommen.</summary>
        public static bool Start(DependencyObject source, IReadOnlyList<(BitmapSource Image, DateTime At)> images, AppSettings settings)
        {
            var (folder, files) = Write(images, settings);
            var effect = DragDropEffects.None;
            var preview = new Views.DragPreview(images[0].Image, images.Count);
            void Follow(object s, RoutedEventArgs e) => preview.Follow();
            QueryContinueDragEventHandler onContinue = Follow;
            GiveFeedbackEventHandler onFeedback = Follow;
            try
            {
                Mouse.Capture(null);
                preview.Show();
                DragDrop.AddQueryContinueDragHandler(source, onContinue);
                DragDrop.AddGiveFeedbackHandler(source, onFeedback);
                effect = DragDrop.DoDragDrop(source, Data(files), DragDropEffects.Copy);
            }
            finally
            {
                DragDrop.RemoveQueryContinueDragHandler(source, onContinue);
                DragDrop.RemoveGiveFeedbackHandler(source, onFeedback);
                preview.Close();
                _ = DeleteLater(folder, effect == DragDropEffects.None ? KeepUnused : Keep);
            }
            return effect != DragDropEffects.None;
        }

        internal static (string Folder, List<string> Files) Write(IReadOnlyList<(BitmapSource Image, DateTime At)> images, AppSettings settings)
        {
            var folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            lock (Folders) Folders.Add(folder);
            var files = new List<string>();
            try
            {
                foreach (var (image, at) in images)
                {
                    var path = Views.EditorWindow.FreePath(Path.Combine(folder, FileNames.For(settings, at)), null);
                    File.WriteAllBytes(path, Img.Encode(image, ImageFiles.Clean(settings.Format), settings.JpegQuality));
                    files.Add(path);
                }
            }
            catch { Delete(folder); throw; }
            return (folder, files);
        }

        internal static DataObject Data(List<string> files)
        {
            var list = new StringCollection();
            list.AddRange(files.ToArray());
            var data = new DataObject();
            data.SetFileDropList(list);
            return data;
        }

        private static async Task DeleteLater(string folder, TimeSpan delay)
        {
            await Task.Delay(delay);
            Delete(folder);
        }

        internal static void Delete(string folder)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                lock (Folders) Folders.Remove(folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* noch in Benutzung → beim Beenden oder nächsten Start */ }
        }

        /// <summary>Beim Beenden: alles löschen, was dieses Glut angelegt hat.</summary>
        public static void DeleteAll()
        {
            string[] all;
            lock (Folders) all = Folders.ToArray();
            foreach (var folder in all) Delete(folder);
        }

        /// <summary>Beim Start: Reste, etwa nach einem Absturz. Nur alte, falls gerade ein anderes Glut läuft.</summary>
        public static void DeleteLeftovers()
        {
            try
            {
                if (!Directory.Exists(Root)) return;
                foreach (var folder in Directory.GetDirectories(Root))
                    if (Guid.TryParseExact(Path.GetFileName(folder), "N", out _) && DateTime.UtcNow - Directory.GetCreationTimeUtc(folder) > Keep) Delete(folder);
            }
            catch (Exception ex) { Log.Error("Aufräumen nach dem Ziehen", ex); }
        }
    }
}
