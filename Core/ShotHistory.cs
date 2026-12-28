using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Glut.Views;

namespace Glut.Core
{
    /// <summary>Ein Screenshot im Verlauf. Solange ein Editor offen ist, zählt dessen aktueller Stand.</summary>
    public sealed class Shot
    {
        private BitmapSource _image;

        public int Id { get; init; }
        public DateTime At { get; init; }
        public EditorWindow Editor { get; internal set; }

        /// <summary>Bild mit allen Schwärzungen und Markierungen. Nur im UI-Thread abfragen.</summary>
        public BitmapSource Image
        {
            get
            {
                if (Editor != null) Store(Editor.Flatten(commitText: false));
                return _image;
            }
            internal set => Store(value);
        }

        /// <summary>Erkannter Text für die Suche, null = noch nicht gelesen. Gilt nur für genau dieses Bild.</summary>
        private string _text;

        /// <summary>Ein neuer Stand verwirft den gelesenen Text, damit die Suche nichts findet, was inzwischen geschwärzt ist.</summary>
        private void Store(BitmapSource img)
        {
            if (!ReferenceEquals(_image, img)) _text = null;
            _image = img;
        }

        /// <summary>Text im Bild. Wird erst beim Suchen gelesen und nur im Arbeitsspeicher gemerkt.</summary>
        internal async Task<string> ReadText()
        {
            var img = Image;
            if (_text != null) return _text;
            var text = Ocr.ToText(await Ocr.RecognizeAsync(img));
            if (IsStored(img)) _text = text;
            return text;
        }

        internal bool IsStored(BitmapSource img) => ReferenceEquals(_image, img);
        internal long Bytes => 4L * _image.PixelWidth * _image.PixelHeight;
    }

    /// <summary>
    /// Die letzten Screenshots, neueste zuerst. Liegt nur im Arbeitsspeicher und wird nie auf die Festplatte geschrieben.
    /// Nur im UI-Thread benutzen.
    /// </summary>
    public sealed class ShotHistory
    {
        /// <summary>Obergrenze für den Speicher, unabhängig von der Anzahl (ein 4K-Bild braucht rund 33 MB).</summary>
        internal const long MaxBytes = 400_000_000;

        private readonly List<Shot> _shots = new();
        private int _nextId = 1;

        public event Action Changed;

        public IReadOnlyList<Shot> Shots => _shots;
        public Shot Latest => _shots.FirstOrDefault();
        public Shot Find(int id) => _shots.FirstOrDefault(s => s.Id == id);

        /// <summary>
        /// Macht ein Bild zum neuesten Eintrag. Gehört es schon zu einem Eintrag (gleicher Editor oder dasselbe Bild),
        /// wird dieser aktualisiert, damit kein ungeschwärztes Original daneben stehen bleibt.
        /// </summary>
        public void Add(BitmapSource img, EditorWindow editor, int limit)
        {
            if (!img.IsFrozen) img.Freeze();
            var shot = (editor == null ? null : _shots.FirstOrDefault(s => s.Editor == editor))
                ?? _shots.FirstOrDefault(s => s.Editor == null && s.IsStored(img))
                ?? new Shot { Id = _nextId++, At = DateTime.Now };
            shot.Image = img;
            shot.Editor = editor;
            _shots.Remove(shot);
            _shots.Insert(0, shot);
            Trim(limit);
            Changed?.Invoke();
        }

        /// <summary>Der Editor schließt: seinen letzten Stand behalten, nicht das unbearbeitete Original.</summary>
        public void Release(EditorWindow editor)
        {
            var shot = _shots.FirstOrDefault(s => s.Editor == editor);
            if (shot == null) return;
            _ = shot.Image; // übernimmt den aktuellen Stand
            shot.Editor = null;
            Changed?.Invoke();
        }

        public void ApplyLimit(int limit)
        {
            if (Trim(limit)) Changed?.Invoke();
        }

        /// <summary>Entfernt Einträge. Was gerade in einem Editor offen ist, bleibt.</summary>
        public void Remove(IEnumerable<int> ids)
        {
            var set = ids.ToHashSet();
            if (_shots.RemoveAll(s => s.Editor == null && set.Contains(s.Id)) > 0) Changed?.Invoke();
        }

        /// <summary>Entfernt die ältesten Einträge über der Grenze. Der neueste und offene Editoren bleiben immer.</summary>
        private bool Trim(int limit)
        {
            bool removed = false;
            for (int i = _shots.Count - 1; i > 0 && (_shots.Count > Math.Max(1, limit) || _shots.Sum(s => s.Bytes) > MaxBytes); i--)
                if (_shots[i].Editor == null) { _shots.RemoveAt(i); removed = true; }
            return removed;
        }
    }
}
