using DocumentFormat.OpenXml.Spreadsheet;
using System.Globalization;
using TemplateProcessor.Excel;
using TemplateProcessor.Tests.Helpers;

namespace TemplateProcessor.Tests.Integration;

public class ReportBuilderTests
{
    [Fact]
    public void ReplaceKeys_WritesTypedValues()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "{title}"),
                ("A2", "{created}"),
                ("B2", "{amount}"),
                ("A3", "{active}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["title"] = "Звіт",
            ["created"] = new DateTime(2026, 12, 11),
            ["amount"] = 12.34m,
            ["active"] = true
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Звіт", book.Text("Report", "A1"));
        AssertDate(book, "Report", "A2", new DateTime(2026, 12, 11));
        Assert.Equal("12.34", book.Text("Report", "B2"));
        Assert.Equal("1", book.Text("Report", "A3"));
    }

    [Fact]
    public void ReplaceKeys_KeepsSurroundingText()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "Звіт: {title}, версія {version}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["title"] = "тижневий",
            ["version"] = 2
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Звіт: тижневий, версія 2", book.Text("Report", "A1"));
    }

    [Fact]
    public void ReplaceKeys_SpreadsListOverKeyCells()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "{item}"),
                ("A2", "{item}"),
                ("A3", "{item}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["item"] = new List<object> { "перший", "другий", "третій" }
        }));

        using var book = new ResultBook(result);
        Assert.Equal("перший", book.Text("Report", "A1"));
        Assert.Equal("другий", book.Text("Report", "A2"));
        Assert.Equal("третій", book.Text("Report", "A3"));
    }

    [Fact]
    public void FillDown_ExpandsTemplateRow()
    {
        var result = ExcelReportBuilder.Build(ReportWithProducts(), builder => builder.FillDown("Report", "product", Rows()));

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A5"));
        Assert.Equal("15600", book.Text("Report", "B5"));
        Assert.Equal("Будинок", book.Text("Report", "A6"));
        Assert.Equal("200000", book.Text("Report", "B6"));
        Assert.Equal("Автомобіль", book.Text("Report", "A7"));
        Assert.Equal("45300", book.Text("Report", "B7"));
    }

    [Fact]
    public void FillDown_ShiftsRowsBelowTheAnchor()
    {
        var result = ExcelReportBuilder.Build(ReportWithProducts(), builder =>
        {
            builder.FillDown("Report", "product", Rows());
            builder.ReplaceKeys(new Dictionary<string, object> { ["footer"] = "Підвал" });
        });

        using var book = new ResultBook(result);
        Assert.Equal("Підвал", book.Text("Report", "A11"));
        Assert.Null(book.Text("Report", "A9"));
    }

    [Fact]
    public void FillDown_ShiftsFormulaReferences()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A5", "{product}"),
                ("B5", "{price}"),
                ("C1", "{total}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["total"] = new ExcelCellFormula("SUM(B5:B7)")
            });
            builder.FillDown("Report", "product", Rows());
        });

        using var book = new ResultBook(result);
        Assert.Equal("SUM(B5:B9)", book.Formula("Report", "C1"));
    }

    [Fact]
    public void FillDown_ShiftsDefinedNames()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A5", "{product}"),
                ("B5", "{price}"))
            .WithDefinedName("Total", "'Report'!$B$7")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.FillDown("Report", "product", Rows()));

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "'Report'!$B$9" }, book.DefinedNames);
    }

    [Fact]
    public void ExcelCellFormula_ReplacesRowToken()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("C3", "{formula}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["formula"] = new ExcelCellFormula("ROW({row})")
        }));

        using var book = new ResultBook(result);
        Assert.Equal("ROW(3)", book.Formula("Report", "C3"));
    }

    [Fact]
    public void FillAcross_CopiesTemplateColumns()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("D1", "{month}"),
                ("D2", "{value}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.FillAcross("Report", "month", Columns()));

        using var book = new ResultBook(result);
        Assert.Equal("Січень", book.Text("Report", "D1"));
        Assert.Equal("100", book.Text("Report", "D2"));
        Assert.Equal("Лютий", book.Text("Report", "E1"));
        Assert.Equal("200", book.Text("Report", "E2"));
    }

    [Fact]
    public void FillAcross_ThrowsWhenTargetColumnsOccupied()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("D1", "{month}"),
                ("D2", "{value}"),
                ("E1", "busy"))
            .Build();

        Assert.Throws<InvalidOperationException>(() => ExcelReportBuilder.Build(template, builder =>
        {
            builder.FillAcross("Report", "month", Columns());
        }));
    }

    [Fact]
    public void RepeatColumnBlock_RepeatsBlock()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A5", "{product}"),
                ("B5", "{price}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.RepeatColumnBlock("Report", "product", width: 2, count: 3);
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["product"] = "Товар",
                ["price"] = 10
            });
        });

        using var book = new ResultBook(result);
        Assert.Equal("Товар", book.Text("Report", "A5"));
        Assert.Equal("Товар", book.Text("Report", "C5"));
        Assert.Equal("Товар", book.Text("Report", "E5"));
        Assert.Equal("10", book.Text("Report", "B5"));
        Assert.Equal("10", book.Text("Report", "D5"));
        Assert.Equal("10", book.Text("Report", "F5"));
    }

    [Fact]
    public void AutoFitColumns_WidensColumnWithFilledCell()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["title"] = "Дуже довгий заголовок звіту"
            });
            builder.AutoFitColumns();
        });

        using var book = new ResultBook(result);
        var width = book.ColumnWidth("Report", 1);
        Assert.NotNull(width);
        Assert.True(width > 8.43, $"Column width is {width}");
    }

    [Fact]
    public void ClearUnusedKeys_RemovesUnfilledKeys()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "Сума: {known} балів"),
                ("B1", "{orphan}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["known"] = 42
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Сума: 42 балів", book.Text("Report", "A1"));
        Assert.Null(book.Text("Report", "B1"));
    }

    [Fact]
    public void HasSheet_And_DeleteSheet()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .AddSheet("Log", ("A1", "{entry}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            Assert.True(builder.HasSheet("Report"));
            Assert.True(builder.HasSheet("Log"));
            Assert.False(builder.HasSheet("Missing"));

            builder.DeleteSheet("Log");

            Assert.False(builder.HasSheet("Log"));
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["title"] = "Звіт",
                ["entry"] = "Запис"
            });
        });

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "Report" }, book.SheetNames);
        Assert.Equal("Звіт", book.Text("Report", "A1"));
    }

    [Fact]
    public void RenameSheet_RewritesFormulaReferences()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "{target}"),
                ("C1", "{formula}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["target"] = "Значення",
                ["formula"] = new ExcelCellFormula("'Report'!A1")
            });
            builder.RenameSheet("Report", "Main");
        });

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "Main" }, book.SheetNames);
        Assert.Equal("'Main'!A1", book.Formula("Main", "C1"));
    }

    [Fact]
    public void ReplaceKeys_SheetScopedToGivenSheet()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .AddSheet("Log", ("A1", "{title}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys("Report", new Dictionary<string, object>
        {
            ["title"] = "Звіт"
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Звіт", book.Text("Report", "A1"));
        Assert.Null(book.Text("Log", "A1"));
    }

    [Fact]
    public void ReplaceKeys_UnknownSheet_NoOp()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{title}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys("Missing", new Dictionary<string, object>
        {
            ["title"] = "Звіт"
        }));

        using var book = new ResultBook(result);
        Assert.Null(book.Text("Report", "A1"));
    }

    [Fact]
    public void ReplaceKeys_NullValue_ClearsCell()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{title}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["title"] = null!
        }));

        using var book = new ResultBook(result);
        Assert.Null(book.Text("Report", "A1"));
    }

    [Fact]
    public void ReplaceKeys_ShortList_ClearsExtraKeyCells()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{item}"), ("A2", "{item}"), ("A3", "{item}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["item"] = new List<object> { "перший", "другий" }
        }));

        using var book = new ResultBook(result);
        Assert.Equal("перший", book.Text("Report", "A1"));
        Assert.Equal("другий", book.Text("Report", "A2"));
        Assert.Null(book.Text("Report", "A3"));
    }

    [Fact]
    public void ReplaceKeys_LongList_IgnoresExtraItems()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{item}"), ("A2", "{item}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["item"] = new List<object> { "перший", "другий", "третій" }
        }));

        using var book = new ResultBook(result);
        Assert.Equal("перший", book.Text("Report", "A1"));
        Assert.Equal("другий", book.Text("Report", "A2"));
    }

    [Fact]
    public void ReplaceKeys_OrphanKeyInMixedText_IsCleared()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "Сума: {known}, Бали: {orphan}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["known"] = 42
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Сума: 42, Бали: ", book.Text("Report", "A1"));
    }

    [Fact]
    public void ReplaceKeys_InlineStringTemplate()
    {
        var template = new TestWorkbook().AddSheetInline("Report", ("A1", "{title}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["title"] = "Звіт"
        }));

        using var book = new ResultBook(result);
        Assert.Equal("Звіт", book.Text("Report", "A1"));
    }

    [Fact]
    public void ReplaceKeys_NumberTypes_AreInvariant()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A1", "{n1}"), ("B1", "{n2}"), ("C1", "{n3}"), ("D1", "{n4}"), ("E1", "{n5}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["n1"] = 42,
            ["n2"] = 9007199254740993L,
            ["n3"] = 1.5d,
            ["n4"] = 12.34m,
            ["n5"] = 2.5f
        }));

        using var book = new ResultBook(result);
        Assert.Equal("42", book.Text("Report", "A1"));
        Assert.Equal("9007199254740993", book.Text("Report", "B1"));
        Assert.Equal("1.5", book.Text("Report", "C1"));
        Assert.Equal("12.34", book.Text("Report", "D1"));
        Assert.Equal("2.5", book.Text("Report", "E1"));
    }

    [Fact]
    public void Build_RequestsFullCalculationOnOpen()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{title}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.ReplaceKeys(new Dictionary<string, object>
        {
            ["title"] = "Звіт"
        }));

        using var book = new ResultBook(result);
        Assert.True(book.FullCalculationOnLoad ?? false);
    }

    [Fact]
    public void FillDown_SingleRow_DoesNotInsertCopies()
    {
        var result = ExcelReportBuilder.Build(ReportWithProducts(), builder =>
        {
            builder.FillDown("Report", "product", SingleRow());
            builder.ReplaceKeys(new Dictionary<string, object> { ["footer"] = "Підвал" });
        });

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A5"));
        Assert.Equal("15600", book.Text("Report", "B5"));
        Assert.Null(book.Text("Report", "A6"));
        Assert.Equal("Підвал", book.Text("Report", "A9"));
    }

    [Fact]
    public void FillDown_UnknownSheet_NoOp()
    {
        var result = ExcelReportBuilder.Build(ReportWithProducts(), builder => builder.FillDown("Missing", "product", Rows()));

        using var book = new ResultBook(result);
        Assert.Null(book.Text("Report", "A5"));
        Assert.Null(book.Text("Report", "B5"));
        Assert.Null(book.Text("Report", "A9"));
    }

    [Fact]
    public void FillDown_UnknownKey_NoOp()
    {
        var result = ExcelReportBuilder.Build(ReportWithProducts(), builder => builder.FillDown("Report", "missing", Rows()));

        using var book = new ResultBook(result);
        Assert.Null(book.Text("Report", "A5"));
        Assert.Null(book.Text("Report", "A9"));
    }

    [Fact]
    public void FillDown_ShiftsMergesBelowAnchor()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{product}"), ("B1", "{price}"), ("A2", "{footer}"))
            .WithMerge("Report", "A2:C2")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.FillDown("Report", "product", Rows());
            builder.ReplaceKeys(new Dictionary<string, object> { ["footer"] = "Підвал" });
        });

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "A4:C4" }, book.MergedRanges("Report"));
        Assert.Equal("Підвал", book.Text("Report", "A4"));
    }

    [Fact]
    public void FillDown_CopiesFormulaOfTemplateRow()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A5", "{product}"), ("B5", "{price}"))
            .WithFormula("Report", "C5", "SUM(B1:B3)")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.FillDown("Report", "product", Rows()));

        using var book = new ResultBook(result);
        Assert.Equal("SUM(B1:B3)", book.Formula("Report", "C5"));
        Assert.Equal("SUM(B2:B4)", book.Formula("Report", "C6"));
        Assert.Equal("SUM(B3:B5)", book.Formula("Report", "C7"));
    }

    [Fact]
    public void FillDown_ShiftsFormulaBelowAnchor()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A5", "{product}"), ("B5", "{price}"))
            .WithFormula("Report", "C9", "SUM(B5:B7)")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.FillDown("Report", "product", Rows()));

        using var book = new ResultBook(result);
        Assert.Equal("SUM(B5:B9)", book.Formula("Report", "C11"));
    }

    [Fact]
    public void FillAcross_SingleColumn()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("D1", "{month}"), ("D2", "{value}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.FillAcross("Report", "month", SingleColumn()));

        using var book = new ResultBook(result);
        Assert.Equal("Січень", book.Text("Report", "D1"));
        Assert.Equal("100", book.Text("Report", "D2"));
        Assert.Null(book.Text("Report", "E1"));
    }

    [Fact]
    public void FillAcross_ThreeColumns()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("D1", "{month}"), ("D2", "{value}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.FillAcross("Report", "month", ThreeColumns()));

        using var book = new ResultBook(result);
        Assert.Equal("Січень", book.Text("Report", "D1"));
        Assert.Equal("Лютий", book.Text("Report", "E1"));
        Assert.Equal("Березень", book.Text("Report", "F1"));
        Assert.Equal("300", book.Text("Report", "F2"));
    }

    [Fact]
    public void RepeatColumnBlock_WidthOne()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A5", "{product}"), ("B5", "{price}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.RepeatColumnBlock("Report", "product", width: 1, count: 3);
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["product"] = "Товар",
                ["price"] = 10
            });
        });

        using var book = new ResultBook(result);
        Assert.Equal("Товар", book.Text("Report", "A5"));
        Assert.Equal("Товар", book.Text("Report", "B5"));
        Assert.Equal("Товар", book.Text("Report", "C5"));
        Assert.Equal("10", book.Text("Report", "D5"));
    }

    [Fact]
    public void RepeatColumnBlock_UnknownSheet_NoOp()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A5", "{product}"), ("B5", "{price}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.RepeatColumnBlock("Missing", "product", width: 2, count: 3));

        using var book = new ResultBook(result);
        Assert.Null(book.Text("Report", "A5"));
        Assert.Null(book.Text("Report", "B5"));
    }

    [Fact]
    public void RepeatColumnBlock_ShiftsDefinedNames()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A5", "{product}"), ("B5", "{price}"))
            .WithDefinedName("Total", "'Report'!$D$5")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.RepeatColumnBlock("Report", "product", width: 2, count: 3));

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "'Report'!$H$5" }, book.DefinedNames);
    }

    [Fact]
    public void RenameSheet_DuplicateName_Throws()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .AddSheet("Log", ("A1", "{entry}"))
            .Build();

        Assert.Throws<InvalidOperationException>(() => ExcelReportBuilder.Build(template, builder => builder.RenameSheet("Report", "Log")));
    }

    [Fact]
    public void RenameSheet_UnknownSheet_NoOp()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{title}")).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.RenameSheet("Missing", "New"));

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "Report" }, book.SheetNames);
    }

    [Fact]
    public void RenameSheet_RewritesUnquotedDefinedName()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{target}"))
            .WithDefinedName("Total", "Report!A1")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.RenameSheet("Report", "Main"));

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "'Main'!A1" }, book.DefinedNames);
    }

    [Fact]
    public void RenameSheet_RewritesFormulaOnAnotherSheet()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{target}"))
            .AddSheet("Data", ("C1", "{formula}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object>
            {
                ["target"] = "Значення",
                ["formula"] = new ExcelCellFormula("'Report'!A1")
            });
            builder.RenameSheet("Report", "Main");
        });

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "Main", "Data" }, book.SheetNames);
        Assert.Equal("'Main'!A1", book.Formula("Data", "C1"));
    }

    [Fact]
    public void DeleteSheet_RemovesDefinedNamesOfSheet()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .AddSheet("Log", ("A1", "{entry}"))
            .WithDefinedName("Kept", "'Report'!A1")
            .WithDefinedName("Dropped", "'Log'!A1")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.DeleteSheet("Log"));

        using var book = new ResultBook(result);
        Assert.Equal(new[] { "'Report'!A1" }, book.DefinedNames);
    }

    [Fact]
    public void DeleteSheet_DecrementsLocalSheetIdOfLaterNames()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .AddSheet("Log", ("A1", "{entry}"))
            .AddSheet("Extra", ("A1", "{note}"))
            .WithDefinedName("X", "'Log'!A1", 1)
            .WithDefinedName("Y", "'Report'!A1", 0)
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.DeleteSheet("Report"));

        using var book = new ResultBook(result);
        var names = book.DefinedNamesDetailed;
        Assert.Single(names);
        Assert.Equal("X", names[0].Name);
        Assert.Equal("'Log'!A1", names[0].Text);
        Assert.Equal(0U, names[0].LocalSheetId);
    }

    [Fact]
    public void DeleteSheet_SelectsFirstVisibleSheet()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .AddSheet("Log", ("A1", "{entry}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.DeleteSheet("Report"));

        using var book = new ResultBook(result);
        Assert.True(book.IsTabSelected("Log"));
        Assert.Equal(0U, book.ActiveTab);
    }

    [Fact]
    public void AutoFitColumns_CapsWidthAt100()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{title}")).Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object> { ["title"] = new string('x', 500) });
            builder.AutoFitColumns();
        });

        using var book = new ResultBook(result);
        var width = book.ColumnWidth("Report", 1);
        Assert.NotNull(width);
        Assert.True(width > 8.43, $"Column width is {width}");
        Assert.True(width <= 100, $"Column width is {width}");
    }

    [Fact]
    public void AutoFitColumns_OnlyConsidersFilledCells()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", new string('x', 500))).Build();

        var result = ExcelReportBuilder.Build(template, builder => builder.AutoFitColumns());

        using var book = new ResultBook(result);
        Assert.Null(book.ColumnWidth("Report", 1));
    }

    [Fact]
    public void AutoFitColumns_DistributesMergedWidth()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .WithMerge("Report", "A1:B1")
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object> { ["title"] = "Дуже довгий заголовок звіту" });
            builder.AutoFitColumns();
        });

        using var book = new ResultBook(result);
        var width = book.ColumnWidth("Report", 2);
        Assert.NotNull(width);
        Assert.True(width > 8.43, $"Column width is {width}");
    }

    [Fact]
    public void AutoFitColumns_CountsCaptionOfNumberFormat()
    {
        double WidthFor(string formatCode)
        {
            var template = new TestWorkbook().AddSheet("Report", ("A1", "{sum}")).WithStyle("Report", "A1", 1)
                .WithStylesheet(stylesheet =>
                {
                    stylesheet.NumberingFormats = new NumberingFormats(new NumberingFormat { NumberFormatId = 200, FormatCode = formatCode });
                    stylesheet.CellFormats!.Append(new CellFormat { NumberFormatId = 200, FontId = 0 });
                }).Build();
            using var book = new ResultBook(ExcelReportBuilder.Build(template, builder =>
            {
                builder.ReplaceKeys(new Dictionary<string, object> { ["sum"] = 1234567.89m });
                builder.AutoFitColumns();
            }));
            return book.ColumnWidth("Report", 1)!.Value;
        }

        // « грн» у Calibri 11 — 3 + 6 + 8 + 8 px, ширина одиниці — 7 px.
        Assert.Equal(25 / 7.0, WidthFor("#,##0.00\\ \"грн\"") - WidthFor("#,##0.00"), 0.3);
    }

    [Fact]
    public void AutoFitColumns_WidensEverySheet()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{title}"))
            .AddSheet("Log", ("A1", "{title}"))
            .Build();

        var result = ExcelReportBuilder.Build(template, builder =>
        {
            builder.ReplaceKeys(new Dictionary<string, object> { ["title"] = "Дуже довгий заголовок звіту" });
            builder.AutoFitColumns();
        });

        using var book = new ResultBook(result);
        Assert.True(book.ColumnWidth("Report", 1) > 8.43);
        Assert.True(book.ColumnWidth("Log", 1) > 8.43);
    }

    private static byte[] ReportWithProducts()
    {
        return new TestWorkbook()
            .AddSheet("Report",
                ("A5", "{product}"),
                ("B5", "{price}"),
                ("A9", "{footer}"))
            .Build();
    }

    private static List<IReadOnlyDictionary<string, object>> Rows()
    {
        return new List<IReadOnlyDictionary<string, object>>
        {
            new Dictionary<string, object> { ["product"] = "Карти", ["price"] = 15600 },
            new Dictionary<string, object> { ["product"] = "Будинок", ["price"] = 200000 },
            new Dictionary<string, object> { ["product"] = "Автомобіль", ["price"] = 45300 }
        };
    }

    private static List<IReadOnlyDictionary<string, object>> Columns()
    {
        return new List<IReadOnlyDictionary<string, object>>
        {
            new Dictionary<string, object> { ["month"] = "Січень", ["value"] = 100 },
            new Dictionary<string, object> { ["month"] = "Лютий", ["value"] = 200 }
        };
    }

    private static List<IReadOnlyDictionary<string, object>> SingleRow()
    {
        return new List<IReadOnlyDictionary<string, object>>
        {
            new Dictionary<string, object> { ["product"] = "Карти", ["price"] = 15600 }
        };
    }

    private static List<IReadOnlyDictionary<string, object>> SingleColumn()
    {
        return new List<IReadOnlyDictionary<string, object>>
        {
            new Dictionary<string, object> { ["month"] = "Січень", ["value"] = 100 }
        };
    }

    private static List<IReadOnlyDictionary<string, object>> ThreeColumns()
    {
        return new List<IReadOnlyDictionary<string, object>>
        {
            new Dictionary<string, object> { ["month"] = "Січень", ["value"] = 100 },
            new Dictionary<string, object> { ["month"] = "Лютий", ["value"] = 200 },
            new Dictionary<string, object> { ["month"] = "Березень", ["value"] = 300 }
        };
    }

    private static void AssertDate(ResultBook book, string sheetName, string reference, DateTime expected)
    {
        var raw = book.Text(sheetName, reference);
        Assert.NotNull(raw);
        var value = double.Parse(raw!, NumberStyles.Float, CultureInfo.InvariantCulture);
        Assert.True(Math.Abs(value - expected.ToOADate()) < 0.001, $"Expected date {expected:O}, got {raw}");
    }
}