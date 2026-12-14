using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using TemplateProcessor.Tests.Helpers;

namespace TemplateProcessor.Tests.Unit.Excel;

public class ExcelHelperTests
{
    [Fact]
    public void GetCellValue_SharedString_ReturnsText()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "{title}")).Build();
        using var book = new OpenWorkbook(template);
        var table = book.WorkbookPart.SharedStringTablePart!.SharedStringTable!;

        Assert.Equal("{title}", ExcelHelper.GetCellValue(book.Cell("A1"), table));
    }

    [Fact]
    public void GetCellValue_Numeric_ReturnsRawText()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        book.AddCell("B1").CellValue = new CellValue("42");
        var table = book.WorkbookPart.SharedStringTablePart!.SharedStringTable!;

        Assert.Equal("42", ExcelHelper.GetCellValue(book.Cell("B1"), table));
    }

    [Fact]
    public void GetCellValue_CellWithoutValue_ReturnsNull()
    {
        var template = new TestWorkbook().AddSheet("Sheet", ("A1", "x")).Build();
        using var book = new OpenWorkbook(template);
        book.AddCell("B1");
        var table = book.WorkbookPart.SharedStringTablePart!.SharedStringTable!;

        Assert.Null(ExcelHelper.GetCellValue(book.Cell("B1"), table));
    }

    [Fact]
    public void ReplaceInExcel_ReplacesInAllCells()
    {
        var template = new TestWorkbook().AddSheet("Sheet",
            ("A1", "hello world"), ("A2", "hello")).Build();
        var stream = Expandable(template);

        using (var document = SpreadsheetDocument.Open(stream, true))
        {
            ExcelHelper.ReplaceInExcel(document, "hello", "bye");
        }

        using var book = new ResultBook(stream.ToArray());
        Assert.Equal("bye world", book.Text("Sheet", "A1"));
        Assert.Equal("bye", book.Text("Sheet", "A2"));
    }

    [Fact]
    public void ReplaceInExcel_IgnoresInlineStringCells()
    {
        var template = new TestWorkbook().AddSheetInline("Sheet", ("A1", "{{Account.Name}}")).Build();
        var stream = Expandable(template);

        using (var document = SpreadsheetDocument.Open(stream, true))
        {
            ExcelHelper.ReplaceInExcel(document, "{{Account.Name}}", "Іван");
        }

        using var book = new ResultBook(stream.ToArray());
        Assert.Equal("{{Account.Name}}", book.Text("Sheet", "A1"));
    }

    private static MemoryStream Expandable(byte[] template)
    {
        var stream = new MemoryStream();
        stream.Write(template, 0, template.Length);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void SetCellValue_CreatesSharedStringTableWhenMissing()
    {
        using var stream = new MemoryStream();
        using var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook);
        var workbookPart = document.AddWorkbookPart();
        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        worksheetPart.Worksheet = new Worksheet(new SheetData());
        workbookPart.Workbook = new Workbook(new Sheets());
        var row = new Row { RowIndex = 1 };
        worksheetPart.Worksheet.GetFirstChild<SheetData>()!.Append(row);
        var cell = new Cell { CellReference = "A1" };
        row.Append(cell);

        ExcelHelper.SetCellValue(cell, "новий текст", workbookPart);

        Assert.Equal(CellValues.SharedString, cell.DataType?.Value);
        Assert.Equal("0", cell.CellValue!.Text);
        Assert.Equal("новий текст",
            workbookPart.SharedStringTablePart!.SharedStringTable!.Elements<SharedStringItem>().Single().InnerText);
    }

    [Fact]
    public void SetCellValue_DeduplicatesIdenticalText()
    {
        using var stream = new MemoryStream();
        using var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook);
        var workbookPart = document.AddWorkbookPart();
        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        worksheetPart.Worksheet = new Worksheet(new SheetData());
        workbookPart.Workbook = new Workbook(new Sheets());
        var row = new Row { RowIndex = 1 };
        worksheetPart.Worksheet.GetFirstChild<SheetData>()!.Append(row);
        var first = new Cell { CellReference = "A1" };
        var second = new Cell { CellReference = "B1" };
        row.Append(first);
        row.Append(second);

        ExcelHelper.SetCellValue(first, "текст", workbookPart);
        ExcelHelper.SetCellValue(second, "текст", workbookPart);

        Assert.Equal("0", first.CellValue!.Text);
        Assert.Equal("0", second.CellValue!.Text);
        Assert.Single(workbookPart.SharedStringTablePart!.SharedStringTable!.Elements<SharedStringItem>());
    }
}