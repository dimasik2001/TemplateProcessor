using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace TemplateProcessor.Tests;

internal sealed class TestWorkbook
{
    private readonly List<SheetSpec> _sheets = new();
    private readonly List<(string Name, string Text)> _definedNames = new();

    public TestWorkbook AddSheet(string name, params (string Reference, string Text)[] cells)
    {
        _sheets.Add(new SheetSpec(name, cells));
        return this;
    }

    public TestWorkbook WithDefinedName(string name, string text)
    {
        _definedNames.Add((name, text));
        return this;
    }

    public byte[] Build()
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            var workbook = new Workbook();
            workbookPart.Workbook = workbook;

            var sharedStrings = new SharedStringTable();
            workbookPart.AddNewPart<SharedStringTablePart>().SharedStringTable = sharedStrings;

            var sheets = new Sheets();
            foreach (var spec in _sheets)
            {
                var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
                worksheetPart.Worksheet = new Worksheet(new SheetData());
                sheets.AppendChild(new Sheet
                {
                    Id = workbookPart.GetIdOfPart(worksheetPart),
                    SheetId = (uint)(sheets.ChildElements.Count + 1),
                    Name = spec.Name
                });

                var data = worksheetPart.Worksheet.GetFirstChild<SheetData>()!;
                foreach (var (reference, text) in spec.Cells)
                {
                    AddText(data, reference, text, sharedStrings);
                }
            }
            workbook.AppendChild(sheets);

            if (_definedNames.Count > 0)
            {
                var definedNames = new DefinedNames();
                foreach (var (name, text) in _definedNames)
                {
                    definedNames.AppendChild(new DefinedName { Name = name, Text = text });
                }
                workbook.AppendChild(definedNames);
            }
        }
        return stream.ToArray();
    }

    private static void AddText(SheetData data, string reference, string text, SharedStringTable sharedStrings)
    {
        var rowIndex = int.Parse(new string(reference.Where(char.IsDigit).ToArray()));
        var row = data.Elements<Row>().FirstOrDefault(existing => existing.RowIndex?.Value == rowIndex);
        if (row == null)
        {
            row = new Row { RowIndex = (uint)rowIndex };
            var next = data.Elements<Row>().FirstOrDefault(existing => existing.RowIndex?.Value > rowIndex);
            if (next != null)
            {
                next.InsertBeforeSelf(row);
            }
            else
            {
                data.Append(row);
            }
        }
        var index = sharedStrings.ChildElements.Count;
        sharedStrings.AppendChild(new SharedStringItem(new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
        row.Append(new Cell
        {
            CellReference = reference,
            DataType = CellValues.SharedString,
            CellValue = new CellValue(index.ToString())
        });
    }

    private sealed record SheetSpec(string Name, (string Reference, string Text)[] Cells);
}

internal sealed class ResultBook : IDisposable
{
    private readonly SpreadsheetDocument _document;

    public ResultBook(byte[] bytes)
    {
        _document = SpreadsheetDocument.Open(new MemoryStream(bytes), false);
    }

    public string[] SheetNames =>
        _document.WorkbookPart!.Workbook!.Sheets!.Elements<Sheet>()
            .Select(sheet => sheet.Name?.Value ?? string.Empty)
            .ToArray();

    public string[] DefinedNames =>
        _document.WorkbookPart!.Workbook!.DefinedNames?.Elements<DefinedName>()
            .Select(definedName => definedName.Text)
            .ToArray() ?? Array.Empty<string>();

    public Cell? Cell(string sheetName, string reference)
    {
        return Worksheet(sheetName).GetFirstChild<SheetData>()
            ?.Elements<Row>()
            .SelectMany(row => row.Elements<Cell>())
            .FirstOrDefault(cell => cell.CellReference?.Value == reference);
    }

    public string? Text(string sheetName, string reference)
    {
        var cell = Cell(sheetName, reference);
        if (cell == null)
        {
            return null;
        }
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            var table = _document.WorkbookPart!.SharedStringTablePart!.SharedStringTable!;
            return table.ChildElements[int.Parse(cell.CellValue!.Text)].InnerText;
        }
        if (cell.DataType?.Value == CellValues.InlineString)
        {
            return cell.InlineString?.InnerText;
        }
        return cell.CellValue?.Text;
    }

    public string? Formula(string sheetName, string reference)
    {
        return Cell(sheetName, reference)?.CellFormula?.Text;
    }

    public double? ColumnWidth(string sheetName, int column)
    {
        var columns = Worksheet(sheetName).GetFirstChild<Columns>();
        if (columns == null)
        {
            return null;
        }
        foreach (var width in columns.Elements<Column>())
        {
            if ((int)(width.Min?.Value ?? 0) <= column && column <= (int)(width.Max?.Value ?? 0))
            {
                return width.Width?.Value;
            }
        }
        return null;
    }

    private Worksheet Worksheet(string sheetName)
    {
        var workbookPart = _document.WorkbookPart!;
        var sheet = workbookPart.Workbook!.Sheets!.Elements<Sheet>()
            .First(candidate => candidate.Name?.Value == sheetName);
        var part = (WorksheetPart)workbookPart.GetPartById(sheet.Id!.Value!);
        return part.Worksheet;
    }

    public void Dispose()
    {
        _document.Dispose();
    }
}