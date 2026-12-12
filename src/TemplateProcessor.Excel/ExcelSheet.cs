using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Xl = DocumentFormat.OpenXml.Spreadsheet;

namespace TemplateProcessor.Excel
{

    internal sealed class ExcelSheet
    {
        private static readonly Regex NoteShape = new Regex(@"<v:shape\b.*?</v:shape>",
            RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex NoteAnchor = new Regex(@"<x:Anchor>([^<]*)</x:Anchor>", RegexOptions.Compiled);
        private static readonly Regex ReferenceAttribute = new Regex("ref=\"([A-Z]+[0-9]+)\"", RegexOptions.Compiled);
        private const string ThreadedCommentRelationship = "/threadedComment";

        private readonly WorksheetPart _part;

        public ExcelSheet(WorksheetPart part)
        {
            _part = part;
        }

        private Xl.Worksheet Worksheet => _part.Worksheet;

        private Xl.SheetData Data => Worksheet.GetFirstChild<Xl.SheetData>();

        public void Save()
        {
            Worksheet.Save();
            _part.WorksheetCommentsPart?.Comments?.Save();
        }

        public void SetTabSelected(bool selected)
        {
            var views = Worksheet.SheetViews?.Elements<Xl.SheetView>() ?? Enumerable.Empty<Xl.SheetView>();
            foreach (var view in views)
            {
                view.TabSelected = selected ? new BooleanValue(true) : null;
            }
        }

        public void RewriteFormulas(Func<string, string> rewrite)
        {
            foreach (var formula in Data.Descendants<Xl.CellFormula>().Where(f => !string.IsNullOrEmpty(f.Text)))
            {
                formula.Text = rewrite(formula.Text);
            }
        }

        #region Клітинки

        public static CellAddress AddressOf(Xl.Cell cell)
        {
            return CellAddress.Parse(cell.CellReference.Value);
        }

        public IEnumerable<Xl.Cell> Cells(CellRange range)
        {
            return Data.Elements<Xl.Row>()
                .Where(row => row.RowIndex.Value >= range.First.Row && row.RowIndex.Value <= range.Last.Row)
                .SelectMany(row => row.Elements<Xl.Cell>())
                .Where(cell => range.Contains(AddressOf(cell)))
                .ToList();
        }

        public Xl.Cell FindCell(CellAddress address)
        {
            return FindRow(address.Row)?.Elements<Xl.Cell>().FirstOrDefault(cell => AddressOf(cell).Column == address.Column);
        }

        private Xl.Row FindRow(int index)
        {
            return Data.Elements<Xl.Row>().FirstOrDefault(row => row.RowIndex.Value == index);
        }

        private Xl.Cell EnsureCell(CellAddress address)
        {
            var existing = FindCell(address);
            if (existing != null)
            {
                return existing;
            }
            var row = EnsureRow(address.Row);
            var cell = new Xl.Cell { CellReference = address.ToString() };
            var next = row.Elements<Xl.Cell>().FirstOrDefault(c => AddressOf(c).Column > address.Column);
            if (next != null)
            {
                next.InsertBeforeSelf(cell);
            }
            else
            {
                row.Append(cell);
            }
            row.Spans = null;
            return cell;
        }

        private Xl.Row EnsureRow(int index)
        {
            var existing = FindRow(index);
            if (existing != null)
            {
                return existing;
            }
            var row = new Xl.Row { RowIndex = (uint)index };
            var next = Data.Elements<Xl.Row>().FirstOrDefault(r => r.RowIndex.Value > index);
            if (next != null)
            {
                next.InsertBeforeSelf(row);
            }
            else
            {
                Data.Append(row);
            }
            return row;
        }

        private static Xl.Cell CopyCell(Xl.Cell source, int columnOffset, int rowOffset)
        {
            var copy = (Xl.Cell)source.CloneNode(true);
            copy.CellReference = AddressOf(source).Offset(columnOffset, rowOffset).ToString();
            var formula = copy.CellFormula;
            if (formula == null)
            {
                return copy;
            }
            if (string.IsNullOrEmpty(formula.Text))
            {
                copy.CellFormula = null;
                return copy;
            }
            formula.FormulaType = null;
            formula.Reference = null;
            formula.SharedIndex = null;
            formula.Text = ExcelFormula.Copy(formula.Text, columnOffset, rowOffset);
            copy.CellValue = null;
            return copy;
        }

        private static void SortCellsByColumn(Xl.Row row)
        {
            var cells = row.Elements<Xl.Cell>().OrderBy(cell => AddressOf(cell).Column).ToList();
            foreach (var cell in cells)
            {
                cell.Remove();
            }
            row.Append(cells);
            row.Spans = null;
        }

        #endregion

        #region Рядки

        public void InsertRowCopies(int templateRow, int copies)
        {
            if (copies <= 0)
            {
                return;
            }
            ShiftAfter(ExcelAxis.Rows, CellRange.Row(templateRow), copies);
            var template = FindRow(templateRow);
            if (template == null)
            {
                return;
            }
            var previous = template;
            for (var offset = 1; offset <= copies; offset++)
            {
                var copy = CopyRow(template, offset);
                previous.InsertAfterSelf(copy);
                previous = copy;
                CopyMerges(CellRange.Row(templateRow), 0, offset);
            }
        }

        private static Xl.Row CopyRow(Xl.Row template, int rowOffset)
        {
            var copy = (Xl.Row)template.CloneNode(false);
            copy.RowIndex = (uint)(template.RowIndex.Value + rowOffset);
            copy.Append(template.Elements<Xl.Cell>().Select(cell => CopyCell(cell, 0, rowOffset)));
            return copy;
        }

        #endregion

        #region Вставка колонок

        public void InsertColumnCopies(int firstColumn, int width, int copies)
        {
            if (copies <= 0)
            {
                return;
            }
            var template = CellRange.Columns(firstColumn, firstColumn + width - 1);
            ShiftAfter(ExcelAxis.Columns, template, width * copies);
            foreach (var row in Data.Elements<Xl.Row>())
            {
                var templateCells = row.Elements<Xl.Cell>().Where(cell => template.Contains(AddressOf(cell))).ToList();
                for (var copy = 1; copy <= copies; copy++)
                {
                    row.Append(templateCells.Select(cell => CopyCell(cell, copy * width, 0)).ToList());
                }
                SortCellsByColumn(row);
            }
            for (var copy = 1; copy <= copies; copy++)
            {
                CopyMerges(template, copy * width, 0);
                CopyColumnWidths(template.First.Column, template.Last.Column, copy * width);
            }
        }

        #endregion

        #region Копіювання діапазону

        public void CopyRange(CellRange source, int columnOffset)
        {
            foreach (var cell in Cells(source))
            {
                var target = EnsureCell(AddressOf(cell).Offset(columnOffset, 0));
                target.InsertBeforeSelf(CopyCell(cell, columnOffset, 0));
                target.Remove();
            }
            CopyMerges(source, columnOffset, 0);
        }

        #endregion

        #region Зсув після вставки

        private void ShiftAfter(ExcelAxis axis, CellRange template, int count)
        {
            var after = template.Last.Coordinate(axis);
            ShiftCells(axis, after, count);
            ShiftFormulas(axis, template, count);
            ShiftMerges(axis, after, count);
            ShiftValidationsAndFormatting(axis, after, count);
            ShiftComments(axis, after, count);
            if (axis == ExcelAxis.Columns)
            {
                ShiftColumnWidths(after, count);
            }
            Worksheet.SheetDimension = null;
        }

        private void ShiftCells(ExcelAxis axis, int after, int count)
        {
            foreach (var row in Data.Elements<Xl.Row>())
            {
                if (axis == ExcelAxis.Rows && row.RowIndex.Value > after)
                {
                    row.RowIndex = (uint)(row.RowIndex.Value + count);
                }
                foreach (var cell in row.Elements<Xl.Cell>())
                {
                    cell.CellReference = AddressOf(cell).ShiftedForInsert(axis, after, count).ToString();
                }
                if (axis == ExcelAxis.Columns)
                {
                    row.Spans = null;
                }
            }
        }

        private void ShiftFormulas(ExcelAxis axis, CellRange template, int count)
        {
            var after = template.Last.Coordinate(axis);
            foreach (var cell in Data.Descendants<Xl.Cell>().Where(c => c.CellFormula != null))
            {
                var formula = cell.CellFormula;
                var isTemplateCell = template.Contains(AddressOf(cell));
                if (!string.IsNullOrEmpty(formula.Text))
                {
                    formula.Text = ExcelFormula.ShiftForInsert(formula.Text, axis, after, count, !isTemplateCell);
                }
                if (formula.Reference != null)
                {
                    formula.Reference = ExcelFormula.ShiftForInsert(formula.Reference.Value, axis, after, count, false);
                }
                cell.CellValue = null;
            }
        }

        private void ShiftValidationsAndFormatting(ExcelAxis axis, int after, int count)
        {
            foreach (var validation in Worksheet.Descendants<Xl.DataValidation>())
            {
                validation.SequenceOfReferences = ShiftAreas(validation.SequenceOfReferences, axis, after, count);
            }
            foreach (var formatting in Worksheet.Elements<Xl.ConditionalFormatting>())
            {
                formatting.SequenceOfReferences = ShiftAreas(formatting.SequenceOfReferences, axis, after, count);
            }
        }

        private static ListValue<StringValue> ShiftAreas(ListValue<StringValue> areas, ExcelAxis axis, int after, int count)
        {
            if (areas == null)
            {
                return null;
            }
            var shifted = areas.Items
                .Select(area => ShiftArea(area.Value, axis, after, count))
                .Where(area => area != null)
                .Select(area => new StringValue(area));
            return new ListValue<StringValue>(shifted);
        }

        private static string ShiftArea(string area, ExcelAxis axis, int after, int count)
        {
            CellRange range;
            if (!CellRange.TryParse(area, out range))
            {
                return area;
            }
            var shifted = range.ShiftedForInsert(axis, after, count, true);
            return shifted.IsInsideSheet ? shifted.ToString() : null;
        }

        #endregion

        #region Об'єднані клітинки

        private IEnumerable<Xl.MergeCell> MergedCells()
        {
            return Worksheet.Elements<Xl.MergeCells>().SelectMany(list => list.Elements<Xl.MergeCell>()).ToList();
        }

        private void ShiftMerges(ExcelAxis axis, int after, int count)
        {
            foreach (var merge in MergedCells())
            {
                CellRange range;
                if (CellRange.TryParse(merge.Reference.Value, out range))
                {
                    merge.Reference = range.ShiftedForInsert(axis, after, count, false).ToString();
                }
            }
        }

        private void CopyMerges(CellRange source, int columnOffset, int rowOffset)
        {
            var mergeList = Worksheet.Elements<Xl.MergeCells>().FirstOrDefault();
            if (mergeList == null)
            {
                return;
            }
            var copies = new List<Xl.MergeCell>();
            foreach (var merge in MergedCells())
            {
                CellRange range;
                if (CellRange.TryParse(merge.Reference.Value, out range) && source.Contains(range))
                {
                    copies.Add(new Xl.MergeCell { Reference = range.Offset(columnOffset, rowOffset).ToString() });
                }
            }
            mergeList.Append(copies);
            mergeList.Count = (uint)mergeList.Elements<Xl.MergeCell>().Count();
        }

        #endregion

        #region Ширини колонок

        private const double DefaultColumnWidth = 8.43;

        public List<CellRange> MergedRanges()
        {
            var ranges = new List<CellRange>();
            foreach (var merge in MergedCells())
            {
                CellRange range;
                if (CellRange.TryParse(merge.Reference.Value, out range) && !range.First.Equals(range.Last))
                {
                    ranges.Add(range);
                }
            }
            return ranges;
        }

        public double ColumnWidth(int column)
        {
            Xl.Column width;
            var defaultWidth = Worksheet.SheetFormatProperties?.DefaultColumnWidth?.Value ?? DefaultColumnWidth;
            return ReadColumnWidths().TryGetValue(column, out width) ? width.Width?.Value ?? defaultWidth : defaultWidth;
        }

        public void WidenColumns(IReadOnlyDictionary<int, double> requiredWidths)
        {
            if (requiredWidths.Count == 0)
            {
                return;
            }
            if (Worksheet.GetFirstChild<Xl.Columns>() == null)
            {
                Worksheet.InsertBefore(new Xl.Columns(), Data);
            }
            var defaultWidth = Worksheet.SheetFormatProperties?.DefaultColumnWidth?.Value ?? DefaultColumnWidth;
            var widths = ReadColumnWidths();
            foreach (var pair in requiredWidths)
            {
                Xl.Column column;
                if (!widths.TryGetValue(pair.Key, out column))
                {
                    column = new Xl.Column { Min = (uint)pair.Key, Max = (uint)pair.Key, Width = defaultWidth };
                    widths[pair.Key] = column;
                }
                if (column.Hidden?.Value == true || pair.Value <= (column.Width?.Value ?? defaultWidth))
                {
                    continue;
                }
                column.Width = Math.Round(pair.Value, 2);
                column.CustomWidth = true;
            }
            WriteColumnWidths(widths);
        }

        private void ShiftColumnWidths(int after, int count)
        {
            var shifted = new SortedDictionary<int, Xl.Column>();
            foreach (var pair in ReadColumnWidths())
            {
                var column = pair.Key > after ? pair.Key + count : pair.Key;
                if (column <= CellRange.MaxColumn)
                {
                    shifted[column] = pair.Value;
                }
            }
            WriteColumnWidths(shifted);
        }

        private void CopyColumnWidths(int firstColumn, int lastColumn, int columnOffset)
        {
            var widths = ReadColumnWidths();
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                Xl.Column width;
                if (widths.TryGetValue(column, out width))
                {
                    widths[column + columnOffset] = (Xl.Column)width.CloneNode(true);
                }
            }
            WriteColumnWidths(widths);
        }

