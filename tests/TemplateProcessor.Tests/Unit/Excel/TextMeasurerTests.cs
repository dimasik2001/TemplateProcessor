using TemplateProcessor.Excel;

namespace TemplateProcessor.Tests.Unit.Excel;

public class TextMeasurerTests
{
    private static readonly TextFont DefaultFont = new("Calibri", 11, false, false);

    [Fact]
    public void TextFont_StoresValues()
    {
        var font = new TextFont("Arial", 14, true, true);
        Assert.Equal("Arial", font.Name);
        Assert.Equal(14, font.Size);
        Assert.True(font.Bold);
        Assert.True(font.Italic);
    }

    [Fact]
    public void ColumnWidth_EmptyText_ReturnsPaddingWidth()
    {
        var measurer = new TextMeasurer(DefaultFont);
        Assert.True(measurer.ColumnWidth(string.Empty, DefaultFont) > 0);
    }

    [Fact]
    public void ColumnWidth_GrowsWithText()
    {
        var measurer = new TextMeasurer(DefaultFont);
        var shortWidth = measurer.ColumnWidth("ab", DefaultFont);
        var longWidth = measurer.ColumnWidth(new string('x', 80), DefaultFont);
        Assert.True(longWidth > shortWidth);
    }

    [Fact]
    public void ColumnWidth_UsesLongestLine()
    {
        var measurer = new TextMeasurer(DefaultFont);
        var longest = new string('x', 40);
        Assert.Equal(
            measurer.ColumnWidth(longest, DefaultFont),
            measurer.ColumnWidth("x\n" + longest, DefaultFont));
    }

    [Fact]
    public void ColumnWidth_BoldTextIsNotNarrower()
    {
        var measurer = new TextMeasurer(DefaultFont);
        var text = new string('W', 40);
        var bold = measurer.ColumnWidth(text, new TextFont("Calibri", 11, true, false));
        var regular = measurer.ColumnWidth(text, DefaultFont);
        Assert.True(bold >= regular);
    }

    [Fact]
    public void ColumnWidth_LargerFontIsWider()
    {
        var measurer = new TextMeasurer(DefaultFont);
        var text = "Звіт за рік";
        Assert.True(measurer.ColumnWidth(text, new TextFont("Calibri", 16, false, false)) > measurer.ColumnWidth(text, DefaultFont));
    }

    // Очікувані пікселі — більше з двох: сума GetCharWidth32 (GDI, 96 DPI) і сума ширин зі шрифту, округлена вгору.
    [Theory]
    [InlineData("Calibri", 11, false, "Звіт за рік", 62)]
    [InlineData("Calibri", 11, false, "Ініціативі", 60)]
    [InlineData("Calibri", 11, true, "Ініціативі", 60)]
    [InlineData("Calibri", 11, false, "Щомісячний платіж за оренду", 191)]
    [InlineData("Calibri", 11, false, "1234567.89", 71)]
    [InlineData("Arial", 11, false, "1234567.89", 78)]
    [InlineData("Arial", 12, true, "Звіт за рік", 81)]
    [InlineData("Times New Roman", 8, false, "1234567.89", 57)]
    [InlineData("Verdana", 14, false, "Invoice total amount", 199)]
    public void ColumnWidth_MatchesRealFontWidth(string family, double size, bool bold, string text, int expectedPixels)
    {
        const int padding = 7;
        var measurer = new TextMeasurer(DefaultFont);

        var width = measurer.ColumnWidth(text, new TextFont(family, size, bold, false));

        Assert.Equal(expectedPixels + padding, measurer.ColumnPixels(width));
    }

    [Theory]
    [InlineData("Arial Cyr", "Arial")]
    [InlineData("Carlito", "Calibri")]
    [InlineData("Liberation Serif", "Times New Roman")]
    [InlineData("Невідомий шрифт", "Arial")]
    public void ColumnWidth_FontAliasesUseMetricsOfTheSameFont(string name, string sameAs)
    {
        var measurer = new TextMeasurer(DefaultFont);
        Assert.Equal(
            measurer.ColumnWidth("Щомісячний платіж", new TextFont(sameAs, 11, false, false)),
            measurer.ColumnWidth("Щомісячний платіж", new TextFont(name, 11, false, false)));
    }

    [Fact]
    public void UnknownDefaultFont_DoesNotMakeColumnsTooNarrow()
    {
        var aptos = new TextFont("Aptos Narrow", 11, false, false);
        var measurer = new TextMeasurer(aptos);

        var width = measurer.ColumnWidth("1234567.89", new TextFont("Arial", 11, false, false));

        // Цифра Aptos Narrow 11 — 7 px, тож у пікселях колонка така сама, як за стандартного Calibri 11.
        Assert.Equal(78 + 7, new TextMeasurer(DefaultFont).ColumnPixels(width));
        Assert.Equal(15, measurer.LineHeight(aptos));
    }

    [Fact]
    public void ColumnWidth_AddsIndent()
    {
        var measurer = new TextMeasurer(DefaultFont);
        var pixels = measurer.ColumnPixels(measurer.ColumnWidth("текст", DefaultFont));
        Assert.Equal(pixels + 2 * 9, measurer.ColumnPixels(measurer.ColumnWidth("текст", DefaultFont, 2)));
    }

    [Fact]
    public void ColumnPixels_StandardColumnIs64Pixels()
    {
        Assert.Equal(64, new TextMeasurer(DefaultFont).ColumnPixels(9.140625));
    }

    [Theory]
    [InlineData(8, 11.25)]
    [InlineData(10, 12.75)]
    [InlineData(11, 15)]
    [InlineData(12, 15.75)]
    [InlineData(14, 18.75)]
    public void LineHeight_MatchesExcelRowHeightForCalibri(double size, double expected)
    {
        Assert.Equal(expected, new TextMeasurer(DefaultFont).LineHeight(new TextFont("Calibri", size, false, false)));
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("слово", 1)]
    [InlineData("слово слово", 2)]
    [InlineData("слово     ", 1)]
    [InlineData("слово\nслово", 2)]
    [InlineData("слово\n\nслово", 3)]
    [InlineData("слов-слово", 2)]
    [InlineData("словословослово", 3)]
    [InlineData("я словословослово", 4)]
    public void WrappedHeight_CountsLinesLikeExcel(string text, int expectedLines)
    {
        var measurer = new TextMeasurer(DefaultFont);
        var oneWord = measurer.ColumnPixels(measurer.ColumnWidth("слово", DefaultFont));
        Assert.Equal(expectedLines * 15, measurer.WrappedHeight(text, DefaultFont, oneWord));
    }
}
