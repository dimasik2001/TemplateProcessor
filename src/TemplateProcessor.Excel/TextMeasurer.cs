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

    internal sealed class TextMeasurer : IDisposable
    {
        private const double ExcelCellPadding = 5;
        private const double SafetyPixels = 3;

        private readonly Bitmap _bitmap = new Bitmap(1, 1);
        private readonly Graphics _graphics;
        private readonly StringFormat _format = (StringFormat)StringFormat.GenericTypographic.Clone();
        private readonly Dictionary<TextFont, System.Drawing.Font> _fonts = new Dictionary<TextFont, System.Drawing.Font>();
        private readonly double _maxDigitWidth;

        public TextMeasurer(TextFont defaultFont)
        {
            _graphics = Graphics.FromImage(_bitmap);
            _graphics.PageUnit = GraphicsUnit.Pixel;
            _maxDigitWidth = Math.Max(1, Math.Round("0123456789".Max(digit => Measure(digit.ToString(), defaultFont))));
        }

        public double ColumnWidth(string text, TextFont font)
        {
            var pixels = text.Split('\n').Max(line => Measure(line, font));
            return Math.Ceiling((pixels + ExcelCellPadding + SafetyPixels) / _maxDigitWidth * 256) / 256;
        }

        public void Dispose()
        {
            foreach (var font in _fonts.Values)
            {
                font.Dispose();
            }
            _format.Dispose();
            _graphics.Dispose();
            _bitmap.Dispose();
        }

        private double Measure(string text, TextFont font)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }
            return _graphics.MeasureString(text, FontFor(font), PointF.Empty, _format).Width;
        }

        private System.Drawing.Font FontFor(TextFont font)
        {
            System.Drawing.Font drawingFont;
            if (!_fonts.TryGetValue(font, out drawingFont))
            {
                var style = (font.Bold ? FontStyle.Bold : FontStyle.Regular) | (font.Italic ? FontStyle.Italic : FontStyle.Regular);
                drawingFont = new System.Drawing.Font(font.Name, (float)font.Size, style, GraphicsUnit.Point);
                _fonts[font] = drawingFont;
            }
            return drawingFont;
        }
    }
}
