using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace TemplateProcessor.Tests.Helpers;

internal sealed class TestWorkbook
{
    private readonly List<SheetSpec> _sheets = new();
    private readonly List<DefinedNameSpec> _definedNames = new();
    private Action<Stylesheet>? _customizeStylesheet;

    public TestWorkbook AddSheet(string name, params (string Reference, string Text)[] cells)
    {
        var spec = new SheetSpec(name);
        foreach (var (reference, text) in cells)
        {
            spec.Cells.Add(new CellSpec(reference, text, null, false));
        }
        _sheets.Add(spec);
        return this;
    }

    public TestWorkbook AddSheetInline(string name, params (string Reference, string Text)[] cells)
    {
        var spec = new SheetSpec(name);
        foreach (var (reference, text) in cells)
        {
            spec.Cells.Add(new CellSpec(reference, text, null, true));
        }
        _sheets.Add(spec);
        return this;
    }

    public TestWorkbook WithFormula(string sheetName, string reference, string formula)
    {
        Sheet(sheetName).Cells.Add(new CellSpec(reference, null, formula, false));
        return this;
    }

    public TestWorkbook WithMerge(string sheetName, string reference)
    {
        Sheet(sheetName).Merges.Add(reference);
        return this;
    }

    public TestWorkbook WithHiddenSheet(string sheetName)
    {
        Sheet(sheetName).State = SheetStateValues.Hidden;
        return this;
    }

    public TestWorkbook WithDefinedName(string name, string text)
    {
        _definedNames.Add(new DefinedNameSpec(name, text, null));
        return this;
    }

    public TestWorkbook WithDefinedName(string name, string text, uint localSheetId)
    {
        _definedNames.Add(new DefinedNameSpec(name, text, localSheetId));
        return this;
    }

    public TestWorkbook WithStylesheet()
    {
        return WithStylesheet(_ => { });
    }

    public TestWorkbook WithStylesheet(Action<Stylesheet> customize)
    {
        _customizeStylesheet = customize;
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

            if (_customizeStylesheet != null)
            {
                var stylesPart = workbookPart.AddNewPart<WorkbookStylesPart>();
                var stylesheet = new Stylesheet();
                stylesheet.Fonts = new Fonts(new Font(new FontName { Val = new StringValue("Calibri") }, new FontSize { Val = 11 }));
                stylesheet.CellFormats = new CellFormats(new CellFormat { NumberFormatId = 0, FontId = 0 }) { Count = 1 };
                _customizeStylesheet(stylesheet);
                stylesPart.Stylesheet = stylesheet;
            }

            workbook.BookViews = new BookViews(new WorkbookView());

            var sheets = new Sheets();
            foreach (var spec in _sheets)
            {
                var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
                worksheetPart.Worksheet = new Worksheet(new SheetData());
                sheets.AppendChild(new Sheet
                {
                    Id = workbookPart.GetIdOfPart(worksheetPart),
                    SheetId = (uint)(sheets.ChildElements.Count + 1),
                    Name = spec.Name,
                    State = spec.State
                });

                var worksheet = worksheetPart.Worksheet;
                var data = worksheet.GetFirstChild<SheetData>()!;
                worksheet.InsertBefore(new SheetViews(new SheetView()), data);
                foreach (var cellSpec in spec.Cells)
                {
                    AddCell(data, cellSpec, sharedStrings);
                }
                if (spec.Merges.Count > 0)
                {
                    var mergeCells = new MergeCells();
                    foreach (var reference in spec.Merges)
                    {
                        mergeCells.AppendChild(new MergeCell { Reference = reference });
                    }
                    mergeCells.Count = (uint)spec.Merges.Count;
                    worksheet.AppendChild(mergeCells);
                }
            }
            workbook.AppendChild(sheets);

            if (_definedNames.Count > 0)
            {
                var definedNames = new DefinedNames();
                foreach (var spec in _definedNames)
                {
                    definedNames.AppendChild(new DefinedName { Name = spec.Name, Text = spec.Text, LocalSheetId = spec.LocalSheetId });
                }
                workbook.AppendChild(definedNames);
            }
        }
        return stream.ToArray();
    }

    private SheetSpec Sheet(string name)
    {
        return _sheets.FirstOrDefault(spec => spec.Name == name)
            ?? throw new InvalidOperationException($"Аркуш «{name}» не описаний у TestWorkbook.");
    }

    private static void AddCell(SheetData data, CellSpec spec, SharedStringTable sharedStrings)
    {
        var rowIndex = int.Parse(new string(spec.Reference.Where(char.IsDigit).ToArray()));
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
        var cell = new Cell { CellReference = spec.Reference };
        if (spec.Formula != null)
        {
            cell.CellFormula = new CellFormula(spec.Formula);
        }
        else if (spec.Inline)
        {
            cell.DataType = CellValues.InlineString;
            cell.InlineString = new InlineString(new Text(spec.Text!) { Space = SpaceProcessingModeValues.Preserve });
        }
        else
        {
            var index = sharedStrings.ChildElements.Count;
            sharedStrings.AppendChild(new SharedStringItem(new Text(spec.Text!) { Space = SpaceProcessingModeValues.Preserve }));
            cell.DataType = CellValues.SharedString;
            cell.CellValue = new CellValue(index.ToString());
        }
        row.Append(cell);
    }

    private sealed class SheetSpec
    {
        public SheetSpec(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public List<CellSpec> Cells { get; } = new();
        public List<string> Merges { get; } = new();
        public SheetStateValues? State { get; set; }
    }

    private sealed record CellSpec(string Reference, string? Text, string? Formula, bool Inline);

    private sealed record DefinedNameSpec(string Name, string Text, uint? LocalSheetId);
}

