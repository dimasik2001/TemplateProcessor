using System;
using System.Collections.Generic;
using System.Linq;
using Xl = DocumentFormat.OpenXml.Spreadsheet;

namespace TemplateProcessor.Excel
{

    /// <summary>
    /// Підбирає висоту рядків аркуша, у яких є заповнені клітинки. Для звичайних клітинок збережена в шаблоні
    /// висота прибирається, і Excel сам підбирає її під час відкриття. Об'єднані клітинки Excel не враховує,
    /// тому для них висота рахується тут.
    /// </summary>
    internal sealed class RowHeightFitter
    {
        private const double MaxRowHeight = 409.5;

        private readonly ExcelSheet _sheet;
        private readonly ExcelCellContent _content;
        private readonly TextMeasurer _measurer;
        private readonly double _standardHeight;
        private readonly double _standardColumnWidth;
        private readonly Dictionary<int, double> _columnWidths;
        private readonly Dictionary<CellAddress, CellRange> _merges = new Dictionary<CellAddress, CellRange>();
        private readonly Dictionary<int, Xl.Row> _rows;

        public RowHeightFitter(ExcelSheet sheet, ExcelCellContent content, TextMeasurer measurer)
        {
            _sheet = sheet;
            _content = content;
            _measurer = measurer;
            _standardHeight = sheet.StandardRowHeight ?? 0;
            if (!sheet.HasFixedStandardRowHeight)
            {
                _standardHeight = Math.Max(_standardHeight, measurer.LineHeight(content.DefaultFont()));
            }
            _standardColumnWidth = sheet.StandardColumnWidth;
            _columnWidths = sheet.VisibleColumnWidths();
            _rows = sheet.Rows.ToDictionary(row => (int)row.RowIndex.Value);
            foreach (var range in sheet.MergedRanges())
            {
                _merges[range.First] = range;
            }
        }

        public void Fit()
        {
            var tallMerges = new List<KeyValuePair<CellRange, double>>();
            foreach (var row in _rows.Values.Where(row => !IsHidden(row)))
            {
                var filled = false;
                var textHeight = 0.0;
                var ownHeight = _standardHeight;
                var mergedHeight = 0.0;
                foreach (var cell in row.Elements<Xl.Cell>())
                {
                    var wasFilled = _content.WasFilled(cell);
                    filled |= wasFilled;
                    CellRange merge;
                    var isMerged = _merges.TryGetValue(ExcelSheet.AddressOf(cell), out merge);
                    var height = HeightOf(cell, isMerged ? merge : (CellRange?)null);
                    if (isMerged && merge.First.Row != merge.Last.Row)
                    {
                        if (wasFilled)
                        {
                            tallMerges.Add(new KeyValuePair<CellRange, double>(merge, height));
                        }
                        continue;
                    }
                    if (isMerged)
                    {
                        mergedHeight = Math.Max(mergedHeight, height);
                    }
                    else
                    {
                        ownHeight = Math.Max(ownHeight, height);
                    }
                    if (!_content.IsEmpty(cell))
                    {
                        textHeight = Math.Max(textHeight, height);
                    }
                }
                if (filled)
                {
                    FitRow(row, textHeight, ownHeight, mergedHeight);
                }
            }
            foreach (var merge in tallMerges.OrderBy(pair => pair.Key.Last.Row))
            {
                FitLastRow(merge.Key, merge.Value);
            }
        }

        private void FitRow(Xl.Row row, double textHeight, double ownHeight, double mergedHeight)
        {
            if (row.CustomHeight?.Value == true && row.Height?.Value >= textHeight)
            {
                return;
            }
            if (mergedHeight > ownHeight)
            {
                SetHeight(row, mergedHeight);
                return;
            }
            row.Height = _sheet.HasFixedStandardRowHeight ? Math.Min(MaxRowHeight, ownHeight) : (double?)null;
            row.CustomHeight = null;
        }

        /// <summary>Чого бракує вертикально об'єднаній клітинці, додається до її останнього рядка.</summary>
        private void FitLastRow(CellRange merge, double height)
        {
            for (var index = merge.First.Row; index < merge.Last.Row; index++)
            {
                height -= CurrentHeight(index);
            }
            if (height <= CurrentHeight(merge.Last.Row))
            {
                return;
            }
            Xl.Row last;
            if (!_rows.TryGetValue(merge.Last.Row, out last))
            {
                last = _sheet.EnsureRow(merge.Last.Row);
                _rows[merge.Last.Row] = last;
            }
            if (!IsHidden(last))
            {
                SetHeight(last, height);
            }
        }

        private static void SetHeight(Xl.Row row, double height)
        {
            row.Height = Math.Min(MaxRowHeight, height);
            row.CustomHeight = true;
        }

        private double CurrentHeight(int index)
        {
            Xl.Row row;
            if (!_rows.TryGetValue(index, out row))
            {
                return _standardHeight;
            }
            if (IsHidden(row))
            {
                return 0;
            }
            return row.Height?.Value ?? row.Elements<Xl.Cell>()
                .Where(cell => !_merges.ContainsKey(ExcelSheet.AddressOf(cell)))
                .Aggregate(_standardHeight, (height, cell) => Math.Max(height, HeightOf(cell, null)));
        }

        private double HeightOf(Xl.Cell cell, CellRange? merge)
        {
            var style = _content.TextStyleOf(cell);
            var text = style.Wrap && _content.IsText(cell) ? _content.DisplayText(cell) : null;
            if (string.IsNullOrEmpty(text))
            {
                return _measurer.LineHeight(style.Font);
            }
            var first = merge?.First.Column ?? ExcelSheet.AddressOf(cell).Column;
            var last = merge?.Last.Column ?? first;
            var pixels = 0;
            for (var column = first; column <= last; column++)
            {
                double width;
                pixels += _measurer.ColumnPixels(_columnWidths.TryGetValue(column, out width) ? width : _standardColumnWidth);
            }
            return pixels == 0 ? _standardHeight : _measurer.WrappedHeight(text, style.Font, pixels, style.Indent);
        }

        private static bool IsHidden(Xl.Row row)
        {
            return row.Hidden?.Value == true;
        }
    }
}
