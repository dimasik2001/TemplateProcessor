// Генерує src/TemplateProcessor.Excel/FontMetrics.bin — ширини символів, за якими TextMeasurer міряє текст.
// Запуск з кореня репозиторію (лише Windows, .NET SDK 10+): dotnet run tools/FontMetricsGenerator.cs
//
// Формат (BinaryWriter усередині GZip):
//   int кількість діапазонів символів, далі пари ushort (перший, останній);
//   byte MinPixels, byte MaxPixels; int кількість накреслень; для кожного:
//     string назва, byte стиль (1 — жирний, 2 — курсив);
//     byte додаток 1 px до кожного символу, якщо жирний Windows домальовує сама (0 — є справжній жирний);
//     ushort висота рядка і ushort[] ширини символів для кегля EmPixels (0 — символу в шрифті немає);
//     для кожного кегля MinPixels..MaxPixels: byte висота рядка,
//       sbyte[] різниця між шириною GDI і округленою пропорційною шириною.
#:property PublishAot=false

using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

const int EmPixels = 2048;
const int MinPixels = 8;
const int MaxPixels = 32;
const string Output = "src/TemplateProcessor.Excel/FontMetrics.bin";

string[] families =
{
    "Calibri", "Calibri Light", "Arial", "Times New Roman", "Cambria", "Verdana", "Tahoma", "Segoe UI",
    "Georgia", "Courier New", "Consolas", "Trebuchet MS", "Candara", "Corbel", "Constantia", "Comic Sans MS"
};
(char First, char Last)[] ranges =
{
    ('\u0020', '\u007E'), ('\u00A0', '\u017F'), ('\u0370', '\u03FF'), ('\u0400', '\u04FF'),
    ('\u2000', '\u203A'), ('\u20A0', '\u20BF'), ('\u2116', '\u2116'), ('\u2122', '\u2122'),
    ('\u2190', '\u2195'), ('\u2212', '\u2212'), ('\u2248', '\u2248'), ('\u2260', '\u2265')
};
var characters = ranges.SelectMany(range => Enumerable.Range(range.First, range.Last - range.First + 1)).Select(c => (char)c).ToArray();

var context = Gdi.CreateCompatibleDC(IntPtr.Zero);
using (var file = File.Create(Output))
using (var zip = new GZipStream(file, CompressionLevel.SmallestSize))
using (var writer = new BinaryWriter(zip, Encoding.UTF8))
{
    writer.Write(ranges.Length);
    foreach (var (first, last) in ranges)
    {
        writer.Write((ushort)first);
        writer.Write((ushort)last);
    }
    writer.Write((byte)MinPixels);
    writer.Write((byte)MaxPixels);
    writer.Write(families.Length * 4);
    foreach (var family in families)
    {
        for (var style = 0; style < 4; style++)
        {
            WriteFace(writer, family, style);
        }
    }
}
Console.WriteLine($"{Output}: {families.Length * 4} накреслень × {characters.Length} символів, {new FileInfo(Output).Length / 1024} КБ");

void WriteFace(BinaryWriter writer, string family, int style)
{
    var drawnBold = IsDrawnBold(family, style);
    var (emHeight, emWidths) = Measure(family, drawnBold ? style - 1 : style, EmPixels);
    writer.Write(family);
    writer.Write((byte)style);
    writer.Write((byte)(drawnBold ? 1 : 0));
    writer.Write((ushort)emHeight);
    foreach (var width in emWidths)
    {
        writer.Write((ushort)width);
    }
    for (var pixels = MinPixels; pixels <= MaxPixels; pixels++)
    {
        var (height, widths) = Measure(family, style, pixels);
        writer.Write((byte)height);
        for (var i = 0; i < widths.Length; i++)
        {
            writer.Write(checked((sbyte)(widths[i] - (emWidths[i] * pixels + EmPixels / 2) / EmPixels)));
        }
    }
}

// Домальований жирний ширший за звичайний рівно на 1 px. На кеглі EmPixels Windows ще й стискає контур,
// тому пропорційні ширини для нього беруться зі звичайного накреслення.
bool IsDrawnBold(string family, int style)
{
    if ((style & 1) == 0)
    {
        return false;
    }
    var bold = Measure(family, style, MaxPixels).Widths;
    var regular = Measure(family, style - 1, MaxPixels).Widths;
    return Enumerable.Range(0, bold.Length).Where(i => regular[i] > 0).All(i => bold[i] == regular[i] + 1);
}

(int Height, int[] Widths) Measure(string family, int style, int pixels)
{
    var font = Gdi.CreateFont(-pixels, 0, 0, 0, (style & 1) != 0 ? 700 : 400, (uint)(style & 2), 0, 0, 1, 0, 0, 0, 0, family);
    var previous = Gdi.SelectObject(context, font);
    var name = new StringBuilder(64);
    Gdi.GetTextFace(context, name.Capacity, name);
    if (name.ToString() != family)
    {
        throw new InvalidOperationException($"Шрифт «{family}» не встановлено: Windows підставила «{name}».");
    }
    Gdi.GetTextMetrics(context, out var metrics);
    var glyphs = new ushort[characters.Length];
    Gdi.GetGlyphIndices(context, new string(characters), characters.Length, glyphs, 1);
    var width = new int[1];
    var widths = characters.Select((character, i) =>
    {
        if (glyphs[i] == 0xFFFF)
        {
            return 0;
        }
        Gdi.GetCharWidth32(context, character, character, width);
        return width[0];
    }).ToArray();
    Gdi.SelectObject(context, previous);
    Gdi.DeleteObject(font);
    return (metrics.Height, widths);
}

static class Gdi
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct TextMetrics
    {
        public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AverageWidth, MaxWidth, Weight, Overhang, AspectX, AspectY;
        public char FirstChar, LastChar, DefaultChar, BreakChar;
        public byte Italic, Underlined, StruckOut, PitchAndFamily, Script;
    }

    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr context);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] public static extern IntPtr CreateFont(int height, int width, int escapement,
        int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint precision, uint clip, uint quality,
        uint pitch, string face);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr context, IntPtr item);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] public static extern int GetTextFace(IntPtr context, int count, StringBuilder name);
    [DllImport("gdi32", EntryPoint = "GetTextMetricsW")] public static extern bool GetTextMetrics(IntPtr context, out TextMetrics metrics);
    [DllImport("gdi32", EntryPoint = "GetCharWidth32W")] public static extern bool GetCharWidth32(IntPtr context, uint first, uint last, int[] widths);
    [DllImport("gdi32", EntryPoint = "GetGlyphIndicesW", CharSet = CharSet.Unicode)] public static extern uint GetGlyphIndices(IntPtr context,
        string text, int count, ushort[] glyphs, uint flags);
}