internal sealed class OpenWorkbook : IDisposable
{
    private readonly string? _sheetName;

    public OpenWorkbook(byte[] template, string? sheetName = null)
    {
        _sheetName = sheetName;
        var stream = new MemoryStream();
        stream.Write(template, 0, template.Length);
        stream.Position = 0;
        Document = SpreadsheetDocument.Open(stream, true);
        WorkbookPart = Document.WorkbookPart!;
        WorksheetPart = WorksheetPartOf();
        Worksheet = WorksheetPart.Worksheet;
    }

    public SpreadsheetDocument Document { get; }
    public WorkbookPart WorkbookPart { get; }
    public WorksheetPart WorksheetPart { get; }
    public Worksheet Worksheet { get; }

    public Cell Cell(string reference)
    {
        return Worksheet.GetFirstChild<SheetData>()!
            .Elements<Row>()
            .SelectMany(row => row.Elements<Cell>())
            .First(cell => cell.CellReference?.Value == reference);
    }

    public Cell? FindCell(string reference)
    {
        return Worksheet.GetFirstChild<SheetData>()!
            .Elements<Row>()
            .SelectMany(row => row.Elements<Cell>())
            .FirstOrDefault(cell => cell.CellReference?.Value == reference);
    }

    public Cell AddCell(string reference)
    {
        var rowIndex = int.Parse(new string(reference.Where(char.IsDigit).ToArray()));
        var data = Worksheet.GetFirstChild<SheetData>()!;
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
        var cell = new Cell { CellReference = reference };
        row.Append(cell);
        return cell;
    }

    public void Dispose()
    {
        Document.Dispose();
    }

    private WorksheetPart WorksheetPartOf()
    {
        var sheets = WorkbookPart.Workbook!.Sheets!.Elements<Sheet>();
        var sheet = _sheetName == null
            ? sheets.First()
            : sheets.First(candidate => candidate.Name?.Value == _sheetName);
        return (WorksheetPart)WorkbookPart.GetPartById(sheet.Id!.Value!);
    }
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
        _document.WorkbookPart!.Workbook?.DefinedNames?.Elements<DefinedName>()
            .Select(definedName => definedName.Text)
            .ToArray() ?? Array.Empty<string>();

    public (string Name, string Text, uint? LocalSheetId)[] DefinedNamesDetailed =>
        _document.WorkbookPart!.Workbook?.DefinedNames?.Elements<DefinedName>()
            .Select(definedName => (definedName.Name?.Value ?? string.Empty, definedName.Text ?? string.Empty, definedName.LocalSheetId?.Value))
            .ToArray() ?? Array.Empty<(string Name, string Text, uint? LocalSheetId)>();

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

    public string[] MergedRanges(string sheetName)
    {
        return Worksheet(sheetName).Elements<MergeCells>()
            .SelectMany(list => list.Elements<MergeCell>())
            .Select(merge => merge.Reference?.Value ?? string.Empty)
            .ToArray();
    }

    public bool IsTabSelected(string sheetName)
    {
        return Worksheet(sheetName).GetFirstChild<SheetViews>()
            ?.Elements<SheetView>().FirstOrDefault()?.TabSelected?.Value ?? false;
    }

    public uint? ActiveTab =>
        _document.WorkbookPart!.Workbook?.BookViews?.Elements<WorkbookView>().FirstOrDefault()?.ActiveTab?.Value;

    public bool? FullCalculationOnLoad =>
        _document.WorkbookPart!.Workbook?.CalculationProperties?.FullCalculationOnLoad?.Value;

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