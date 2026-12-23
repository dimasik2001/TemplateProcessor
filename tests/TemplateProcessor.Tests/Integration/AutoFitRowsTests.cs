using DocumentFormat.OpenXml.Spreadsheet;
using TemplateProcessor.Excel;
using TemplateProcessor.Tests.Helpers;

namespace TemplateProcessor.Tests.Integration;

public class AutoFitRowsTests
{
    private const string LongText = "Дуже довгий опис товару, який не вміщується в один рядок колонки стандартної ширини";
    private const uint Wrapped = 1;

    [Fact]
    public void FilledRow_LosesSavedHeightSoExcelFitsIt()
    {
        var template = Template(("A1", "{text}")).WithStyle("Report", "A1", Wrapped).WithRowHeight("Report", 1, 15, custom: false);

        using var book = Fill(template, LongText);

        Assert.Equal((null, false), book.RowHeight("Report", 1));
        Assert.Empty(book.ValidationErrors());
    }

    [Fact]
    public void ManualHeight_IsDroppedOnlyWhenTextDoesNotFit()
    {
        var template = Template(("A1", "{text}"), ("A2", "{short}"))
            .WithStyle("Report", "A1", Wrapped)
            .WithRowHeight("Report", 1, 30)
            .WithRowHeight("Report", 2, 40);

        using var book = Fill(template, LongText);

        Assert.Equal((null, false), book.RowHeight("Report", 1));
        Assert.Equal((40, true), book.RowHeight("Report", 2));
    }

    [Fact]
    public void RowWithoutFilledCells_KeepsItsHeight()
    {
        var template = Template(("A1", LongText), ("A2", "{text}")).WithStyle("Report", "A1", Wrapped)
            .WithRowHeight("Report", 1, 15, custom: false);

        using var book = Fill(template, "текст");

        Assert.Equal((15, false), book.RowHeight("Report", 1));
    }

    [Fact]
    public void MergedCell_GetsHeightOfWrappedText()
    {
        var template = Template(("A1", "{text}")).WithMerge("Report", "A1:C1").WithStyle("Report", "A1", Wrapped);

        using var book = Fill(template, "перший\nдругий\nтретій");

        Assert.Equal((45, true), book.RowHeight("Report", 1));
        Assert.Empty(book.ValidationErrors());
    }

    [Fact]
    public void MergedCell_UsesWidthOfAllVisibleColumns()
    {
        var narrow = Template(("A1", "{text}")).WithMerge("Report", "A1:B1").WithStyle("Report", "A1", Wrapped)
            .WithColumnWidth("Report", 1, 20).WithColumnWidth("Report", 2, 60, hidden: true);
        var wide = Template(("A1", "{text}")).WithMerge("Report", "A1:B1").WithStyle("Report", "A1", Wrapped)
            .WithColumnWidth("Report", 1, 20).WithColumnWidth("Report", 2, 60);

        using var narrowBook = Fill(narrow, LongText);
        using var wideBook = Fill(wide, LongText);

        Assert.True(narrowBook.RowHeight("Report", 1).Height >= 75);
        Assert.Equal((30, true), wideBook.RowHeight("Report", 1));
    }

    [Fact]
    public void MergedCellWithoutWrap_StaysOneLine()
    {
        var template = Template(("A1", "{text}")).WithMerge("Report", "A1:C1");

        using var book = Fill(template, LongText);

        Assert.Equal((null, false), book.RowHeight("Report", 1));
    }

    [Fact]
    public void VerticallyMergedCell_AddsMissingHeightToLastRow()
    {
        var template = Template(("A1", "{text}")).WithMerge("Report", "A1:A3").WithStyle("Report", "A1", Wrapped);

        using var book = Fill(template, "1\n2\n3\n4\n5");

        Assert.Null(book.RowHeight("Report", 1).Height);
        Assert.Equal((45, true), book.RowHeight("Report", 3));
    }

    [Fact]
    public void Height_IsLimitedToExcelMaximum()
    {
        var template = Template(("A1", "{text}")).WithMerge("Report", "A1:B1").WithStyle("Report", "A1", Wrapped);

        using var book = Fill(template, string.Join("\n", Enumerable.Repeat("рядок", 100)));

        Assert.Equal((409.5, true), book.RowHeight("Report", 1));
    }

    [Fact]
    public void FillDown_FitsEveryCopiedRow()
    {
        var template = Template(("A1", "{name}")).WithStyle("Report", "A1", Wrapped)
            .WithMerge("Report", "A1:B1").WithRowHeight("Report", 1, 15, custom: false).Build();
        var rows = new[] { "один", "один\nдва", "один\nдва\nтри" }
            .Select(name => (IReadOnlyDictionary<string, object>)new Dictionary<string, object> { ["name"] = name }).ToList();

        using var book = new ResultBook(ExcelReportBuilder.Build(template, builder =>
        {
            builder.FillDown("Report", "name", rows);
            builder.AutoFitRows();
        }));

        Assert.Null(book.RowHeight("Report", 1).Height);
        Assert.Equal(30, book.RowHeight("Report", 2).Height);
        Assert.Equal(45, book.RowHeight("Report", 3).Height);
    }

    private static TestWorkbook Template(params (string Reference, string Text)[] cells)
    {
        return new TestWorkbook().AddSheet("Report", cells).WithStylesheet(stylesheet =>
        {
            stylesheet.Fills = new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }));
            stylesheet.Borders = new Borders(new Border());
            stylesheet.CellFormats!.Append(new CellFormat
            {
                NumberFormatId = 0,
                FontId = 0,
                ApplyAlignment = true,
                Alignment = new Alignment { WrapText = true }
            });
            stylesheet.CellFormats.Count = 2;
        });
    }

    private static ResultBook Fill(TestWorkbook template, string text)
    {
        return new ResultBook(ExcelReportBuilder.Build(template.Build(), builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object> { ["text"] = text, ["short"] = "коротко" });
            builder.AutoFitRows();
        }));
    }
}
