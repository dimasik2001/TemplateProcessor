using System;
using System.Linq;

namespace TemplateProcessor.Excel
{

    /// <summary>
    /// Рахує ширину колонки і висоту рядка Excel за текстом, без System.Drawing: ширини символів дає
    /// <see cref="FontMetrics"/>. Масштаб екрана наперед невідомий, тому береться більша з двох ширин тексту —
    /// екранної для 100% і пропорційної, — щоб текст уміщався за будь-якого.
    /// </summary>
    internal sealed class TextMeasurer
    {
        private const double PixelsPerPoint = 96.0 / 72;
        private const double DefaultFontSize = 11;
        private const int AutoFitPixels = 2;
        private const int SpacesPerIndent = 3;

        private readonly int _maxDigitWidth;
        private readonly int _cellPadding;
        private readonly int _indentWidth;

        public TextMeasurer(TextFont defaultFont)
        {
            var metrics = FontMetrics.For(defaultFont);
            var pixels = ScreenPixels(defaultFont);
            // Ширину колонки Excel множить на ширину цифри стандартного шрифту. Якщо шрифт невідомий (Aptos Narrow),
            // береться вузька цифра — пів кегля: колонка вийде трохи ширшою, але не завузькою.
            _maxDigitWidth = Math.Max(1, FontMetrics.IsKnown(defaultFont)
                ? "0123456789".Max(digit => metrics.ScreenWidth(digit, pixels))
                : pixels / 2);
            _cellPadding = 2 * (int)Math.Ceiling(_maxDigitWidth / 4.0) + 1;
            _indentWidth = SpacesPerIndent * metrics.ScreenWidth(' ', pixels);
        }

        /// <summary>Ширина колонки (в одиницях файлу xlsx), у якій найдовший рядок тексту вміщується без перенесення.</summary>
        public double ColumnWidth(string text, TextFont font, int indent = 0)
        {
            var pixels = Math.Ceiling(text.Split('\n').Max(line => new MeasuredLine(line, font).Width()));
            return Math.Ceiling((pixels + _cellPadding + AutoFitPixels + indent * _indentWidth) / _maxDigitWidth * 256) / 256;
        }

        /// <summary>Скільки пікселів займає на екрані колонка із шириною <paramref name="width"/> одиниць файлу xlsx.</summary>
        public int ColumnPixels(double width)
        {
            return (int)((256 * width + Math.Floor(128.0 / _maxDigitWidth)) / 256 * _maxDigitWidth);
        }

        /// <summary>Висота (у пунктах) одного рядка тексту.</summary>
        public double LineHeight(TextFont font)
        {
            // Excel додає до висоти шрифту 2 px (Calibri 11: 18 + 2 = 20 px = 15 pt), для великих кеглів — близько 5%.
            var height = FontMetrics.For(font).LineHeight(ScreenPixels(font));
            if (!FontMetrics.IsKnown(font))
            {
                height = Math.Max(height, FontMetrics.For(new TextFont("Calibri", font.Size, font.Bold, font.Italic)).LineHeight(ScreenPixels(font)));
            }
            return Math.Max(height + 2, Math.Ceiling(height * 1.05)) / PixelsPerPoint;
        }

        /// <summary>Висота (у пунктах) тексту, який переноситься в клітинці завширшки <paramref name="cellPixels"/>.</summary>
        public double WrappedHeight(string text, TextFont font, int cellPixels, int indent = 0)
        {
            var available = cellPixels - _cellPadding - indent * _indentWidth;
            return text.Split('\n').Sum(line => new MeasuredLine(line, font).WrappedLineCount(available)) * LineHeight(font);
        }

        private static double Pixels(TextFont font)
        {
            return (font.Size > 0 ? font.Size : DefaultFontSize) * PixelsPerPoint;
        }

        private static int ScreenPixels(TextFont font)
        {
            return Math.Max(1, (int)Math.Round(Pixels(font), MidpointRounding.AwayFromZero));
        }

        private sealed class MeasuredLine
        {
            private readonly string _text;
            private readonly double[] _screen;
            private readonly double[] _proportional;

            public MeasuredLine(string text, TextFont font)
            {
                _text = text;
                _screen = new double[text.Length + 1];
                _proportional = new double[text.Length + 1];
                var metrics = FontMetrics.For(font);
                var pixels = Pixels(font);
                var screenPixels = ScreenPixels(font);
                for (var i = 0; i < text.Length; i++)
                {
                    _screen[i + 1] = _screen[i] + metrics.ScreenWidth(text[i], screenPixels);
                    _proportional[i + 1] = _proportional[i] + metrics.Width(text[i], pixels);
                }
            }

            public double Width()
            {
                return Width(0, _text.Length);
            }

            private double Width(int start, int end)
            {
                return Math.Max(_screen[end] - _screen[start], _proportional[end] - _proportional[start]);
            }

            /// <summary>Перенесення як в Excel: після пробілу чи дефіса, а задовге слово — посередині.</summary>
            public int WrappedLineCount(double available)
            {
                var lines = 1;
                var start = 0;
                var lastBreak = 0;
                for (var i = 0; i < _text.Length; i++)
                {
                    if (_text[i] == ' ')
                    {
                        lastBreak = i + 1;
                        continue;
                    }
                    while (i > start && Width(start, i + 1) > available)
                    {
                        start = lastBreak > start ? lastBreak : i;
                        lines++;
                    }
                    if (_text[i] == '-')
                    {
                        lastBreak = i + 1;
                    }
                }
                return lines;
            }
        }
    }
}
