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
}