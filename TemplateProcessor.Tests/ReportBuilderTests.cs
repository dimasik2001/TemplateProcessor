using System.Globalization;
using TemplateProcessor.Excel;

namespace TemplateProcessor.Tests;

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

    private static void AssertDate(ResultBook book, string sheetName, string reference, DateTime expected)
    {
        var raw = book.Text(sheetName, reference);
        Assert.NotNull(raw);
        var value = double.Parse(raw!, NumberStyles.Float, CultureInfo.InvariantCulture);
        Assert.True(Math.Abs(value - expected.ToOADate()) < 0.001, $"Expected date {expected:O}, got {raw}");
    }
}