        private SortedDictionary<int, Xl.Column> ReadColumnWidths()
        {
            var widths = new SortedDictionary<int, Xl.Column>();
            var columns = Worksheet.GetFirstChild<Xl.Columns>();
            if (columns == null)
            {
                return widths;
            }
            foreach (var column in columns.Elements<Xl.Column>())
            {
                for (var index = (int)column.Min.Value; index <= column.Max.Value; index++)
                {
                    widths[index] = (Xl.Column)column.CloneNode(true);
                }
            }
            return widths;
        }

        private void WriteColumnWidths(SortedDictionary<int, Xl.Column> widths)
        {
            var columns = Worksheet.GetFirstChild<Xl.Columns>();
            if (columns == null)
            {
                return;
            }
            columns.RemoveAllChildren();
            Xl.Column current = null;
            foreach (var pair in widths)
            {
                if (current != null && current.Max.Value + 1 == pair.Key && LookTheSame(current, pair.Value))
                {
                    current.Max = (uint)pair.Key;
                    continue;
                }
                current = (Xl.Column)pair.Value.CloneNode(true);
                current.Min = (uint)pair.Key;
                current.Max = (uint)pair.Key;
                columns.Append(current);
            }
        }

        private static bool LookTheSame(Xl.Column first, Xl.Column second)
        {
            return first.Width?.Value == second.Width?.Value
                && first.Style?.Value == second.Style?.Value
                && first.Hidden?.Value == second.Hidden?.Value
                && first.CustomWidth?.Value == second.CustomWidth?.Value
                && first.OutlineLevel?.Value == second.OutlineLevel?.Value;
        }

