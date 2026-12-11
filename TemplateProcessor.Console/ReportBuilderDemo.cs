using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using TemplateProcessor.Excel;

public static class ReportBuilderDemo
{
    public static void Run()
    {
        Console.WriteLine("ReportBuilderDemo");

        var template = CreateTemplate();
        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["title"] = "Звіт за тиждень",
                ["created"] = new DateTime(2026, 12, 11),
                ["amount"] = 1234.56m,
                ["active"] = true
            });
            builder.FillDown("Report", "product", new List<IReadOnlyDictionary<string, object>>
            {
                new Dictionary<string, object> { ["product"] = "Карти", ["price"] = 15600 },
                new Dictionary<string, object> { ["product"] = "Будинок", ["price"] = 200_000 },
                new Dictionary<string, object> { ["product"] = "Автомобіль", ["price"] = 45300 }
            });
            builder.FillAcross("Report", "month", new List<IReadOnlyDictionary<string, object>>
            {
                new Dictionary<string, object> { ["month"] = "Січень", ["value"] = 100 },
                new Dictionary<string, object> { ["month"] = "Лютий", ["value"] = 200 }
            });
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["total"] = new ExcelCellFormula("SUM(B5:B7)")
            });
            builder.AutoFitColumns();
        });

        var outputPath = "result-builder.xlsx";
        File.WriteAllBytes(outputPath, result);
        Console.WriteLine($"  saved: {Path.GetFullPath(outputPath)}");
    }

    private static byte[] CreateTemplate()
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();

            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            worksheetPart.Worksheet = new Worksheet(new SheetData());

            var sheets = new Sheets();
            sheets.AppendChild(new Sheet
            {
                Id = workbookPart.GetIdOfPart(worksheetPart),
                SheetId = 1,
                Name = "Report"
            });
            workbookPart.Workbook = new Workbook(sheets);

            var data = worksheetPart.Worksheet.GetFirstChild<SheetData>()!;
            AddText(data, "A1", "{title}");
            AddText(data, "C1", "{total}");
            AddText(data, "D1", "{month}");
            AddText(data, "A2", "{created}");
            AddText(data, "B2", "{amount}");
            AddText(data, "D2", "{value}");
            AddText(data, "A3", "{active}");
            AddText(data, "A5", "{product}");
            AddText(data, "B5", "{price}");
        }
        return stream.ToArray();
    }

    private static void AddText(SheetData data, string reference, string text)
    {
        var rowIndex = int.Parse(new string(reference.Where(char.IsDigit).ToArray()));
        var row = data.Elements<Row>().FirstOrDefault(existing => existing.RowIndex?.Value == rowIndex);
        if (row == null)
        {
            row = new Row { RowIndex = (uint)rowIndex };
            data.Append(row);
        }
        row.Append(new Cell
        {
            CellReference = reference,
            DataType = CellValues.InlineString,
            InlineString = new InlineString(new Text(text) { Space = SpaceProcessingModeValues.Preserve })
        });
    }
}