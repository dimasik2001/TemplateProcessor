using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using TemplateProcessor.Excel;
using Xl = DocumentFormat.OpenXml.Spreadsheet;
using TemplateProcessor.Tests.Helpers;

namespace TemplateProcessor.Tests.Unit.Excel;

public class ExcelCellContentTests
{
    [Fact]
    public void ReadText_SharedStringCell()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.Equal("{title}", content.ReadText(book.Cell("A1")));
    }

    [Fact]
    public void ReadText_InlineStringCell()
    {
        var template = new TestWorkbook().AddSheetInline("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.Equal("{title}", content.ReadText(book.Cell("A1")));
    }

    [Fact]
    public void ReadText_NumericCell()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        book.AddCell("B1").CellValue = new Xl.CellValue("42");
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.Equal("42", content.ReadText(book.Cell("B1")));
    }

    [Fact]
    public void ReadText_FormulaCell_ReturnsNull()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithFormula("Sheet", "B1", "SUM(A1:A1)").Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.Null(content.ReadText(book.Cell("B1")));
    }

    [Fact]
    public void IsEmpty_ChecksFormulaAndValue()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithFormula("Sheet", "B1", "SUM(A1:A1)").Build();
        using var book = new OpenWorkbook(template);
        book.AddCell("C1");
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.False(content.IsEmpty(book.Cell("A1")));
        Assert.False(content.IsEmpty(book.Cell("B1")));
        Assert.True(content.IsEmpty(book.Cell("C1")));
        Assert.True(content.IsEmpty(null!));
    }

    [Fact]
    public void ContainsKey_FindsKeyInText()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "{title}"), ("B1", "{other}"), ("D1", "x {a} y"))
            .WithFormula("Sheet", "C1", "SUM(A1:A1)").Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.True(content.ContainsKey(book.Cell("A1"), "title"));
        Assert.False(content.ContainsKey(book.Cell("A1"), "other"));
        Assert.False(content.ContainsKey(book.Cell("C1"), "title"));
        Assert.True(content.ContainsKey(book.Cell("D1"), "a"));
    }

    [Fact]
    public void ReplaceKeys_OnlyKey_WritesTypedValue()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");

        content.ReplaceKeys(cell, new Dictionary<string, object> { ["title"] = "Звіт" });

        Assert.Equal("Звіт", content.ReadText(cell));
        Assert.Equal(Xl.CellValues.InlineString, cell.DataType?.Value);
        Assert.True(content.WasFilled(cell));
    }

    [Fact]
    public void ReplaceKeys_MixedText_ReplacesKnownKey()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "Звіт: {title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        content.ReplaceKeys(book.Cell("A1"), new Dictionary<string, object> { ["title"] = "тижневий" });

        Assert.Equal("Звіт: тижневий", content.ReadText(book.Cell("A1")));
    }

    [Fact]
    public void ReplaceKeys_MissingValue_KeepsText()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        content.ReplaceKeys(book.Cell("A1"), new Dictionary<string, object>());

        Assert.Equal("{title}", content.ReadText(book.Cell("A1")));
        Assert.False(content.WasFilled(book.Cell("A1")));
    }

    [Fact]
    public void ReplaceKeys_DateInMixedText_UsesDateFormat()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "Створено: {created}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        content.ReplaceKeys(book.Cell("A1"), new Dictionary<string, object>
        {
            ["created"] = new DateTime(2026, 12, 11)
        });

        Assert.Equal("Створено: 11.12.2026", content.ReadText(book.Cell("A1")));
    }

    [Fact]
    public void ClearKeys_OnlyKey_ClearsCell()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        content.ClearKeys(book.Cell("A1"));

        Assert.Null(content.ReadText(book.Cell("A1")));
    }

    [Fact]
    public void ClearKeys_MixedText_RemovesKey()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "Сума: {known} балів")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        content.ClearKeys(book.Cell("A1"));

        Assert.Equal("Сума:  балів", content.ReadText(book.Cell("A1")));
    }

    [Fact]
    public void Write_NumberTypes_AreInvariant()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");

        content.Write(cell, 42);
        Assert.Equal("42", cell.CellValue!.Text);
        content.Write(cell, 9007199254740993L);
        Assert.Equal("9007199254740993", cell.CellValue!.Text);
        content.Write(cell, 1.5d);
        Assert.Equal("1.5", cell.CellValue!.Text);
        content.Write(cell, 12.34m);
        Assert.Equal("12.34", cell.CellValue!.Text);
        content.Write(cell, 2.5f);
        Assert.Equal("2.5", cell.CellValue!.Text);
        Assert.Null(cell.DataType);
    }

    [Fact]
    public void Write_Boolean_WritesOneOrZero()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");

        content.Write(cell, true);
        Assert.Equal(Xl.CellValues.Boolean, cell.DataType?.Value);
        Assert.Equal("1", cell.CellValue!.Text);

        content.Write(cell, false);
        Assert.Equal("0", cell.CellValue!.Text);
    }

    [Fact]
    public void Write_Date_StoresOADate()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        var date = new DateTime(2026, 12, 11);

        content.Write(cell, date);

        Assert.Equal(date.ToOADate().ToString(CultureInfo.InvariantCulture), cell.CellValue!.Text);
    }

    [Fact]
    public void Write_Formula_ReplacesRowToken()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"), ("A3", "y")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        content.Write(book.Cell("A3"), new ExcelCellFormula("ROW({row})"));

        Assert.Equal("ROW(3)", book.Cell("A3").CellFormula!.Text);
    }

    [Fact]
    public void Write_NullAndEmptyString_ClearCell()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");

        content.Write(cell, null!);
        Assert.Null(cell.CellValue);
        Assert.Null(cell.DataType);
        Assert.Null(cell.InlineString);

        content.Write(cell, "щось");
        content.Write(cell, string.Empty);
        Assert.Null(cell.CellValue);
        Assert.Null(cell.DataType);
        Assert.Null(cell.InlineString);
    }

    [Fact]
    public void Write_OverwritesPreviousContent()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");

        content.Write(cell, 42);

        Assert.Equal("42", cell.CellValue!.Text);
        Assert.Null(cell.DataType);
        Assert.Null(cell.InlineString);
    }

    [Fact]
    public void DisplayText_Boolean_IsFalse()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        content.Write(cell, true);

        Assert.Equal("FALSE", content.DisplayText(cell));
    }

    [Fact]
    public void DisplayText_NumberWithGeneralFormat()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        content.Write(cell, 12.34m);

        Assert.Equal("12.34", content.DisplayText(cell));
    }

    [Fact]
    public void DisplayText_PercentBuiltInFormat()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithStylesheet(stylesheet => AppendCellFormat(stylesheet, 9)).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        cell.StyleIndex = 1;
        content.Write(cell, 0.1234m);

        Assert.Equal("12%", content.DisplayText(cell));
    }

    [Fact]
    public void DisplayText_PercentCustomFormat()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithStylesheet(stylesheet =>
            {
                stylesheet.NumberingFormats = new Xl.NumberingFormats(
                    new Xl.NumberingFormat { NumberFormatId = 200, FormatCode = "0.0%" });
                AppendCellFormat(stylesheet, 200);
            }).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        cell.StyleIndex = 1;
        content.Write(cell, 0.5m);

        Assert.Equal("50.0%", content.DisplayText(cell));
    }

    [Fact]
    public void DisplayText_DateBuiltInFormat()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithStylesheet(stylesheet => AppendCellFormat(stylesheet, 14)).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        cell.StyleIndex = 1;
        content.Write(cell, 45000m);

        Assert.Equal("15.03.2023", content.DisplayText(cell));
    }

    [Fact]
    public void DisplayText_DateCustomFormat()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithStylesheet(stylesheet =>
            {
                stylesheet.NumberingFormats = new Xl.NumberingFormats(
                    new Xl.NumberingFormat { NumberFormatId = 201, FormatCode = "dd.MM.yyyy" });
                AppendCellFormat(stylesheet, 201);
            }).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        cell.StyleIndex = 1;
        content.Write(cell, 45000m);

        Assert.Equal("15.03.2023", content.DisplayText(cell));
    }

    [Fact]
    public void DisplayText_CustomFormat_UsesItsCode()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithStylesheet(stylesheet =>
            {
                stylesheet.NumberingFormats = new Xl.NumberingFormats(
                    new Xl.NumberingFormat { NumberFormatId = 202, FormatCode = "#,##0.00\\ \"грн\"" });
                AppendCellFormat(stylesheet, 202);
            }).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        cell.StyleIndex = 1;
        content.Write(cell, 1234.5m);

        Assert.Equal("1,234.50 грн", content.DisplayText(cell));
    }

    [Fact]
    public void DisplayText_FormulaCell_ReturnsNull()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithFormula("Sheet", "B1", "SUM(A1:A1)").Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.Null(content.DisplayText(book.Cell("B1")));
    }

    [Fact]
    public void DisplayText_NonNumericValue_ReturnsRaw()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        book.AddCell("B1").CellValue = new Xl.CellValue("abc");
        var content = new ExcelCellContent(book.WorkbookPart);

        Assert.Equal("abc", content.DisplayText(book.Cell("B1")));
    }

    [Fact]
    public void DateStyle_AppendsDateFormatStyle()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{created}"))
            .WithStylesheet().Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");

        content.ReplaceKeys(cell, new Dictionary<string, object>
        {
            ["created"] = new DateTime(2026, 12, 11)
        });

        Assert.Equal(1U, cell.StyleIndex?.Value);
        var formats = book.WorkbookPart.WorkbookStylesPart!.Stylesheet!.CellFormats!.Elements<Xl.CellFormat>().ToList();
        Assert.Equal(2, formats.Count);
        Assert.Equal(14U, formats[1].NumberFormatId?.Value);
        Assert.True(formats[1].ApplyNumberFormat?.Value);
    }

    [Fact]
    public void DateStyle_CachesPerSourceStyle()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{a}"), ("B1", "{b}"))
            .WithStylesheet().Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var values = new Dictionary<string, object> { ["a"] = new DateTime(2026, 1, 1), ["b"] = new DateTime(2026, 2, 2) };

        content.ReplaceKeys(book.Cell("A1"), values);
        content.ReplaceKeys(book.Cell("B1"), values);

        Assert.Equal(1U, book.Cell("A1").StyleIndex?.Value);
        Assert.Equal(1U, book.Cell("B1").StyleIndex?.Value);
        Assert.Equal(2, book.WorkbookPart.WorkbookStylesPart!.Stylesheet!.CellFormats!.Elements<Xl.CellFormat>().Count());
    }

    [Fact]
    public void DateStyle_KeepsExistingDateStyle()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{created}"))
            .WithStylesheet(stylesheet => AppendCellFormat(stylesheet, 14)).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        cell.StyleIndex = 1;

        content.ReplaceKeys(cell, new Dictionary<string, object>
        {
            ["created"] = new DateTime(2026, 12, 11)
        });

        Assert.Equal(1U, cell.StyleIndex?.Value);
        Assert.Equal(2, book.WorkbookPart.WorkbookStylesPart!.Stylesheet!.CellFormats!.Elements<Xl.CellFormat>().Count());
    }

    [Fact]
    public void DefaultFont_WithoutStylesheet_IsCalibri11()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);

        var font = content.DefaultFont();

        Assert.Equal("Calibri", font.Name);
        Assert.Equal(11, font.Size);
        Assert.False(font.Bold);
        Assert.False(font.Italic);
    }

    [Fact]
    public void FontOf_UsesCellFormatFontId()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x"))
            .WithStylesheet(stylesheet =>
            {
                stylesheet.Fonts!.Append(new Xl.Font
                {
                    FontName = new Xl.FontName { Val = new StringValue("Arial") },
                    FontSize = new Xl.FontSize { Val = 14 },
                    Bold = new Xl.Bold()
                });
                AppendCellFormat(stylesheet, 0, fontId: 1);
            }).Build();
        using var book = new OpenWorkbook(template);
        var content = new ExcelCellContent(book.WorkbookPart);
        var cell = book.Cell("A1");
        cell.StyleIndex = 1;

        var font = content.FontOf(cell);

        Assert.Equal("Arial", font.Name);
        Assert.Equal(14, font.Size);
        Assert.True(font.Bold);
    }

    private static void AppendCellFormat(Xl.Stylesheet stylesheet, uint numberFormatId, uint fontId = 0)
    {
        stylesheet.CellFormats!.Append(new Xl.CellFormat { NumberFormatId = numberFormatId, FontId = fontId });
        stylesheet.CellFormats.Count = (uint)stylesheet.CellFormats.Elements<Xl.CellFormat>().Count();
    }
}