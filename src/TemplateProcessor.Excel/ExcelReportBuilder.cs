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

    public sealed class ExcelReportBuilder
    {
        private const double MaxAutoFitWidth = 100;

        private readonly SpreadsheetDocument _document;
        private readonly ExcelCellContent _content;
        private readonly Dictionary<string, ExcelSheet> _sheets;

        private ExcelReportBuilder(SpreadsheetDocument document)
        {
            _document = document;
            _content = new ExcelCellContent(document.WorkbookPart);
            _sheets = SheetElements().ToDictionary(
                sheet => sheet.Name.Value,
                sheet => new ExcelSheet((WorksheetPart)WorkbookPart.GetPartById(sheet.Id.Value)));
        }

        private WorkbookPart WorkbookPart => _document.WorkbookPart;

        private Xl.Workbook Workbook => WorkbookPart.Workbook;

        #region Відкриття і збереження

        public static byte[] Build(byte[] template, Action<ExcelReportBuilder> fill)
        {
            using (var stream = new MemoryStream())
            {
                stream.Write(template, 0, template.Length);
                using (var document = SpreadsheetDocument.Open(stream, true))
                {
                    var builder = new ExcelReportBuilder(document);
                    fill(builder);
                    builder.ClearUnusedKeys();
                    builder.Save();
                }
                return stream.ToArray();
            }
        }

        private void Save()
        {
            RequestRecalculationOnOpen();
            foreach (var sheet in _sheets.Values)
            {
                sheet.Save();
            }
            _content.Save();
            Workbook.Save();
        }

        private void RequestRecalculationOnOpen()
        {
            if (WorkbookPart.CalculationChainPart != null)
            {
                WorkbookPart.DeletePart(WorkbookPart.CalculationChainPart);
            }
            if (Workbook.CalculationProperties == null)
            {
                Workbook.CalculationProperties = new Xl.CalculationProperties();
            }
            Workbook.CalculationProperties.FullCalculationOnLoad = true;
        }

        #endregion

        #region Аркуші

        public bool HasSheet(string sheetName)
        {
            return _sheets.ContainsKey(sheetName);
        }

        public void DeleteSheet(string sheetName)
        {
            var sheets = SheetElements();
            var sheet = sheets.FirstOrDefault(s => s.Name.Value == sheetName);
            if (sheet == null)
            {
                return;
            }
            var part = WorkbookPart.GetPartById(sheet.Id.Value);
            sheet.Remove();
            WorkbookPart.DeletePart(part);
            _sheets.Remove(sheetName);
            RemoveDefinedNamesOf(sheetName, sheets.IndexOf(sheet));
            SelectFirstVisibleSheet();
        }

        public void RenameSheet(string sheetName, string newName)
        {
            var sheet = SheetElements().FirstOrDefault(s => s.Name.Value == sheetName);
            if (sheet == null)
            {
                return;
            }
            if (_sheets.ContainsKey(newName))
            {
                throw new InvalidOperationException($"Аркуш «{newName}» уже є в шаблоні.");
            }
            sheet.Name = newName;
            var editor = _sheets[sheetName];
            _sheets.Remove(sheetName);
            _sheets[newName] = editor;
            foreach (var definedName in DefinedNames())
            {
                definedName.Text = RenameSheetReferences(definedName.Text, sheetName, newName);
            }
            foreach (var other in _sheets.Values)
            {
                other.RewriteFormulas(formula => RenameSheetReferences(formula, sheetName, newName));
            }
        }

        private List<Xl.Sheet> SheetElements()
        {
            return Workbook.Sheets.Elements<Xl.Sheet>().ToList();
        }

        private List<Xl.DefinedName> DefinedNames()
        {
            return Workbook.DefinedNames?.Elements<Xl.DefinedName>().ToList() ?? new List<Xl.DefinedName>();
        }

        private void RemoveDefinedNamesOf(string sheetName, int sheetPosition)
        {
            foreach (var definedName in DefinedNames())
            {
                var localSheetPosition = definedName.LocalSheetId?.Value;
                if (localSheetPosition == (uint)sheetPosition || ReferencesSheet(definedName.Text, sheetName))
                {
                    definedName.Remove();
                }
                else if (localSheetPosition > (uint)sheetPosition)
                {
                    definedName.LocalSheetId = localSheetPosition.Value - 1;
                }
            }
            if (Workbook.DefinedNames != null && !Workbook.DefinedNames.HasChildren)
            {
                Workbook.DefinedNames.Remove();
            }
        }

        private void SelectFirstVisibleSheet()
        {
            var sheets = SheetElements();
            var firstVisible = sheets.FirstOrDefault(s => s.State == null || s.State.Value == Xl.SheetStateValues.Visible);
            if (firstVisible == null)
            {
                return;
            }
            foreach (var sheet in sheets)
            {
                _sheets[sheet.Name.Value].SetTabSelected(sheet == firstVisible);
            }
            var view = Workbook.BookViews?.GetFirstChild<Xl.WorkbookView>();
            if (view != null)
            {
                view.ActiveTab = (uint)sheets.IndexOf(firstVisible);
                view.FirstSheet = 0U;
            }
        }

        private void ShiftDefinedNames(string sheetName, ExcelAxis axis, int after, int count)
        {
            if (count <= 0)
            {
                return;
            }
            foreach (var definedName in DefinedNames())
            {
                definedName.Text = ShiftSheetReferences(definedName.Text, sheetName, axis, after, count);
            }
        }

        private static string ShiftSheetReferences(string text, string sheetName, ExcelAxis axis, int after, int count)
        {
            foreach (var sheetPrefix in new[] { QuotedSheetName(sheetName) + "!", sheetName + "!" })
            {
                var reference = new Regex(Regex.Escape(sheetPrefix) + @"(\$?[A-Z]{1,3}\$?\d+(?::\$?[A-Z]{1,3}\$?\d+)?)");
                text = reference.Replace(text, match =>
                    sheetPrefix + ExcelFormula.ShiftForInsert(match.Groups[1].Value, axis, after, count, true));
            }
            return text;
        }

        private static bool ReferencesSheet(string text, string sheetName)
        {
            return text.Contains(QuotedSheetName(sheetName) + "!") || text.Contains(sheetName + "!");
        }

        private static string RenameSheetReferences(string text, string oldName, string newName)
        {
            var newReference = QuotedSheetName(newName) + "!";
            return text.Replace(QuotedSheetName(oldName) + "!", newReference).Replace(oldName + "!", newReference);
        }

        private static string QuotedSheetName(string sheetName)
        {
            return "'" + sheetName.Replace("'", "''") + "'";
        }

        #endregion

        #region Ключі

        public void ReplaceKeys(IReadOnlyDictionary<string, object> values)
        {
            foreach (var sheet in _sheets.Values)
            {
                ReplaceKeys(sheet, CellRange.Everything, values);
            }
        }

        public void ReplaceKeys(string sheetName, IReadOnlyDictionary<string, object> values)
        {
            ExcelSheet sheet;
            if (_sheets.TryGetValue(sheetName, out sheet))
            {
                ReplaceKeys(sheet, CellRange.Everything, values);
            }
        }

        /// <summary>
        /// Автор приміток, які ставлять значення <see cref="ExcelCellValue"/>. Excel показує його жирним
        /// першим рядком примітки. null або порожній — примітка без автора.
        /// </summary>
        public string NoteAuthor { get; set; }

        private void ReplaceKeys(ExcelSheet sheet, CellRange range, IReadOnlyDictionary<string, object> values)
        {
            var cells = sheet.Cells(range).ToList();
            foreach (var pair in values.Where(pair => pair.Value is IList))
            {
                SpreadListOverKeyCells(sheet, cells, pair.Key, (IList)pair.Value);
            }
            foreach (var cell in cells)
            {
                ReplaceKeys(sheet, cell, values);
            }
        }

        private void ReplaceKeys(ExcelSheet sheet, Xl.Cell cell, IReadOnlyDictionary<string, object> values)
        {
            var note = _content.ReplaceKeys(cell, values);
            if (note != null)
            {
                sheet.SetNote(ExcelSheet.AddressOf(cell), NoteAuthor, note);
            }
        }

        private void SpreadListOverKeyCells(ExcelSheet sheet, IEnumerable<Xl.Cell> cells, string key, IList items)
        {
            var index = 0;
            foreach (var cell in cells.Where(c => _content.ContainsKey(c, key)))
            {
                var item = index < items.Count ? items[index] : null;
                ReplaceKeys(sheet, cell, new Dictionary<string, object> { [key] = item });
                index++;
            }
        }

        /// <summary>
        /// Розширює колонки під текст заповнених клітинок (не більше ніж до 100 символів). Колонки не звужуються.
        /// </summary>
        public void AutoFitColumns()
        {
            var measurer = new TextMeasurer(_content.DefaultFont());
            foreach (var sheet in _sheets.Values)
            {
                var merged = sheet.MergedRanges();
                var widths = new Dictionary<int, double>();
                foreach (var cell in sheet.Cells(CellRange.Everything).Where(_content.WasFilled))
                {
                    var text = _content.DisplayText(cell);
                    if (string.IsNullOrEmpty(text))
                    {
                        continue;
                    }
                    var address = ExcelSheet.AddressOf(cell);
                    var column = address.Column;
                    var style = _content.TextStyleOf(cell);
                    var width = measurer.ColumnWidth(text, style.Font, style.Indent);
                    var mergeIndex = merged.FindIndex(range => range.Contains(address));
                    if (mergeIndex >= 0)
                    {
                        var range = merged[mergeIndex];
                        column = range.Last.Column;
                        for (var other = range.First.Column; other < range.Last.Column; other++)
                        {
                            width -= sheet.ColumnWidth(other);
                        }
                    }
                    width = Math.Min(MaxAutoFitWidth, width);
                    double current;
                    if (!widths.TryGetValue(column, out current) || width > current)
                    {
                        widths[column] = width;
                    }
                }
                sheet.WidenColumns(widths);
            }
        }

        /// <summary>
        /// Підбирає висоту рядків із заповненими клітинками, зокрема об'єднаними. Текст переноситься лише там, де
        /// в шаблоні ввімкнено «Перенести текст». Задана вручну висота лишається, якщо тексту її вистачає.
        /// Викликайте після заповнення і після <see cref="AutoFitColumns"/>: висота залежить від ширини колонок.
        /// </summary>
        public void AutoFitRows()
        {
            var measurer = new TextMeasurer(_content.DefaultFont());
            foreach (var sheet in _sheets.Values)
            {
                new RowHeightFitter(sheet, _content, measurer).Fit();
            }
        }

        private void ClearUnusedKeys()
        {
            foreach (var cell in _sheets.Values.SelectMany(sheet => sheet.Cells(CellRange.Everything)))
            {
                _content.ClearKeys(cell);
            }
        }

        #endregion

        #region Таблиці

        public void FillDown(string sheetName, string anchorKey, IReadOnlyList<IReadOnlyDictionary<string, object>> rows)
        {
            FillDown(sheetName, anchorKey, rows, false);
        }

        /// <summary>
        /// Як <see cref="FillDown(string, string, IReadOnlyList{IReadOnlyDictionary{string, object}})"/>, але коли
        /// рядків немає і <paramref name="removeTemplateRowWhenEmpty"/> = true, рядок-зразок видаляється, а все нижче
        /// піднімається (діапазони формул стискаються).
        /// </summary>
        public void FillDown(string sheetName, string anchorKey, IReadOnlyList<IReadOnlyDictionary<string, object>> rows,
            bool removeTemplateRowWhenEmpty)
        {
            ExcelSheet sheet;
            CellAddress anchor;
            if (!TryFindKey(sheetName, anchorKey, out sheet, out anchor))
            {
                return;
            }
            var templateRow = anchor.Row;
            if (rows.Count == 0 && removeTemplateRowWhenEmpty)
            {
                sheet.DeleteRow(templateRow);
                ShiftDefinedNamesForDelete(sheetName, templateRow, 1);
                return;
            }
            sheet.InsertRowCopies(templateRow, rows.Count - 1);
            ShiftDefinedNames(sheetName, ExcelAxis.Rows, templateRow, rows.Count - 1);
            for (var index = 0; index < rows.Count; index++)
            {
                ReplaceKeys(sheet, CellRange.Row(templateRow + index), rows[index]);
            }
        }

        public void FillDownGroups(string sheetName, string anchorKey,
            IReadOnlyList<IReadOnlyList<IReadOnlyDictionary<string, object>>> groups, IReadOnlyCollection<string> groupKeys)
        {
            FillDownGroups(sheetName, anchorKey, groups, groupKeys, false);
        }

        /// <summary>
        /// Заповнює рядок-зразок групами рядків (наприклад, компанія і її власники). Клітинки з ключами
        /// <paramref name="groupKeys"/> належать групі: значення береться з першого рядка групи, а клітинка
        /// (разом зі своїм горизонтальним об'єднанням у рядку-зразку) об'єднується по всіх рядках групи.
        /// Група без рядків займає один рядок.
        /// </summary>
        public void FillDownGroups(string sheetName, string anchorKey,
            IReadOnlyList<IReadOnlyList<IReadOnlyDictionary<string, object>>> groups, IReadOnlyCollection<string> groupKeys,
            bool removeTemplateRowWhenEmpty)
        {
            ExcelSheet sheet;
            CellAddress anchor;
            if (!TryFindKey(sheetName, anchorKey, out sheet, out anchor))
            {
                return;
            }
            var spans = GroupColumnSpans(sheet, anchor.Row, groupKeys);
            var rows = new List<IReadOnlyDictionary<string, object>>();
            var sizes = new List<int>();
            foreach (var group in groups)
            {
                var groupRows = group.Count == 0 ? new[] { (IReadOnlyDictionary<string, object>)new Dictionary<string, object>() } : group.ToArray();
                for (var index = 0; index < groupRows.Length; index++)
                {
                    rows.Add(index == 0 ? groupRows[0] : WithoutGroupValues(groupRows[index], groupKeys));
                }
                sizes.Add(groupRows.Length);
            }
            FillDown(sheetName, anchorKey, rows, removeTemplateRowWhenEmpty);
            var start = anchor.Row;
            foreach (var size in sizes)
            {
                foreach (var span in spans)
                {
                    sheet.Merge(CellRange.Between(span.First.Column, start, span.Last.Column, start + size - 1));
                }
                start += size;
            }
        }

        private List<CellRange> GroupColumnSpans(ExcelSheet sheet, int row, IReadOnlyCollection<string> groupKeys)
        {
            var merges = sheet.MergedRanges();
            var spans = new List<CellRange>();
            foreach (var cell in sheet.Cells(CellRange.Row(row)).Where(c => groupKeys.Any(key => _content.ContainsKey(c, key))))
            {
                var address = ExcelSheet.AddressOf(cell);
                var merge = merges.FirstOrDefault(range => range.Contains(address) && range.First.Row == row && range.Last.Row == row);
                spans.Add(merge.Equals(default(CellRange)) ? new CellRange(address, address) : merge);
            }
            return spans;
        }

        private static IReadOnlyDictionary<string, object> WithoutGroupValues(IReadOnlyDictionary<string, object> row,
            IReadOnlyCollection<string> groupKeys)
        {
            var values = row.ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var key in groupKeys)
            {
                values[key] = null;
            }
            return values;
        }

        private void ShiftDefinedNamesForDelete(string sheetName, int first, int count)
        {
            foreach (var definedName in DefinedNames())
            {
                foreach (var sheetPrefix in new[] { QuotedSheetName(sheetName) + "!", sheetName + "!" })
                {
                    var reference = new Regex(Regex.Escape(sheetPrefix) + @"(\$?[A-Z]{1,3}\$?\d+(?::\$?[A-Z]{1,3}\$?\d+)?)");
                    definedName.Text = reference.Replace(definedName.Text, match =>
                    {
                        var shifted = ExcelFormula.ShiftForDelete(match.Groups[1].Value, ExcelAxis.Rows, first, count);
                        return shifted == "#REF!" ? sheetPrefix + "#REF!" : sheetPrefix + shifted;
                    });
                }
            }
        }

        public void FillAcross(string sheetName, string anchorKey, IReadOnlyList<IReadOnlyDictionary<string, object>> columns)
        {
            ExcelSheet sheet;
            CellAddress anchor;
            if (!TryFindKey(sheetName, anchorKey, out sheet, out anchor))
            {
                return;
            }
            var template = new CellRange(anchor, new CellAddress(anchor.Column, LastFilledRowBelow(sheet, anchor)));
            EnsureFreeColumns(sheetName, sheet, template, columns.Count);
            for (var index = 1; index < columns.Count; index++)
            {
                sheet.CopyRange(template, index);
            }
            for (var index = 0; index < columns.Count; index++)
            {
                ReplaceKeys(sheet, template.Offset(index, 0), columns[index]);
            }
        }

        public void RepeatColumnBlock(string sheetName, string anchorKey, int width, int count)
        {
            ExcelSheet sheet;
            CellAddress anchor;
            if (TryFindKey(sheetName, anchorKey, out sheet, out anchor))
            {
                sheet.InsertColumnCopies(anchor.Column, width, count - 1);
                ShiftDefinedNames(sheetName, ExcelAxis.Columns, anchor.Column + width - 1, width * (count - 1));
            }
        }

        private void EnsureFreeColumns(string sheetName, ExcelSheet sheet, CellRange template, int count)
        {
            for (var index = 1; index < count; index++)
            {
                if (!sheet.Cells(template.Offset(index, 0)).All(_content.IsEmpty))
                {
                    throw new InvalidOperationException(
                        $"Аркуш «{sheetName}»: потрібно колонок {count}, а в шаблоні місця на {index}.");
                }
            }
        }

        #endregion

        #region Пошук

        private bool TryFindKey(string sheetName, string key, out ExcelSheet sheet, out CellAddress address)
        {
            address = new CellAddress();
            if (!_sheets.TryGetValue(sheetName, out sheet))
            {
                return false;
            }
            var cell = sheet.Cells(CellRange.Everything).FirstOrDefault(c => _content.ContainsKey(c, key));
            if (cell == null)
            {
                return false;
            }
            address = ExcelSheet.AddressOf(cell);
            return true;
        }

        private int LastFilledRowBelow(ExcelSheet sheet, CellAddress start)
        {
            var row = start.Row;
            while (!_content.IsEmpty(sheet.FindCell(new CellAddress(start.Column, row + 1))))
            {
                row++;
            }
            return row;
        }

        #endregion
    }
}
