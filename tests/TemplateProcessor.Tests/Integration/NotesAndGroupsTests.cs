using TemplateProcessor.Excel;
using TemplateProcessor.Tests.Helpers;

namespace TemplateProcessor.Tests.Integration;

public class NotesAndGroupsTests
{
    #region Примітки

    [Fact]
    public void ReplaceKeys_ValueWithNote_WritesValueAndHiddenNote()
    {
        var template = new TestWorkbook().AddSheet("Report", ("B2", "{amount}")).Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.NoteAuthor = "Creatio";
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["amount"] = new ExcelCellValue(12.5m, "Джерело: Creatio\nЗаявка № 46417")
            });
        });

        using var book = new ResultBook(result);
        Assert.Equal("12.5", book.Text("Report", "B2"));
        Assert.Equal("Creatio:\nДжерело: Creatio\nЗаявка № 46417", Assert.Single(book.Notes("Report")).Value);
        Assert.Equal("B2", book.Notes("Report").Keys.Single());
        Assert.Equal(new[] { "Creatio" }, book.NoteAuthors("Report"));
        Assert.Equal(new[] { (1, 1) }, book.NoteShapes("Report"));
        Assert.Contains("visibility:hidden", book.VmlText("Report"));
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void ReplaceKeys_NoteWithoutAuthor_HasOnlyText()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{name}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["name"] = new ExcelCellValue("ТОВ «Л-Корп»", "Джерело: Vkursi")
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Джерело: Vkursi", book.Notes("Report")["A1"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ReplaceKeys_EmptyValueWithNote_NoNote(string? value)
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{name}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["name"] = new ExcelCellValue(value!, "Джерело: Vkursi")
        }));

        using var book = new ResultBook(result);
        Assert.Empty(book.Notes("Report"));
        Assert.Empty(book.NoteShapes("Report"));
        Assert.Null(book.Text("Report", "A1"));
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void ReplaceKeys_KeyInsideText_NoteFromValue()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "Клієнт: {name}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["name"] = new ExcelCellValue("Л-Корп", "нотатка")
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Клієнт: Л-Корп", book.Text("Report", "A1"));
        Assert.Equal("нотатка", book.Notes("Report")["A1"]);
    }

    [Fact]
    public void ReplaceKeys_SameCellTwice_NoteReplacedNotDuplicated()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{a}"), ("A2", "{b}")).Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object> { ["a"] = new ExcelCellValue(1, "перша") });
            builder.ReplaceKeys(new Dictionary<string, object> { ["b"] = new ExcelCellValue(2, "друга") });
        });

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "A1", "A2" }, book.Notes("Report").Keys.OrderBy(k => k).ToArray());
        Assert.Equal(new[] { (0, 0), (1, 0) }, book.NoteShapes("Report").OrderBy(s => s.Row).ToArray());
        var vml = book.VmlText("Report");
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(vml, "id=\"_x0000_t202\"").Count);
        Assert.Contains("_x0000_s1025", vml);
        Assert.Contains("_x0000_s1026", vml);
    }

    [Fact]
    public void Notes_OnTwoSheets_UseDifferentShapeIdBlocks()
    {
        var template = new TestWorkbook()
            .AddSheet("First", ("A1", "{a}"))
            .AddSheet("Second", ("A1", "{b}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["a"] = new ExcelCellValue(1, "x"),
            ["b"] = new ExcelCellValue(2, "y")
        }));

        using var book = new ResultBook(result);
        Assert.Contains("data=\"1\"", book.VmlText("First"));
        Assert.Contains("data=\"2\"", book.VmlText("Second"));
        Assert.Contains("_x0000_s2049", book.VmlText("Second"));
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void FillDown_NotesOnEveryRow_EarlierNoteBelowIsShifted()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "Товар"),
                ("A2", "{item}"),
                ("B2", "{price}"),
                ("A4", "{total}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys("Report", new Dictionary<string, object> { ["total"] = new ExcelCellValue(30, "підсумок") });
            builder.FillDown("Report", "item", new List<IReadOnlyDictionary<string, object>>
            {
                new Dictionary<string, object> { ["item"] = "А", ["price"] = new ExcelCellValue(10, "ціна А") },
                new Dictionary<string, object> { ["item"] = "Б", ["price"] = new ExcelCellValue(null!, "ціна Б") },
                new Dictionary<string, object> { ["item"] = "В", ["price"] = new ExcelCellValue(20, "ціна В") }
            });
        });

        using var book = new ResultBook(result);
        var notes = book.Notes("Report");
        Assert.Equal("ціна А", notes["B2"]);
        Assert.False(notes.ContainsKey("B3"));
        Assert.Equal("ціна В", notes["B4"]);
        Assert.Equal("підсумок", notes["A6"]);
        Assert.Equal("30", book.Text("Report", "A6"));
        Assert.Equal(new[] { (1, 1), (3, 1), (5, 0) }, book.NoteShapes("Report").OrderBy(s => s.Row).ToArray());
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    #endregion

    #region Видалення рядка-зразка

    [Fact]
    public void FillDown_NoRowsAndRemoveFlag_DeletesTemplateRowAndShiftsEverythingUp()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "Заголовок"),
                ("A2", "{item}"),
                ("B2", "{price}"),
                ("A3", "Всього"),
                ("A4", "Примітки"),
                ("A6", "{after}"))
            .WithFormula("Report", "B1", "5")
            .WithFormula("Report", "B3", "SUM(B1:B2)")
            .WithFormula("Report", "C1", "B2")
            .WithFormula("Report", "B5", "B3*2+$B$3")
            .WithMerge("Report", "A4:B4")
            .WithMerge("Report", "C2:D2")
            .WithDefinedName("Total", "'Report'!$B$3")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.FillDown("Report", "item", new List<IReadOnlyDictionary<string, object>>(), true);
            builder.ReplaceKeys(new Dictionary<string, object> { ["after"] = "далі" });
        });

        using var book = new ResultBook(result);
        Assert.Equal("Всього", book.Text("Report", "A2"));
        Assert.Equal("SUM(B1:B1)", book.Formula("Report", "B2"));
        Assert.Equal("#REF!", book.Formula("Report", "C1"));
        Assert.Equal("Примітки", book.Text("Report", "A3"));
        Assert.Equal("B2*2+$B$2", book.Formula("Report", "B4"));
        Assert.Equal("далі", book.Text("Report", "A5"));
        Assert.Equal(new[] { "A3:B3" }, book.MergedRanges("Report"));
        Assert.Equal(new[] { "'Report'!$B$2" }, book.DefinedNames);
        Assert.Null(book.Cell("Report", "A6"));
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void FillDown_NoRowsWithoutFlag_KeepsClearedTemplateRow()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A2", "{item}"), ("A3", "Всього"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
            builder.FillDown("Report", "item", new List<IReadOnlyDictionary<string, object>>()));

        using var book = new ResultBook(result);
        Assert.Null(book.Text("Report", "A2"));
        Assert.Equal("Всього", book.Text("Report", "A3"));
    }

    [Fact]
    public void FillDown_NoRowsAndRemoveFlag_NotesFollowAndNoteOnDeletedRowGoes()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A2", "{item}"),
                ("C2", "{on_template_row}"),
                ("A4", "{total}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["on_template_row"] = new ExcelCellValue(1, "зникне"),
                ["total"] = new ExcelCellValue(2, "лишиться")
            });
            builder.FillDown("Report", "item", new List<IReadOnlyDictionary<string, object>>(), true);
        });

        using var book = new ResultBook(result);
        Assert.Equal(new Dictionary<string, string> { ["A3"] = "лишиться" }, book.Notes("Report"));
        Assert.Equal(new[] { (2, 0) }, book.NoteShapes("Report"));
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void FillDown_NoRowsAndRemoveFlag_RangeEndingOnTemplateRowShrinks()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "Зарплата"),
                ("A2", "Оренда"),
                ("A3", "{opex_caption}"),
                ("A4", "ВСЬОГО"))
            .WithFormula("Report", "B4", "SUM(B1:B3)")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
            builder.FillDown("Report", "opex_caption", new List<IReadOnlyDictionary<string, object>>(), true));

        using var book = new ResultBook(result);
        Assert.Equal("ВСЬОГО", book.Text("Report", "A3"));
        Assert.Equal("SUM(B1:B2)", book.Formula("Report", "B3"));
    }

    [Theory]
    [InlineData(0, "$B$9:$B$11", "B6", "A4>$B$9")]
    [InlineData(3, "$B$12:$B$14", "B9", "A7>$B$12")]
    public void FillDown_ValidationAndFormattingFormulasFollowRows(int rows, string listSource, string validatedCell, string ruleFormula)
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A2", "{item}"),
                ("B7", "Вибір"),
                ("B10", "перший"),
                ("B11", "другий"),
                ("B12", "третій"))
            .Build();
        template = WithRules(template, "B7", "$B$10:$B$12", "A5", "A5>$B$10");

        var result = ExcelReportBuilder.Build(template, builder => builder.FillDown("Report", "item",
            Enumerable.Range(0, rows).Select(i => (IReadOnlyDictionary<string, object>)new Dictionary<string, object> { ["item"] = i }).ToList(),
            true));

        using var book = new ResultBook(result);
        var (sqref, formula, formattingSqref, formattingFormula) = book.Rules("Report");
        Assert.Equal(validatedCell, sqref);
        Assert.Equal(listSource, formula);
        Assert.Equal(ruleFormula.Split('>')[0], formattingSqref);
        Assert.Equal(ruleFormula, formattingFormula);
    }

    [Fact]
    public void FillDown_SharedFormulas_AreExpandedSoCopiesKeepFormulas()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "1"), ("A2", "{item}"), ("A3", "3"))
            .AddSheet("Other", ("B1", "x"))
            .WithFormula("Report", "C1", "A1*2+Other!B1")
            .WithFormula("Report", "C2", "")
            .WithFormula("Report", "C3", "")
            .Build();
        template = WithSharedFormula(template, "C1:C3", "C1", "C2", "C3");

        var result = ExcelReportBuilder.Build(template, builder => builder.FillDown("Report", "item",
            new List<IReadOnlyDictionary<string, object>>
            {
                new Dictionary<string, object> { ["item"] = 10 },
                new Dictionary<string, object> { ["item"] = 20 }
            }));

        using var book = new ResultBook(result);
        Assert.Equal("A1*2+Other!B1", book.Formula("Report", "C1"));
        Assert.Equal("A2*2+Other!B2", book.Formula("Report", "C2"));
        // Копія рядка-зразка, як і раніше, не зсуває посилання на інші аркуші (на відміну від розгортання).
        Assert.Equal("A3*2+Other!B2", book.Formula("Report", "C3"));
        Assert.Equal("A4*2+Other!B3", book.Formula("Report", "C4"));
        Assert.Null(book.Cell("Report", "C4")!.CellFormula!.FormulaType);
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void FillDown_RemovingRowWithSharedFormulaMaster_KeepsFollowers()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{item}"), ("A2", "2"), ("A3", "3"))
            .WithFormula("Report", "C1", "A1*2")
            .WithFormula("Report", "C2", "")
            .WithFormula("Report", "C3", "")
            .Build();
        template = WithSharedFormula(template, "C1:C3", "C1", "C2", "C3");

        var result = ExcelReportBuilder.Build(template, builder =>
            builder.FillDown("Report", "item", new List<IReadOnlyDictionary<string, object>>(), true));

        using var book = new ResultBook(result);
        Assert.Equal("A1*2", book.Formula("Report", "C1"));
        Assert.Equal("A2*2", book.Formula("Report", "C2"));
    }

    private static byte[] WithSharedFormula(byte[] template, string range, string master, params string[] cells)
    {
        var stream = new MemoryStream();
        stream.Write(template, 0, template.Length);
        using (var document = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(stream, true))
        {
            var part = document.WorkbookPart!.WorksheetParts.First(p =>
                p.Worksheet.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>().Any(c => c.CellReference!.Value == master));
            foreach (var cell in part.Worksheet.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>().Where(c => c.CellReference!.Value == master || cells.Contains(c.CellReference!.Value)))
            {
                cell.CellFormula!.FormulaType = DocumentFormat.OpenXml.Spreadsheet.CellFormulaValues.Shared;
                cell.CellFormula.SharedIndex = 0U;
                if (cell.CellReference!.Value == master)
                {
                    cell.CellFormula.Reference = range;
                }
                else
                {
                    cell.CellFormula.Text = string.Empty;
                }
            }
            part.Worksheet.Save();
        }
        return stream.ToArray();
    }

    private static byte[] WithRules(byte[] template, string validated, string listSource, string formatted, string formattingFormula)
    {
        var stream = new MemoryStream();
        stream.Write(template, 0, template.Length);
        using (var document = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(stream, true))
        {
            var part = document.WorkbookPart!.WorksheetParts.First();
            var worksheet = part.Worksheet;
            var data = worksheet.GetFirstChild<DocumentFormat.OpenXml.Spreadsheet.SheetData>()!;
            data.InsertAfterSelf(new DocumentFormat.OpenXml.Spreadsheet.DataValidations(
                new DocumentFormat.OpenXml.Spreadsheet.DataValidation(new DocumentFormat.OpenXml.Spreadsheet.Formula1(listSource))
                {
                    Type = DocumentFormat.OpenXml.Spreadsheet.DataValidationValues.List,
                    SequenceOfReferences = new DocumentFormat.OpenXml.ListValue<DocumentFormat.OpenXml.StringValue> { InnerText = validated }
                })
            { Count = 1 });
             data.InsertAfterSelf(new DocumentFormat.OpenXml.Spreadsheet.ConditionalFormatting(
                new DocumentFormat.OpenXml.Spreadsheet.ConditionalFormattingRule(
                    new DocumentFormat.OpenXml.Spreadsheet.Formula(formattingFormula))
                { Type = DocumentFormat.OpenXml.Spreadsheet.ConditionalFormatValues.Expression, Priority = 1 })
            { SequenceOfReferences = new DocumentFormat.OpenXml.ListValue<DocumentFormat.OpenXml.StringValue> { InnerText = formatted } });
           worksheet.Save();
        }
        return stream.ToArray();
    }

    #endregion

    #region Групи

    [Fact]
    public void FillDownGroups_MergesGroupColumnsAcrossGroupRows()
    {
        var result = ExcelReportBuilder.Build(OwnershipTemplate(), builder =>
            builder.FillDownGroups("Резюме", "own_company", new List<IReadOnlyList<IReadOnlyDictionary<string, object>>>
            {
                new List<IReadOnlyDictionary<string, object>>
                {
                    Row(("own_company", "ТОВ «А» (111)"), ("own_owner", "Іван"), ("own_share", 0.5m), ("own_comment", "коментар")),
                    Row(("own_company", "не має з'явитись"), ("own_owner", "Петро"), ("own_share", 0.5m))
                },
                new List<IReadOnlyDictionary<string, object>>
                {
                    Row(("own_company", "ФОП Б (222)"), ("own_owner", "Б"), ("own_share", 1m))
                }
            }, new[] { "own_company", "own_comment" }));

        using var book = new ResultBook(result);
        Assert.Equal("ТОВ «А» (111)", book.Text("Резюме", "A3"));
        Assert.Null(book.Text("Резюме", "A4"));
        Assert.Equal("Іван", book.Text("Резюме", "B3"));
        Assert.Equal("Петро", book.Text("Резюме", "B4"));
        Assert.Equal("коментар", book.Text("Резюме", "F3"));
        Assert.Null(book.Text("Резюме", "F4"));
        Assert.Equal("ФОП Б (222)", book.Text("Резюме", "A5"));
        Assert.Equal("1", book.Text("Резюме", "D5"));
        Assert.Equal("Штат:", book.Text("Резюме", "A6"));
        Assert.Equal(
            new[] { "A3:A4", "B2:C2", "B3:C3", "B4:C4", "B5:C5", "F3:I4", "F5:I5" },
            book.MergedRanges("Резюме").OrderBy(r => r).ToArray());
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void FillDownGroups_GroupWithoutRows_TakesOneRow()
    {
        var result = ExcelReportBuilder.Build(OwnershipTemplate(), builder =>
            builder.FillDownGroups("Резюме", "own_company", new List<IReadOnlyList<IReadOnlyDictionary<string, object>>>
            {
                new List<IReadOnlyDictionary<string, object>>(),
                new List<IReadOnlyDictionary<string, object>> { Row(("own_company", "ТОВ «В»"), ("own_owner", "Олег")) }
            }, new[] { "own_company", "own_comment" }));

        using var book = new ResultBook(result);
        Assert.Null(book.Text("Резюме", "A3"));
        Assert.Equal("ТОВ «В»", book.Text("Резюме", "A4"));
        Assert.Equal("Штат:", book.Text("Резюме", "A5"));
    }

    [Fact]
    public void FillDownGroups_NoGroupsAndRemoveFlag_DeletesTemplateRow()
    {
        var result = ExcelReportBuilder.Build(OwnershipTemplate(), builder =>
            builder.FillDownGroups("Резюме", "own_company", new List<IReadOnlyList<IReadOnlyDictionary<string, object>>>(),
                new[] { "own_company", "own_comment" }, true));

        using var book = new ResultBook(result);
        Assert.Equal("Штат:", book.Text("Резюме", "A3"));
        Assert.Equal(new[] { "B2:C2" }, book.MergedRanges("Резюме"));
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    [Fact]
    public void FillDownGroups_NotesOnGroupCellAndOwnerCells()
    {
        var result = ExcelReportBuilder.Build(OwnershipTemplate(), builder =>
            builder.FillDownGroups("Резюме", "own_company", new List<IReadOnlyList<IReadOnlyDictionary<string, object>>>
            {
                new List<IReadOnlyDictionary<string, object>>
                {
                    Row(("own_company", new ExcelCellValue("ТОВ «А»", "компанія")), ("own_owner", new ExcelCellValue("Іван", "власник 1"))),
                    Row(("own_company", new ExcelCellValue("ТОВ «А»", "компанія")), ("own_owner", new ExcelCellValue("Петро", "власник 2")))
                }
            }, new[] { "own_company", "own_comment" }));

        using var book = new ResultBook(result);
        var notes = book.Notes("Резюме");
        Assert.Equal(new[] { "A3", "B3", "B4" }, notes.Keys.OrderBy(k => k).ToArray());
        Assert.True(book.ValidationErrors().Length == 0, string.Join("\n", book.ValidationErrors()));
    }

    private static byte[] OwnershipTemplate()
    {
        return new TestWorkbook()
            .AddSheet("Резюме",
                ("A2", "Назва компанії"),
                ("B2", "Власник"),
                ("D2", "% (статут)"),
                ("A3", "{own_company}"),
                ("B3", "{own_owner}"),
                ("D3", "{own_share}"),
                ("F3", "{own_comment}"),
                ("A4", "Штат:"))
            .WithMerge("Резюме", "B2:C2")
            .WithMerge("Резюме", "B3:C3")
            .WithMerge("Резюме", "F3:I3")
            .Build();
    }

    #endregion

    private static IReadOnlyDictionary<string, object> Row(params (string Key, object Value)[] values)
    {
        return values.ToDictionary(pair => pair.Key, pair => pair.Value);
    }
}
