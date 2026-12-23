using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace TemplateProcessor.Excel
{

    /// <summary>
    /// Ширини символів і висота рядка одного накреслення шрифту. Дані лежать у ресурсі FontMetrics.bin,
    /// який створює tools/FontMetricsGenerator.cs (там же описано формат), тому шрифт на сервері не потрібен.
    /// </summary>
    internal sealed class FontMetrics
    {
        private const int EmPixels = 2048;
        private const double UnknownCharacterWidth = 0.7;
        private const string FallbackFamily = "Arial";

        private static readonly Lazy<Library> Fonts = new Lazy<Library>(Library.Load);

        /// <summary>Шрифти з тими самими ширинами символів під іншою назвою.</summary>
        private static readonly Dictionary<string, string> SameMetrics = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Carlito"] = "Calibri",
            ["Caladea"] = "Cambria",
            ["Helvetica"] = "Arial",
            ["Arimo"] = "Arial",
            ["Liberation Sans"] = "Arial",
            ["Times"] = "Times New Roman",
            ["Tinos"] = "Times New Roman",
            ["Liberation Serif"] = "Times New Roman",
            ["Cousine"] = "Courier New",
            ["Liberation Mono"] = "Courier New"
        };

        private readonly Library _library;
        private readonly int _drawnBoldPixels;
        private readonly int _offset;

        private FontMetrics(Library library, int drawnBoldPixels, int offset)
        {
            _library = library;
            _drawnBoldPixels = drawnBoldPixels;
            _offset = offset;
        }

        /// <summary>Метрики шрифту; для шрифту, якого немає в ресурсі, — метрики Arial.</summary>
        public static FontMetrics For(TextFont font)
        {
            var library = Fonts.Value;
            return library.Find(FamilyOf(font), font.Bold, font.Italic) ?? library.Find(FallbackFamily, font.Bold, font.Italic);
        }

        public static bool IsKnown(TextFont font)
        {
            return Fonts.Value.Find(FamilyOf(font), font.Bold, font.Italic) != null;
        }

        private static string FamilyOf(TextFont font)
        {
            var family = (font.Name ?? string.Empty).Trim();
            if (family.EndsWith(" Cyr", StringComparison.OrdinalIgnoreCase))
            {
                family = family.Substring(0, family.Length - 4);
            }
            string same;
            return SameMetrics.TryGetValue(family, out same) ? same : family;
        }

        /// <summary>Пропорційна ширина символу: така, як на екрані з великим масштабом або в друці.</summary>
        public double Width(char character, double pixels)
        {
            return EmWidth(character) * pixels / EmPixels;
        }

        /// <summary>Ширина символу в цілих пікселях, яку Windows (і Excel) використовує в масштабі 100%.</summary>
        public int ScreenWidth(char character, int pixels)
        {
            var width = (int)Math.Floor(Width(character, pixels) + 0.5);
            var index = _library.IndexOf(character);
            return index >= 0 && _library.HasScreenSize(pixels)
                ? width + (sbyte)_library.Data[ScreenBlock(pixels) + 1 + index]
                : width + _drawnBoldPixels;
        }

        public int LineHeight(int pixels)
        {
            return _library.HasScreenSize(pixels)
                ? _library.Data[ScreenBlock(pixels)]
                : (int)Math.Ceiling(BitConverter.ToUInt16(_library.Data, _offset) * (double)pixels / EmPixels);
        }

        private int ScreenBlock(int pixels)
        {
            return _offset + 2 + _library.CharacterCount * 2 + (pixels - _library.MinPixels) * (1 + _library.CharacterCount);
        }

        private double EmWidth(char character)
        {
            var width = GlyphWidth(character);
            if (width > 0)
            {
                return width;
            }
            switch (char.GetUnicodeCategory(character))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.NonSpacingMark:
                    return 0;
            }
            if (IsWide(character))
            {
                return EmPixels;
            }
            width = _library.Find(FallbackFamily, false, false).GlyphWidth(character);
            return width > 0 ? width : EmPixels * UnknownCharacterWidth;
        }

        private int GlyphWidth(char character)
        {
            var index = _library.IndexOf(character);
            return index < 0 ? 0 : BitConverter.ToUInt16(_library.Data, _offset + 2 + index * 2);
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

        private sealed class Library
        {
            private readonly Dictionary<string, FontMetrics> _faces = new Dictionary<string, FontMetrics>(StringComparer.OrdinalIgnoreCase);
            private readonly ushort[] _firsts;
            private readonly ushort[] _lasts;
            private readonly int _maxPixels;

            private Library(byte[] data)
            {
                Data = data;
                using (var stream = new MemoryStream(data))
                using (var reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    var ranges = reader.ReadInt32();
                    _firsts = new ushort[ranges];
                    _lasts = new ushort[ranges];
                    for (var i = 0; i < ranges; i++)
                    {
                        _firsts[i] = reader.ReadUInt16();
                        _lasts[i] = reader.ReadUInt16();
                        CharacterCount += _lasts[i] - _firsts[i] + 1;
                    }
                    MinPixels = reader.ReadByte();
                    _maxPixels = reader.ReadByte();
                    var faceSize = 2 + CharacterCount * 2 + (_maxPixels - MinPixels + 1) * (1 + CharacterCount);
                    for (var faces = reader.ReadInt32(); faces > 0; faces--)
                    {
                        var family = reader.ReadString();
                        var style = reader.ReadByte();
                        var drawnBoldPixels = reader.ReadByte();
                        _faces[family + style] = new FontMetrics(this, drawnBoldPixels, (int)stream.Position);
                        stream.Position += faceSize;
                    }
                }
            }

            public byte[] Data { get; }

            public int CharacterCount { get; }

            public int MinPixels { get; }

            public static Library Load()
            {
                using (var resource = typeof(FontMetrics).Assembly.GetManifestResourceStream("TemplateProcessor.Excel.FontMetrics.bin"))
                using (var zip = new GZipStream(resource, CompressionMode.Decompress))
                using (var data = new MemoryStream())
                {
                    zip.CopyTo(data);
                    return new Library(data.ToArray());
                }
            }

            public FontMetrics Find(string family, bool bold, bool italic)
            {
                FontMetrics face;
                return _faces.TryGetValue(family + ((bold ? 1 : 0) + (italic ? 2 : 0)), out face) ? face : null;
            }

            public bool HasScreenSize(int pixels)
            {
                return pixels >= MinPixels && pixels <= _maxPixels;
            }

            public int IndexOf(char character)
            {
                var offset = 0;
                for (var i = 0; i < _firsts.Length; i++)
                {
                    if (character >= _firsts[i] && character <= _lasts[i])
                    {
                        return offset + character - _firsts[i];
                    }
                    offset += _lasts[i] - _firsts[i] + 1;
                }
                return -1;
            }
        }
    }
}
