using System;
using System.Collections;
using System.Collections.Generic;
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
            ExpandSharedFormulas();
        }

        /// <summary>
        /// Спільні формули (t="shared": повний текст лише в головній клітинці, решта посилаються на неї через si)
        /// розгортаються у звичайні. Інакше копія рядка лишається без формул, а видалення рядка з головною
        /// клітинкою ламає всю групу.
        /// </summary>
        private void ExpandSharedFormulas()
        {
            var shared = Data?.Descendants<Xl.Cell>()
                .Where(cell => cell.CellFormula?.FormulaType?.Value == Xl.CellFormulaValues.Shared && cell.CellFormula.SharedIndex != null)
                .ToList();
            if (shared == null || shared.Count == 0)
            {
                return;
            }
            var masters = shared
                .Where(cell => !string.IsNullOrEmpty(cell.CellFormula.Text))
                .GroupBy(cell => cell.CellFormula.SharedIndex.Value)
                .ToDictionary(group => group.Key, group => group.First());
            foreach (var cell in shared)
            {
                var formula = cell.CellFormula;
                Xl.Cell master;
                if (!masters.TryGetValue(formula.SharedIndex.Value, out master))
                {
                    continue;
                }
                if (cell != master)
                {
                    var from = AddressOf(master);
                    var to = AddressOf(cell);
                    formula.Text = ExcelFormula.ExpandShared(master.CellFormula.Text, to.Column - from.Column, to.Row - from.Row);
                }
            }
            foreach (var cell in shared.Where(c => masters.ContainsKey(c.CellFormula.SharedIndex.Value)))
            {
                cell.CellFormula.FormulaType = null;
                cell.CellFormula.SharedIndex = null;
                cell.CellFormula.Reference = null;
            }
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

        public Xl.Row EnsureRow(int index)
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

        /// <summary>
        /// Видаляє рядок і піднімає все, що нижче: клітинки, формули (діапазони стискаються, посилання на
        /// видалений рядок стають #REF!), об'єднання, валідації, умовне форматування і примітки.
        /// </summary>
        public void DeleteRow(int row)
        {
            FindRow(row)?.Remove();
            RemoveMergesInside(CellRange.Row(row));
            RemoveNotesIn(row);
            ShiftCellsForDelete(row, 1);
            ShiftFormulasForDelete(row, 1);
            ShiftMergesForDelete(row, 1);
            ShiftValidationsAndFormattingForDelete(row, 1);
            ShiftCommentsForDelete(row, 1);
            Worksheet.SheetDimension = null;
        }

        private void ShiftCellsForDelete(int first, int count)
        {
            foreach (var row in Data.Elements<Xl.Row>().Where(r => r.RowIndex.Value > first))
            {
                row.RowIndex = (uint)(row.RowIndex.Value - count);
                foreach (var cell in row.Elements<Xl.Cell>())
                {
                    cell.CellReference = AddressOf(cell).Offset(0, -count).ToString();
                }
            }
        }

        private void ShiftFormulasForDelete(int first, int count)
        {
            foreach (var cell in Data.Descendants<Xl.Cell>().Where(c => c.CellFormula != null))
            {
                var formula = cell.CellFormula;
                if (!string.IsNullOrEmpty(formula.Text))
                {
                    formula.Text = ExcelFormula.ShiftForDelete(formula.Text, ExcelAxis.Rows, first, count);
                }
                if (formula.Reference != null)
                {
                    CellRange range;
                    formula.Reference = CellRange.TryParse(formula.Reference.Value, out range)
                        && range.TryShiftForDelete(ExcelAxis.Rows, first, count, out range)
                        ? range.ToString()
                        : null;
                }
                cell.CellValue = null;
            }
        }

        private void ShiftValidationsAndFormattingForDelete(int first, int count)
        {
            RewriteRuleFormulas(formula => ExcelFormula.ShiftForDelete(formula, ExcelAxis.Rows, first, count));
            foreach (var validation in Worksheet.Descendants<Xl.DataValidation>().ToList())
            {
                validation.SequenceOfReferences = ShiftAreasForDelete(validation.SequenceOfReferences, first, count);
                if (validation.SequenceOfReferences != null && !validation.SequenceOfReferences.Items.Any())
                {
                    var list = validation.Parent as Xl.DataValidations;
                    validation.Remove();
                    if (list != null)
                    {
                        list.Count = (uint)list.Elements<Xl.DataValidation>().Count();
                    }
                }
            }
            foreach (var formatting in Worksheet.Elements<Xl.ConditionalFormatting>().ToList())
            {
                formatting.SequenceOfReferences = ShiftAreasForDelete(formatting.SequenceOfReferences, first, count);
                if (formatting.SequenceOfReferences != null && !formatting.SequenceOfReferences.Items.Any())
                {
                    formatting.Remove();
                }
            }
        }

        private static ListValue<StringValue> ShiftAreasForDelete(ListValue<StringValue> areas, int first, int count)
        {
            if (areas == null)
            {
                return null;
            }
            var shifted = new List<StringValue>();
            foreach (var area in areas.Items)
            {
                CellRange range;
                if (!CellRange.TryParse(area.Value, out range))
                {
                    shifted.Add(new StringValue(area.Value));
                }
                else if (range.TryShiftForDelete(ExcelAxis.Rows, first, count, out range))
                {
                    shifted.Add(new StringValue(range.ToString()));
                }
            }
            return new ListValue<StringValue>(shifted);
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
            RewriteRuleFormulas(formula => ExcelFormula.ShiftForInsert(formula, axis, after, count, true));
        }

        /// <summary>
        /// Формули джерел списків (перевірка даних) і правил умовного форматування: посилання на цей самий
        /// аркуш зсуваються разом із рядками, інакше список «з'їжджає» на сусідні клітинки.
        /// </summary>
        private void RewriteRuleFormulas(Func<string, string> rewrite)
        {
            var formulas = Worksheet.Descendants<Xl.DataValidation>()
                .SelectMany(validation => validation.ChildElements.OfType<OpenXmlLeafTextElement>())
                .Concat(Worksheet.Elements<Xl.ConditionalFormatting>()
                    .SelectMany(formatting => formatting.Descendants<Xl.Formula>()));
            foreach (var formula in formulas.Where(f => !string.IsNullOrEmpty(f.Text)).ToList())
            {
                formula.Text = rewrite(formula.Text);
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

        private void ShiftMergesForDelete(int first, int count)
        {
            foreach (var merge in MergedCells())
            {
                CellRange range;
                if (!CellRange.TryParse(merge.Reference.Value, out range))
                {
                    continue;
                }
                if (range.TryShiftForDelete(ExcelAxis.Rows, first, count, out range) && !range.First.Equals(range.Last))
                {
                    merge.Reference = range.ToString();
                }
                else
                {
                    merge.Remove();
                }
            }
            UpdateMergeCount();
        }

        private void RemoveMergesInside(CellRange area)
        {
            foreach (var merge in MergedCells())
            {
                CellRange range;
                if (CellRange.TryParse(merge.Reference.Value, out range) && area.Contains(range))
                {
                    merge.Remove();
                }
            }
            UpdateMergeCount();
        }

        /// <summary>
        /// Об'єднує діапазон. Об'єднання, що лежать усередині нього (наприклад, F15:I15 у кожному рядку
        /// групи), прибираються.
        /// </summary>
        public void Merge(CellRange range)
        {
            if (range.First.Equals(range.Last))
            {
                return;
            }
            RemoveMergesInside(range);
            EnsureMergeList().Append(new Xl.MergeCell { Reference = range.ToString() });
            UpdateMergeCount();
        }

        private Xl.MergeCells EnsureMergeList()
        {
            var list = Worksheet.Elements<Xl.MergeCells>().FirstOrDefault();
            if (list != null)
            {
                return list;
            }
            list = new Xl.MergeCells();
            OpenXmlElement previous = Data;
            foreach (var element in Worksheet.ChildElements)
            {
                if (element is Xl.SheetCalculationProperties || element is Xl.SheetProtection || element is Xl.ProtectedRanges
                    || element is Xl.Scenarios || element is Xl.AutoFilter || element is Xl.SortState
                    || element is Xl.DataConsolidate || element is Xl.CustomSheetViews)
                {
                    previous = element;
                }
            }
            previous.InsertAfterSelf(list);
            return list;
        }

        private void UpdateMergeCount()
        {
            foreach (var list in Worksheet.Elements<Xl.MergeCells>().ToList())
            {
                var count = list.Elements<Xl.MergeCell>().Count();
                if (count == 0)
                {
                    list.Remove();
                }
                else
                {
                    list.Count = (uint)count;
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

        /// <summary>64 px: стандартна колонка на 8,43 символу Calibri 11 разом із полями, як її записує Excel.</summary>
        private const double DefaultColumnWidth = 9.140625;

        /// <summary>Ширина колонок, для яких у файлі немає власної.</summary>
        public double StandardColumnWidth => Worksheet.SheetFormatProperties?.DefaultColumnWidth?.Value ?? DefaultColumnWidth;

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
            return ReadColumnWidths().TryGetValue(column, out width) ? width.Width?.Value ?? StandardColumnWidth : StandardColumnWidth;
        }

        /// <summary>Ширини колонок, описаних у файлі; прихована колонка має ширину 0.</summary>
        public Dictionary<int, double> VisibleColumnWidths()
        {
            return ReadColumnWidths().ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Hidden?.Value == true ? 0 : pair.Value.Width?.Value ?? StandardColumnWidth);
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
            var defaultWidth = StandardColumnWidth;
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

        #region Висоти рядків

        public IEnumerable<Xl.Row> Rows => Data.Elements<Xl.Row>();

        /// <summary>Висота рядків, для яких у файлі немає власної, або null.</summary>
        public double? StandardRowHeight => Worksheet.SheetFormatProperties?.DefaultRowHeight?.Value;

        /// <summary>Стандартну висоту задано вручну, тож рядки без власної висоти Excel не підбирає.</summary>
        public bool HasFixedStandardRowHeight => Worksheet.SheetFormatProperties?.CustomHeight?.Value == true;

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

        private void ShiftCommentsForDelete(int first, int count)
        {
            var commentList = _part.WorksheetCommentsPart?.Comments?.CommentList;
            if (commentList != null)
            {
                foreach (var comment in commentList.Elements<Xl.Comment>())
                {
                    var address = CellAddress.Parse(comment.Reference.Value);
                    if (address.Row > first)
                    {
                        comment.Reference = address.Offset(0, -count).ToString();
                    }
                }
            }
            foreach (var notes in _part.VmlDrawingParts)
            {
                ReplacePartText(notes, text => NoteShape.Replace(text, shape => ShiftNoteShapeForDelete(shape.Value, first, count)));
            }
            foreach (var threaded in _part.Parts.Select(p => p.OpenXmlPart).Where(IsThreadedComments).ToList())
            {
                ReplacePartText(threaded, text => ReferenceAttribute.Replace(text, match =>
                {
                    var address = CellAddress.Parse(match.Groups[1].Value);
                    return address.Row > first ? $"ref=\"{address.Offset(0, -count)}\"" : match.Value;
                }));
            }
        }

        private static string ShiftNoteShapeForDelete(string shape, int first, int count)
        {
            var position = new Regex(@"<x:Row>(\d+)</x:Row>");
            var match = position.Match(shape);
            var zeroBasedToOneBased = 1;
            if (!match.Success || int.Parse(match.Groups[1].Value) + zeroBasedToOneBased <= first)
            {
                return shape;
            }
            shape = position.Replace(shape, m => $"<x:Row>{int.Parse(m.Groups[1].Value) - count}</x:Row>");
            return NoteAnchor.Replace(shape, m => $"<x:Anchor>{ShiftNoteAnchor(m.Groups[1].Value, ExcelAxis.Rows, -count)}</x:Anchor>");
        }

        /// <summary>Прибирає примітки (класичні) з клітинок рядка, який видаляється.</summary>
        private void RemoveNotesIn(int row)
        {
            var commentList = _part.WorksheetCommentsPart?.Comments?.CommentList;
            if (commentList != null)
            {
                foreach (var comment in commentList.Elements<Xl.Comment>().ToList())
                {
                    if (CellAddress.Parse(comment.Reference.Value).Row == row)
                    {
                        comment.Remove();
                    }
                }
            }
            foreach (var notes in _part.VmlDrawingParts)
            {
                ReplacePartText(notes, text => NoteShape.Replace(text, shape => NoteRow(shape.Value) == row - 1 ? string.Empty : shape.Value));
            }
        }

        private static int? NoteRow(string shape)
        {
            if (!shape.Contains("ObjectType=\"Note\""))
            {
                return null;
            }
            var match = Regex.Match(shape, @"<x:Row>(\d+)</x:Row>");
            return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : (int?)null;
        }

        private static bool IsThreadedComments(OpenXmlPart part)
        {
            return part.RelationshipType.EndsWith(ThreadedCommentRelationship, StringComparison.Ordinal);
        }

        #endregion

        #region Нові примітки

        private const string NoteShapeTypeId = "_x0000_t202";
        private static readonly Regex ShapeNumber = new Regex(@"id=""_x0000_s(\d+)""", RegexOptions.Compiled);
        private static readonly Regex IdMap = new Regex(@"<o:idmap\b[^>]*\bdata=""([^""]*)""", RegexOptions.Compiled);
        private const int ShapesPerIdMapBlock = 1024;

        /// <summary>
        /// Ставить класичну примітку (Note) на клітинку: прихована, видно при наведенні. Якщо примітка на
        /// клітинці вже є, її текст замінюється. Автор (якщо заданий) пишеться жирним першим рядком, як це робить Excel.
        /// </summary>
        public void SetNote(CellAddress address, string author, string text)
        {
            EnsureCell(address);
            var comments = EnsureComments();
            var reference = address.ToString();
            var authorId = AuthorIndex(comments, author ?? string.Empty);
            var commentText = BuildCommentText(author, text ?? string.Empty);
            var list = comments.GetFirstChild<Xl.CommentList>();
            var existing = list.Elements<Xl.Comment>().FirstOrDefault(c => c.Reference?.Value == reference);
            if (existing != null)
            {
                existing.AuthorId = authorId;
                existing.CommentText = commentText;
                return;
            }
            list.Append(new Xl.Comment(commentText) { Reference = reference, AuthorId = authorId });
            AddNoteShape(address);
        }

        private Xl.Comments EnsureComments()
        {
            var part = _part.WorksheetCommentsPart ?? _part.AddNewPart<WorksheetCommentsPart>();
            if (part.Comments == null)
            {
                part.Comments = new Xl.Comments();
            }
            var comments = part.Comments;
            if (comments.GetFirstChild<Xl.Authors>() == null)
            {
                comments.PrependChild(new Xl.Authors());
            }
            if (comments.GetFirstChild<Xl.CommentList>() == null)
            {
                comments.GetFirstChild<Xl.Authors>().InsertAfterSelf(new Xl.CommentList());
            }
            return comments;
        }

        private static uint AuthorIndex(Xl.Comments comments, string author)
        {
            var authors = comments.GetFirstChild<Xl.Authors>();
            var index = authors.Elements<Xl.Author>().TakeWhile(a => a.Text != author).Count();
            if (index == authors.Elements<Xl.Author>().Count())
            {
                authors.Append(new Xl.Author(author));
            }
            return (uint)index;
        }

        private static Xl.CommentText BuildCommentText(string author, string text)
        {
            var commentText = new Xl.CommentText();
            if (!string.IsNullOrEmpty(author))
            {
                commentText.Append(NoteRun(author + ":", true));
                text = "\n" + text;
            }
            commentText.Append(NoteRun(text, false));
            return commentText;
        }

        private static Xl.Run NoteRun(string text, bool bold)
        {
            var properties = new Xl.RunProperties();
            if (bold)
            {
                properties.Append(new Xl.Bold());
            }
            properties.Append(new Xl.FontSize { Val = 9 });
            properties.Append(new Xl.Color { Indexed = 81U });
            properties.Append(new Xl.RunFont { Val = "Tahoma" });
            properties.Append(new Xl.RunPropertyCharSet { Val = 1 });
            return new Xl.Run(properties, new Xl.Text(text) { Space = SpaceProcessingModeValues.Preserve });
        }

        private void AddNoteShape(CellAddress address)
        {
            var drawing = NotesDrawing();
            ReplacePartText(drawing, text =>
            {
                if (!text.Contains("id=\"" + NoteShapeTypeId + "\""))
                {
                    text = InsertBeforeShapes(text, NoteShapeType());
                }
                var numbers = ShapeNumber.Matches(text).Cast<Match>().Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
                var number = numbers.Count > 0 ? numbers.Max() + 1 : FirstIdMapBlock(text) * ShapesPerIdMapBlock + 1;
                var closing = text.LastIndexOf("</xml>", StringComparison.Ordinal);
                return text.Insert(closing, NoteShapeXml(number, numbers.Count + 1, address));
            });
        }

        private VmlDrawingPart NotesDrawing()
        {
            var legacy = Worksheet.GetFirstChild<Xl.LegacyDrawing>();
            if (legacy?.Id?.Value != null && _part.GetPartById(legacy.Id.Value) is VmlDrawingPart existing)
            {
                return existing;
            }
            var drawing = _part.AddNewPart<VmlDrawingPart>();
            var block = NextIdMapBlock();
            using (var writer = new StreamWriter(drawing.GetStream(FileMode.Create, FileAccess.Write), new UTF8Encoding(false)))
            {
                writer.Write("<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" " +
                    "xmlns:x=\"urn:schemas-microsoft-com:office:excel\">\r\n" +
                    $" <o:shapelayout v:ext=\"edit\">\r\n  <o:idmap v:ext=\"edit\" data=\"{block}\"/>\r\n </o:shapelayout>" +
                    NoteShapeType() + "</xml>");
            }
            InsertLegacyDrawing(new Xl.LegacyDrawing { Id = _part.GetIdOfPart(drawing) });
            return drawing;
        }

        private int NextIdMapBlock()
        {
            var workbook = _part.GetParentParts().OfType<WorkbookPart>().FirstOrDefault();
            var drawings = workbook?.WorksheetParts.SelectMany(sheet => sheet.VmlDrawingParts)
                ?? _part.VmlDrawingParts;
            var used = new List<int> { 0 };
            foreach (var drawing in drawings)
            {
                string text;
                using (var reader = new StreamReader(drawing.GetStream(FileMode.Open, FileAccess.Read)))
                {
                    text = reader.ReadToEnd();
                }
                used.AddRange(IdMapBlocks(text));
            }
            return used.Max() + 1;
        }

        private static int FirstIdMapBlock(string text)
        {
            return IdMapBlocks(text).DefaultIfEmpty(1).First();
        }

        private static IEnumerable<int> IdMapBlocks(string text)
        {
            var match = IdMap.Match(text);
            if (!match.Success)
            {
                return Enumerable.Empty<int>();
            }
            return match.Groups[1].Value.Split(',')
                .Select(part => part.Trim())
                .Where(part => part.Length > 0 && part.All(char.IsDigit))
                .Select(part => int.Parse(part, CultureInfo.InvariantCulture))
                .ToList();
        }

        private void InsertLegacyDrawing(Xl.LegacyDrawing legacy)
        {
            var next = Worksheet.ChildElements.FirstOrDefault(element =>
                element is Xl.LegacyDrawingHeaderFooter || element is Xl.Picture || element is Xl.OleObjects
                || element is Xl.Controls || element is Xl.WebPublishItems || element is Xl.TableParts
                || element is Xl.WorksheetExtensionList);
            if (next != null)
            {
                next.InsertBeforeSelf(legacy);
            }
            else
            {
                Worksheet.Append(legacy);
            }
        }

        private static string InsertBeforeShapes(string text, string fragment)
        {
            var layoutEnd = text.IndexOf("</o:shapelayout>", StringComparison.Ordinal);
            if (layoutEnd >= 0)
            {
                return text.Insert(layoutEnd + "</o:shapelayout>".Length, fragment);
            }
            var rootEnd = text.IndexOf('>', text.IndexOf("<xml", StringComparison.Ordinal));
            return text.Insert(rootEnd + 1, fragment);
        }

        private static string NoteShapeType()
        {
            return "<v:shapetype id=\"" + NoteShapeTypeId + "\" coordsize=\"21600,21600\" o:spt=\"202\" " +
                "path=\"m,l,21600r21600,l21600,xe\">\r\n  <v:stroke joinstyle=\"miter\"/>\r\n" +
                "  <v:path gradientshapeok=\"t\" o:connecttype=\"rect\"/>\r\n </v:shapetype>";
        }

        private static string NoteShapeXml(int number, int zIndex, CellAddress address)
        {
            var row = address.Row - 1;
            var column = address.Column - 1;
            // (лівий стовпець, зсув, верхній рядок, зсув, правий стовпець, зсув, нижній рядок, зсув) — праворуч від клітинки
            var anchor = string.Join(", ", column + 1, 15, row, 2, column + 4, 15, row + 6, 4);
            return $"<v:shape id=\"_x0000_s{number}\" type=\"#{NoteShapeTypeId}\" " +
                $"style='position:absolute;margin-left:0;margin-top:0;width:200pt;height:80pt;z-index:{zIndex};visibility:hidden' " +
                "fillcolor=\"#ffffe1\" o:insetmode=\"auto\">\r\n" +
                "  <v:fill color2=\"#ffffe1\"/>\r\n" +
                "  <v:shadow on=\"t\" color=\"black\" obscured=\"t\"/>\r\n" +
                "  <v:path o:connecttype=\"none\"/>\r\n" +
                "  <v:textbox style='mso-direction-alt:auto'><div style='text-align:left'></div></v:textbox>\r\n" +
                "  <x:ClientData ObjectType=\"Note\">\r\n" +
                "   <x:MoveWithCells/>\r\n   <x:SizeWithCells/>\r\n" +
                $"   <x:Anchor>{anchor}</x:Anchor>\r\n" +
                "   <x:AutoFill>False</x:AutoFill>\r\n" +
                $"   <x:Row>{row}</x:Row>\r\n   <x:Column>{column}</x:Column>\r\n" +
                "  </x:ClientData>\r\n </v:shape>";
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
