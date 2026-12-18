using System;
using System.Linq;

namespace TemplateProcessor.Excel
{

    /// <summary>
    /// Оцінює ширину колонки Excel за текстом без растеризації шрифту.
    /// Ширини символів наближено взято з Calibri 11 (цифра ≈ 7 px) і масштабовано за розміром шрифту,
    /// тому результат приблизний: назва шрифту не враховується.
    /// </summary>
    internal sealed class TextMeasurer
    {
        private const double ExcelCellPadding = 5;
        private const double SafetyPixels = 3;
        private const double ReferenceFontSize = 11;
        private const double ReferenceDigitWidth = 7;
        private const double BoldFactor = 1.08;

        private readonly double _maxDigitWidth;

        public TextMeasurer(TextFont defaultFont)
        {
            _maxDigitWidth = Math.Max(1, Math.Round(ReferenceDigitWidth * Scale(defaultFont)));
        }

        public double ColumnWidth(string text, TextFont font)
        {
            var pixels = text.Split('\n').Max(line => Measure(line, font));
            return Math.Ceiling((pixels + ExcelCellPadding + SafetyPixels) / _maxDigitWidth * 256) / 256;
        }

        private static double Measure(string text, TextFont font)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }
            var pixels = text.Sum(CharWidth) * Scale(font);
            return font.Bold ? pixels * BoldFactor : pixels;
        }

        private static double Scale(TextFont font)
        {
            return font.Size > 0 ? font.Size / ReferenceFontSize : 1;
        }

        private static double CharWidth(char c)
        {
            switch (c)
            {
                case '\r':
                    return 0;
                case ' ': case 'i': case 'l': case 'j': case '.': case ',': case ':': case ';':
                case '!': case '|': case '\'':
                    return 3;
                case 'f': case 't': case 'r': case 'I': case '(': case ')': case '[': case ']':
                case '{': case '}': case '"': case '/': case '\\': case '-':
                    return 4;
                case 'm': case 'w':
                    return 11;
                case 'M': case 'W': case '%': case '@':
                    return 13;
                case 'ш': case 'щ': case 'ж': case 'ю': case 'м': case 'ы':
                    return 10;
                case 'Ш': case 'Щ': case 'Ж': case 'Ю': case 'М': case 'Ы':
                    return 12;
            }
            if (char.IsDigit(c) || (c >= 'a' && c <= 'z'))
            {
                return 7;
            }
            if (c >= 'A' && c <= 'Z')
            {
                return 8;
            }
            if (c >= '\u0400' && c <= '\u04FF')
            {
                return char.IsUpper(c) ? 9 : 7;
            }
            if (IsWide(c))
            {
                return 14;
            }
            return 8;
        }

        private static bool IsWide(char c)
        {
            return (c >= '\u1100' && c <= '\u115F')
                || (c >= '\u2E80' && c <= '\uA4CF')
                || (c >= '\uAC00' && c <= '\uD7A3')
                || (c >= '\uF900' && c <= '\uFAFF')
                || (c >= '\uFF00' && c <= '\uFF60')
                || (c >= '\uFFE0' && c <= '\uFFE6');
        }
    }
}
