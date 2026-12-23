using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using TemplateProcessor.Excel;
using Xl = DocumentFormat.OpenXml.Spreadsheet;
using TemplateProcessor.Tests.Helpers;

namespace TemplateProcessor.Tests.Unit.Excel;

public class ExcelSheetTests
{
    [Fact]
    public void Cells_FiltersByRange()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "a"), ("B1", "b"), ("A2", "c"), ("B2", "d")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        Assert.Single(sheet.Cells(CellRange.Between(1, 1, 1, 1)));
        Assert.Equal(2, sheet.Cells(CellRange.Row(1)).Count());
        Assert.Equal(2, sheet.Cells(CellRange.Between(2, 1, 2, 2)).Count());
    }

    [Fact]
    public void FindCell_FindsExistingAndMissing()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        Assert.Equal("A1", sheet.FindCell(new CellAddress(1, 1))?.CellReference?.Value);
        Assert.Null(sheet.FindCell(new CellAddress(5, 5)));
    }

    [Fact]
    public void InsertRowCopies_ShiftsRowsAndClonesTemplate()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "{product}"), ("B1", "{price}"), ("A4", "{footer}")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.InsertRowCopies(1, 2);

        Assert.Equal(new uint[] { 1, 2, 3, 6 },
            book.Worksheet.GetFirstChild<Xl.SheetData>()!.Elements<Xl.Row>().Select(row => row.RowIndex!.Value));
        Assert.NotNull(sheet.FindCell(new CellAddress(1, 2)));
        Assert.NotNull(sheet.FindCell(new CellAddress(1, 3)));
        Assert.Equal(TextOf(sheet.FindCell(new CellAddress(1, 1))), TextOf(sheet.FindCell(new CellAddress(1, 2))));
        Assert.NotNull(sheet.FindCell(new CellAddress(1, 6)));
        Assert.Null(sheet.FindCell(new CellAddress(1, 4)));
    }

    [Fact]
    public void InsertRowCopies_CopiesFormulasWithShift()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "{product}"), ("B1", "{price}"))
            .WithFormula("Sheet", "C1", "SUM(A1:B1)").Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.InsertRowCopies(1, 2);

        Assert.Equal("SUM(A1:B1)", FormulaOf(sheet, 3, 1));
        Assert.Equal("SUM(A2:B2)", FormulaOf(sheet, 3, 2));
        Assert.Equal("SUM(A3:B3)", FormulaOf(sheet, 3, 3));
    }

    [Fact]
    public void InsertRowCopies_CopiesMergesOfTemplateRow()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "{product}"), ("B1", "{price}"))
            .WithMerge("Sheet", "A1:B1").Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.InsertRowCopies(1, 1);

        Assert.Equal(new[] { "A1:B1", "A2:B2" }, Merges(book));
    }

    [Fact]
    public void InsertRowCopies_ZeroCopies_DoesNothing()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "{product}"), ("A4", "{footer}")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.InsertRowCopies(1, 0);

        Assert.Equal(new uint[] { 1, 4 },
            book.Worksheet.GetFirstChild<Xl.SheetData>()!.Elements<Xl.Row>().Select(row => row.RowIndex!.Value));
    }

    [Fact]
    public void InsertColumnCopies_ShiftsCellsAndClonesBlock()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "a"), ("B1", "b"), ("C1", "busy")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);
        var first = TextOf(book.Cell("A1"));
        var second = TextOf(book.Cell("B1"));
        var busy = TextOf(book.Cell("C1"));

        sheet.InsertColumnCopies(1, 2, 2);

        Assert.Equal(first, TextOf(book.Cell("A1")));
        Assert.Equal(second, TextOf(book.Cell("B1")));
        Assert.Equal(first, TextOf(book.Cell("C1")));
        Assert.Equal(second, TextOf(book.Cell("D1")));
        Assert.Equal(first, TextOf(book.Cell("E1")));
        Assert.Equal(second, TextOf(book.Cell("F1")));
        Assert.Equal(busy, TextOf(book.Cell("G1")));
    }

    [Fact]
    public void InsertColumnCopies_ShiftsFormulaOfCellRightOfBlock()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "{product}"), ("B1", "{price}"))
            .WithFormula("Sheet", "C1", "SUM(A1:B1)").Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.InsertColumnCopies(1, 2, 1);

        Assert.Equal("SUM(A1:D1)", FormulaOf(sheet, 5, 1));
    }

    [Fact]
    public void InsertColumnCopies_CopiesMerges()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "{product}"), ("B1", "{price}"))
            .WithMerge("Sheet", "A1:B1").Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.InsertColumnCopies(1, 2, 1);

        Assert.Equal(new[] { "A1:B1", "C1:D1" }, Merges(book));
    }

    [Fact]
    public void CopyRange_CopiesCellsOverwritingTargets()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "a"), ("B1", "b"), ("D1", "busy")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.CopyRange(CellRange.Between(1, 1, 2, 1), 3);

        Assert.Equal(TextOf(sheet.FindCell(new CellAddress(1, 1))), TextOf(book.Cell("D1")));
        Assert.Equal(TextOf(sheet.FindCell(new CellAddress(2, 1))), TextOf(book.Cell("E1")));
    }

    [Fact]
    public void CopyRange_CopiesMerges()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "a"), ("B1", "b"))
            .WithMerge("Sheet", "A1:B1").Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.CopyRange(CellRange.Between(1, 1, 2, 1), 2);

        Assert.Equal(new[] { "A1:B1", "C1:D1" }, Merges(book));
    }

    [Fact]
    public void MergedRanges_SkipsSingleCellMerges()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a"))
            .WithMerge("Sheet", "A1:B1")
            .WithMerge("Sheet", "B2:C3")
            .WithMerge("Sheet", "D4:D4").Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        Assert.Equal(new[] { "A1:B1", "B2:C3" }, sheet.MergedRanges().Select(range => range.ToString()));
    }

    [Fact]
    public void ColumnWidth_WithoutColumnsElement_ReturnsDefault()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        Assert.Equal(9.140625, sheet.ColumnWidth(1));
    }

    [Fact]
    public void ColumnWidth_ReadsExplicitWidths()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);
        AddColumns(book, 1, 2, 20);

        Assert.Equal(20, sheet.ColumnWidth(1));
        Assert.Equal(20, sheet.ColumnWidth(2));
        Assert.Equal(9.140625, sheet.ColumnWidth(3));
    }

    [Fact]
    public void WidenColumns_GrowsAndNeverShrinks()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);
        AddColumns(book, 1, 1, 20);

        sheet.WidenColumns(new Dictionary<int, double> { [1] = 30 });
        Assert.Equal(30, sheet.ColumnWidth(1));

        sheet.WidenColumns(new Dictionary<int, double> { [1] = 5 });
        Assert.Equal(30, sheet.ColumnWidth(1));
    }

    [Fact]
    public void WidenColumns_SkipsHiddenColumns()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);
        AddColumns(book, 1, 1, 10, hidden: true);

        sheet.WidenColumns(new Dictionary<int, double> { [1] = 50 });

        Assert.Equal(10, sheet.ColumnWidth(1));
    }

    [Fact]
    public void WidenColumns_RoundsToTwoDecimals()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.WidenColumns(new Dictionary<int, double> { [1] = 12.3456 });

        Assert.Equal(12.35, sheet.ColumnWidth(1));
    }

    [Fact]
    public void SetTabSelected_TogglesSheetView()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a")).Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.SetTabSelected(true);
        Assert.True(SheetView(book).TabSelected?.Value);

        sheet.SetTabSelected(false);
        Assert.Null(SheetView(book).TabSelected);
    }

    [Fact]
    public void RewriteFormulas_RewritesEveryFormula()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "a"))
            .WithFormula("Sheet", "C1", "SUM(A1:A2)").Build();
        using var book = new OpenWorkbook(template);
        var sheet = new ExcelSheet(book.WorksheetPart);

        sheet.RewriteFormulas(formula => formula.Replace("A1", "Z9"));

        Assert.Equal("SUM(Z9:A2)", FormulaOf(sheet, 3, 1));
    }

    private static string? TextOf(Xl.Cell? cell)
    {
        return cell?.CellValue?.Text;
    }

    private static string? FormulaOf(ExcelSheet sheet, int column, int row)
    {
        return sheet.FindCell(new CellAddress(column, row))?.CellFormula?.Text;
    }

    private static string[] Merges(OpenWorkbook book)
    {
        return book.Worksheet.Elements<Xl.MergeCells>()
            .SelectMany(list => list.Elements<Xl.MergeCell>())
            .Select(merge => merge.Reference?.Value ?? string.Empty)
            .ToArray();
    }

    private static Xl.SheetView SheetView(OpenWorkbook book)
    {
        return book.Worksheet.GetFirstChild<Xl.SheetViews>()!.GetFirstChild<Xl.SheetView>()!;
    }

    private static void AddColumns(OpenWorkbook book, uint min, uint max, double width, bool hidden = false)
    {
        book.Worksheet.InsertBefore(new Xl.Columns(new Xl.Column
        {
            Min = min,
            Max = max,
            Width = width,
            Hidden = hidden ? new BooleanValue(true) : null,
            CustomWidth = true
        }), book.Worksheet.GetFirstChild<Xl.SheetData>());
    }
}