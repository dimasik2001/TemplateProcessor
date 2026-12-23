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

    internal sealed class ExcelCellContent
    {
        private static readonly Regex Key = new Regex(@"\{([a-z0-9_]+)\}", RegexOptions.Compiled);
        private static readonly Regex QuotedOrBracketedFormatPart = new Regex("\"[^\"]*\"|\\[[^\\]]*\\]", RegexOptions.Compiled);
        private static readonly Regex DateFormatLetter = new Regex("[dmy]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private const uint ShortDateFormatId = 14;
        private const string DateTextFormat = "dd.MM.yyyy";

        private readonly Xl.Stylesheet _stylesheet;
        private readonly List<string> _sharedStrings;
        private readonly Dictionary<uint, uint> _dateStyles = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, CellTextStyle> _textStyles = new Dictionary<uint, CellTextStyle>();
        private readonly HashSet<Xl.Cell> _filledCells = new HashSet<Xl.Cell>();

        public ExcelCellContent(WorkbookPart workbook)
        {
            _stylesheet = workbook.WorkbookStylesPart?.Stylesheet;
            _sharedStrings = workbook.SharedStringTablePart?.SharedStringTable?
                .Elements<Xl.SharedStringItem>().Select(item => item.InnerText).ToList() ?? new List<string>();
        }

        public void Save()
        {
            _stylesheet?.Save();
        }

        #region Читання

        public string ReadText(Xl.Cell cell)
        {
            if (cell.DataType?.Value == Xl.CellValues.SharedString)
            {
                int index;
                return int.TryParse(cell.CellValue?.Text, out index) && index < _sharedStrings.Count ? _sharedStrings[index] : null;
            }
            if (cell.DataType?.Value == Xl.CellValues.InlineString)
            {
                return cell.InlineString?.InnerText;
            }
            return cell.CellValue?.Text;
        }

        public bool IsEmpty(Xl.Cell cell)
        {
            return cell == null || (cell.CellFormula == null && string.IsNullOrEmpty(ReadText(cell)));
        }

        public bool ContainsKey(Xl.Cell cell, string key)
        {
            var text = ReadTextWithKeys(cell);
            return text != null && text.Contains("{" + key + "}");
        }

        private string ReadTextWithKeys(Xl.Cell cell)
        {
            if (cell.CellFormula != null)
            {
                return null;
            }
            var text = ReadText(cell);
            return text != null && Key.IsMatch(text) ? text : null;
        }

        #endregion

        #region Ключі

        /// <summary>
        /// Замінює ключі клітинки значеннями. Повертає текст примітки, яку треба поставити на клітинку
        /// (значення <see cref="ExcelCellValue"/> з приміткою і непорожнім значенням), або null.
        /// </summary>
        public string ReplaceKeys(Xl.Cell cell, IReadOnlyDictionary<string, object> values)
        {
            var text = ReadTextWithKeys(cell);
            if (text == null)
            {
                return null;
            }
            var onlyKey = Key.Match(text);
            object value;
            if (onlyKey.Length == text.Length && values.TryGetValue(onlyKey.Groups[1].Value, out value))
            {
                Write(cell, value);
                _filledCells.Add(cell);
                return NoteOf(value);
            }
            var notes = new List<string>();
            var replaced = Key.Replace(text, match =>
            {
                if (!values.TryGetValue(match.Groups[1].Value, out value))
                {
                    return match.Value;
                }
                var note = NoteOf(value);
                if (note != null)
                {
                    notes.Add(note);
                }
                return FormatAsText(value);
            });
            if (replaced == text)
            {
                return null;
            }
            Write(cell, replaced);
            _filledCells.Add(cell);
            return notes.Count == 0 ? null : string.Join("\n\n", notes.Distinct());
        }

        private static string NoteOf(object value)
        {
            return value is ExcelCellValue cellValue && cellValue.HasNote ? cellValue.Note : null;
        }

        public void ClearKeys(Xl.Cell cell)
        {
            var text = ReadTextWithKeys(cell);
            if (text == null)
            {
                return;
            }
            var rest = Key.Replace(text, string.Empty);
            Write(cell, string.IsNullOrWhiteSpace(rest) ? null : rest);
        }

        private static string FormatAsText(object value)
        {
            value = ExcelCellValue.Unwrap(value);
            if (value is DateTime date)
            {
                return date.ToString(DateTextFormat, CultureInfo.InvariantCulture);
            }
            return Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
        }

        #endregion

        #region Запис

        public void Write(Xl.Cell cell, object value)
        {
            value = ExcelCellValue.Unwrap(value);
            cell.CellValue = null;
            cell.InlineString = null;
            cell.DataType = null;
            if (value == null)
            {
                return;
            }
            if (value is ExcelCellFormula formula)
            {
                WriteFormula(cell, formula);
            }
            else if (value is DateTime date)
            {
                WriteDate(cell, date);
            }
            else if (value is bool flag)
            {
                cell.DataType = Xl.CellValues.Boolean;
                cell.CellValue = new Xl.CellValue(flag ? "1" : "0");
            }
            else if (IsNumber(value))
            {
                cell.CellValue = new Xl.CellValue(Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                WriteText(cell, value.ToString());
            }
        }

        private static void WriteFormula(Xl.Cell cell, ExcelCellFormula formula)
        {
            var row = CellAddress.Parse(cell.CellReference.Value).Row.ToString(CultureInfo.InvariantCulture);
            cell.CellFormula = new Xl.CellFormula(formula.Text.Replace(ExcelCellFormula.RowToken, row));
        }

        private void WriteDate(Xl.Cell cell, DateTime date)
        {
            if (_stylesheet != null)
            {
                cell.StyleIndex = DateStyleFor(cell.StyleIndex?.Value ?? 0);
            }
            cell.CellValue = new Xl.CellValue(date.ToOADate().ToString(CultureInfo.InvariantCulture));
        }

        private static void WriteText(Xl.Cell cell, string text)
        {
            if (text.Length == 0)
            {
                return;
            }
            cell.DataType = Xl.CellValues.InlineString;
            cell.InlineString = new Xl.InlineString(new Xl.Text(text) { Space = SpaceProcessingModeValues.Preserve });
        }

        private static bool IsNumber(object value)
        {
            return value is byte || value is short || value is int || value is long
                || value is float || value is double || value is decimal;
        }

        #endregion

        #region Ширина тексту

        public bool WasFilled(Xl.Cell cell)
        {
            return _filledCells.Contains(cell);
        }

        public TextFont DefaultFont()
        {
            return ReadFont(_stylesheet?.Fonts?.Elements<Xl.Font>().FirstOrDefault());
        }

        public TextFont FontOf(Xl.Cell cell)
        {
            var fonts = _stylesheet?.Fonts?.Elements<Xl.Font>().ToList();
            if (fonts == null || fonts.Count == 0)
            {
                return DefaultFont();
            }
            var fontId = (int)Math.Min(CellFormatOf(cell)?.FontId?.Value ?? 0, (uint)fonts.Count - 1);
            return ReadFont(fonts[fontId]);
        }

        public CellTextStyle TextStyleOf(Xl.Cell cell)
        {
            var index = cell.StyleIndex?.Value ?? 0;
            CellTextStyle style;
            if (!_textStyles.TryGetValue(index, out style))
            {
                var format = CellFormatOf(cell);
                var alignment = format?.Alignment;
                style = new CellTextStyle(FontOf(cell), alignment?.WrapText?.Value ?? false, (int)(alignment?.Indent?.Value ?? 0),
                    NumberFormatCode(format?.NumberFormatId?.Value ?? 0));
                _textStyles[index] = style;
            }
            return style;
        }

        public bool IsText(Xl.Cell cell)
        {
            var type = cell.DataType?.Value;
            return type == Xl.CellValues.InlineString || type == Xl.CellValues.SharedString || type == Xl.CellValues.String;
        }

        private static TextFont ReadFont(Xl.Font font)
        {
            return new TextFont(
                font?.FontName?.Val?.Value ?? "Calibri",
                font?.FontSize?.Val?.Value ?? 11,
                font?.Bold != null && (font.Bold.Val == null || font.Bold.Val.Value),
                font?.Italic != null && (font.Italic.Val == null || font.Italic.Val.Value));
        }

        public string DisplayText(Xl.Cell cell)
        {
            if (cell.CellFormula != null)
            {
                return null;
            }
            if (IsText(cell))
            {
                return ReadText(cell);
            }
            if (cell.DataType?.Value == Xl.CellValues.Boolean)
            {
                return "FALSE";
            }
            var raw = cell.CellValue?.Text;
            decimal number;
            if (string.IsNullOrEmpty(raw) || !decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            {
                return raw;
            }
            return ExcelNumberFormat.Format(number, TextStyleOf(cell).NumberFormat);
        }

        private string NumberFormatCode(uint numberFormatId)
        {
            var custom = _stylesheet?.NumberingFormats?.Elements<Xl.NumberingFormat>()
                .FirstOrDefault(format => format.NumberFormatId?.Value == numberFormatId)?.FormatCode?.Value;
            return string.IsNullOrEmpty(custom) ? ExcelNumberFormat.BuiltInCode(numberFormatId) : custom;
        }

        private Xl.CellFormat CellFormatOf(Xl.Cell cell)
        {
            var formats = _stylesheet?.CellFormats?.Elements<Xl.CellFormat>().ToList();
            if (formats == null || formats.Count == 0)
            {
                return null;
            }
            var index = (int)Math.Min(cell.StyleIndex?.Value ?? 0, (uint)formats.Count - 1);
            return formats[index];
        }

        #endregion

        #region Формати дат

        private uint DateStyleFor(uint styleIndex)
        {
            uint dateStyle;
            if (_dateStyles.TryGetValue(styleIndex, out dateStyle))
            {
                return dateStyle;
            }
            var cellFormats = _stylesheet.CellFormats;
            var formats = cellFormats.Elements<Xl.CellFormat>().ToList();
            var source = formats[(int)Math.Min(styleIndex, (uint)formats.Count - 1)];
            if (IsDateFormat(source.NumberFormatId?.Value ?? 0))
            {
                dateStyle = styleIndex;
            }
            else
            {
                var dateFormat = (Xl.CellFormat)source.CloneNode(true);
                dateFormat.NumberFormatId = ShortDateFormatId;
                dateFormat.ApplyNumberFormat = true;
                cellFormats.Append(dateFormat);
                cellFormats.Count = (uint)formats.Count + 1;
                dateStyle = (uint)formats.Count;
            }
            _dateStyles[styleIndex] = dateStyle;
            return dateStyle;
        }

        private bool IsDateFormat(uint numberFormatId)
        {
            var isBuiltInDate = (numberFormatId >= 14 && numberFormatId <= 22) || (numberFormatId >= 45 && numberFormatId <= 47);
            if (isBuiltInDate)
            {
                return true;
            }
            var custom = _stylesheet?.NumberingFormats?.Elements<Xl.NumberingFormat>()
                .FirstOrDefault(format => format.NumberFormatId?.Value == numberFormatId);
            if (custom == null)
            {
                return false;
            }
            var code = QuotedOrBracketedFormatPart.Replace(custom.FormatCode?.Value ?? string.Empty, string.Empty);
            return DateFormatLetter.IsMatch(code);
        }

        #endregion
    }
}