        #endregion

        #region Коментарі

        private void ShiftComments(ExcelAxis axis, int after, int count)
        {
            var commentList = _part.WorksheetCommentsPart?.Comments?.CommentList;
            if (commentList != null)
            {
                foreach (var comment in commentList.Elements<Xl.Comment>())
                {
                    comment.Reference = CellAddress.Parse(comment.Reference.Value).ShiftedForInsert(axis, after, count).ToString();
                }
            }
            foreach (var notes in _part.VmlDrawingParts)
            {
                ReplacePartText(notes, text => NoteShape.Replace(text, shape => ShiftNoteShape(shape.Value, axis, after, count)));
            }
            foreach (var threaded in _part.Parts.Select(p => p.OpenXmlPart).Where(IsThreadedComments).ToList())
            {
                ReplacePartText(threaded, text => ReferenceAttribute.Replace(text,
                    match => $"ref=\"{CellAddress.Parse(match.Groups[1].Value).ShiftedForInsert(axis, after, count)}\""));
            }
        }

        private static bool IsThreadedComments(OpenXmlPart part)
        {
            return part.RelationshipType.EndsWith(ThreadedCommentRelationship, StringComparison.Ordinal);
        }

        private static string ShiftNoteShape(string shape, ExcelAxis axis, int after, int count)
        {
            var tag = axis == ExcelAxis.Rows ? "Row" : "Column";
            var position = new Regex($@"<x:{tag}>(\d+)</x:{tag}>");
            var match = position.Match(shape);
            var zeroBasedToOneBased = 1;
            if (!match.Success || int.Parse(match.Groups[1].Value) + zeroBasedToOneBased <= after)
            {
                return shape;
            }
            shape = position.Replace(shape, m => $"<x:{tag}>{int.Parse(m.Groups[1].Value) + count}</x:{tag}>");
            return NoteAnchor.Replace(shape, m => $"<x:Anchor>{ShiftNoteAnchor(m.Groups[1].Value, axis, count)}</x:Anchor>");
        }

        private static string ShiftNoteAnchor(string anchor, ExcelAxis axis, int count)
        {
            var values = anchor.Split(',').Select(value => int.Parse(value.Trim(), CultureInfo.InvariantCulture)).ToArray();
            var shiftedIndexes = axis == ExcelAxis.Rows ? new[] { 2, 6 } : new[] { 0, 4 };
            foreach (var index in shiftedIndexes)
            {
                values[index] += count;
            }
            return string.Join(", ", values);
        }

        private static void ReplacePartText(OpenXmlPart part, Func<string, string> replace)
        {
            string text;
            using (var reader = new StreamReader(part.GetStream(FileMode.Open, FileAccess.Read)))
            {
                text = reader.ReadToEnd();
            }
            using (var writer = new StreamWriter(part.GetStream(FileMode.Create, FileAccess.Write), new UTF8Encoding(false)))
            {
                writer.Write(replace(text));
            }
        }

        #endregion
    }
}
