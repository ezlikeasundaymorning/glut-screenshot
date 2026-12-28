using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>
    /// Zellenansicht des Textfensters. Maßgeblich bleibt der Text: Jede Änderung wird sofort hineingeschrieben.
    /// So gelten Rückgängig, die Prüfung auf sensible Daten, Kopieren und Senden für beide Ansichten.
    /// </summary>
    public partial class TextWindow
    {
        public sealed class GridRow
        {
            public string[] Cells { get; init; }
            public bool IsHead { get; init; }
        }

        private readonly List<List<TableRow>> _sources = new(); // Stellen im Bild, nach jedem Löschen ein neuer Stand
        private readonly int? _dropped;
        private bool _writing;

        internal bool IsGrid => GridPanel.Visibility == Visibility.Visible;
        internal IReadOnlyList<GridRow> Rows => (IReadOnlyList<GridRow>)Cells.ItemsSource;

        private OcrTable.Located Current => OcrTable.Locate(Box.Text).MaxBy(t => t.Rows.Count * t.Rows[0].Length);

        internal void ShowGrid(bool on)
        {
            CommitCell();
            on = on && Current != null;
            GridPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Box.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            BtnRow.Visibility = BtnColumn.Visibility = GridPanel.Visibility;
            BtnJoin.Visibility = Box.Visibility;
            BtnGrid.Content = on ? Lang.T("als text", "as text") : Lang.T("als zellen", "as cells");
            BtnGrid.ToolTip = on ? Lang.T("Die Tabelle als Text zeigen, so wie die KI sie bekommt", "Show the table as text, the way your AI receives it") : Lang.T("Die Tabelle in Zellen zeigen und dort korrigieren", "Show the table in cells and correct it there");
            if (on) { LoadGrid(); Cells.Focus(); }
            else Box.Focus();
        }

        private void OnGrid(object sender, RoutedEventArgs e) => ShowGrid(!IsGrid);

        private void LoadGrid()
        {
            if (Current is not { } table) return;
            int width = table.Rows.Max(r => r.Length);
            var at = Position();
            Cells.ItemsSource = new ObservableCollection<GridRow>(table.Rows.Select((r, i) => new GridRow { Cells = r.Concat(Enumerable.Repeat("", width - r.Length)).ToArray(), IsHead = i == 0 }));
            if (Cells.Columns.Count != width)
            {
                Cells.Columns.Clear();
                for (int c = 0; c < width; c++)
                {
                    var text = new Style(typeof(TextBlock));
                    text.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                    var edit = new Style(typeof(TextBox), (Style)FindResource(typeof(TextBox)));
                    edit.Setters.Add(new Setter(PaddingProperty, new Thickness(4, 2, 4, 2)));
                    Cells.Columns.Add(new DataGridTextColumn { Header = ColumnName(c), Binding = new Binding($"Cells[{c}]"), MinWidth = 48, MaxWidth = 280, ElementStyle = text, EditingElementStyle = edit });
                }
            }
            Select(Math.Min(at.Row, table.Rows.Count - 1), Math.Min(at.Column, width - 1));
        }

        /// <summary>A, B … Z, AA wie in Excel.</summary>
        internal static string ColumnName(int index) => (index >= 26 ? ColumnName(index / 26 - 1) : "") + (char)('A' + index % 26);

        private (int Row, int Column) Position()
        {
            if (Cells.CurrentCell.Item is not GridRow row || Cells.CurrentCell.Column is not { DisplayIndex: >= 0 }) return (0, 0); // -1: Spalte gerade entfernt
            return (Math.Max(0, Cells.Items.IndexOf(row)), Cells.CurrentCell.Column.DisplayIndex);
        }

        internal void Select(int row, int column)
        {
            Cells.UpdateLayout(); // erst wenn die Zellen gezeichnet sind, übernehmen sie die Markierung
            Cells.ScrollIntoView(Cells.Items[row], Cells.Columns[column]);
            var cell = new DataGridCellInfo(Cells.Items[row], Cells.Columns[column]);
            Cells.SelectedCells.Clear();
            Cells.SelectedCells.Add(cell);
            Cells.CurrentCell = cell;
            ShowSource();
        }

        // ================= Ändern =================

        internal void CommitCell()
        {
            if (IsGrid) Cells.CommitEdit(DataGridEditingUnit.Row, true);
        }

        private void OnCellEdited(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit || e.EditingElement is not TextBox box || e.Row.Item is not GridRow row) return;
            SetCell(row, e.Column.DisplayIndex, box.Text);
        }

        internal void SetCell(GridRow row, int column, string value)
        {
            if (row.Cells[column] == value) return;
            row.Cells[column] = value;
            Write(Rows.Select(r => r.Cells).ToList());
        }

        /// <summary>Schreibt die Zellen in den Text zurück; Strg+Z nimmt genau diese Änderung zurück.</summary>
        private void Write(List<string[]> rows)
        {
            if (Current is not { } table) return;
            _writing = true;
            try { Put(table.Start, table.Length, OcrTable.ToMarkdown(rows)); }
            finally { _writing = false; }
        }

        private void OnDeleteRows(object sender, RoutedEventArgs e) => Delete(rows: true);
        private void OnDeleteColumns(object sender, RoutedEventArgs e) => Delete(rows: false);

        internal void Delete(bool rows)
        {
            CommitCell();
            var chosen = Cells.SelectedCells.Where(c => c.Item is GridRow).Select(c => rows ? Cells.Items.IndexOf(c.Item) : c.Column.DisplayIndex).ToHashSet();
            if (chosen.Count == 0) return;
            if (chosen.Count >= (rows ? Rows.Count : Cells.Columns.Count))
            {
                Toast.Show(Lang.T("Nicht gelöscht", "Not deleted"), Lang.T("Mindestens eine Zeile und eine Spalte müssen bleiben.", "At least one row and one column have to stay."), ToastKind.Info, 4);
                return;
            }
            T[] Keep<T>(IEnumerable<T> all) => all.Where((_, i) => !chosen.Contains(i)).ToArray();
            var source = SourceRows();
            if (source != null)
                _sources.Add(rows ? Keep(source).ToList() : source.Select(r => r with { Cells = Keep(r.Cells), Boxes = Keep(r.Boxes) }).ToList());
            Write(rows ? Keep(Rows.Select(r => r.Cells)).ToList() : Rows.Select(r => Keep(r.Cells)).ToList());
            LoadGrid();
        }

        // ================= Stelle im Bild =================

        /// <summary>Der letzte Stand, der zur Größe der Tabelle passt; nach Strg+Z also wieder der von vor dem Löschen.</summary>
        private List<TableRow> SourceRows() => Rows == null ? null : _sources.LastOrDefault(s => s.Count == Rows.Count && s[0].Cells.Length == Rows[0].Cells.Length);

        private void OnCurrentCell(object sender, EventArgs e) => ShowSource();

        private void ShowSource()
        {
            SourceImage.Source = null;
            Source.Visibility = _sources.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var (r, c) = Position();
            if (_sources.Count == 0 || Rows == null || r >= Rows.Count || c >= Rows[r].Cells.Length) return;
            SourceLabel.Text = Lang.T($"{ColumnName(c)}{r + 1} im bild:", $"{ColumnName(c)}{r + 1} in image:");
            var source = SourceRows()?[r];
            // Im Text kann jemand Zeilen umgestellt haben. Ein falscher Ausschnitt wäre schlimmer als keiner.
            if (source == null || !source.Cells.Where((v, i) => v.Length > 0 && v == Rows[r].Cells[i]).Any() || source.Boxes[c].IsEmpty)
            {
                SourceLabel.Text += Lang.T(" keine Stelle gefunden", " no matching part found");
                return;
            }
            var box = Rect.Inflate(source.Boxes[c], 10, 5);
            var crop = Img.Crop(source.Image, new Int32Rect((int)box.X, (int)box.Y, (int)Math.Ceiling(box.Width), (int)Math.Ceiling(box.Height)));
            SourceImage.Source = crop;
            SourceImage.MaxWidth = crop.PixelWidth * 2; // kleine Schrift größer zeigen, aber nicht aufblasen
            SourceImage.MaxHeight = crop.PixelHeight * 2;
        }

        // ================= Tasten =================

        /// <summary>true = die Taste gehört der Zellenansicht (oder dem Eingabefeld der Zelle).</summary>
        private bool GridKey(KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            if (ctrl && e.Key == Key.Enter) return false; // senden
            if (Keyboard.FocusedElement is TextBox) return true; // eine Zelle wird bearbeitet: Esc, Strg+Z und Strg+C wirken nur dort
            if (ctrl && e.Key == Key.Z) Box.Undo();
            else if (ctrl && e.Key == Key.Y) Box.Redo();
            else if (ctrl && e.Key == Key.C) CopySelected();
            else if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None) ClearSelected();
            else return false;
            e.Handled = true;
            return true;
        }

        internal void ClearSelected()
        {
            var chosen = Cells.SelectedCells.Where(c => c.Item is GridRow).ToList();
            if (chosen.All(c => ((GridRow)c.Item).Cells[c.Column.DisplayIndex].Length == 0)) return;
            foreach (var c in chosen) ((GridRow)c.Item).Cells[c.Column.DisplayIndex] = "";
            Write(Rows.Select(r => r.Cells).ToList());
            LoadGrid();
        }

        /// <summary>Die ausgewählten Zellen als kleine Tabelle, null = keine. Eine einzelne Zelle ist einfacher Text.</summary>
        internal string SelectedMarkdown()
        {
            var chosen = Cells.SelectedCells.Where(c => c.Item is GridRow).Select(c => (Row: Cells.Items.IndexOf(c.Item), Column: c.Column.DisplayIndex)).ToHashSet();
            if (chosen.Count == 0) return null;
            var columns = chosen.Select(c => c.Column).Distinct().Order().ToList();
            return OcrTable.ToMarkdown(chosen.Select(c => c.Row).Distinct().Order().Select(r => columns.Select(c => chosen.Contains((r, c)) ? Rows[r].Cells[c] : "").ToArray()).ToList());
        }

        private void CopySelected()
        {
            try
            {
                if (SelectedMarkdown() is not { } markdown) return;
                if (Cells.SelectedCells.Count > 1) CopyTable(markdown);
                else if (OcrTable.Locate(markdown)[0].Rows[0][0] is { Length: > 0 } single) PrivateClipboard.Retry(() => Clipboard.SetText(single));
            }
            catch (Exception ex) { Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6); }
        }
    }
}
