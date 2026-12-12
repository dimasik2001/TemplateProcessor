using TemplateProcessor.Excel;

namespace TemplateProcessor.Tests.Unit.Excel;

public class ExcelFormulaTests
{
    [Theory]
    [InlineData("SUM(A1:B2)", 1, 1, "SUM(B2:C3)")]
    [InlineData("$A$1+B1", 1, 0, "$A$1+C1")]
    [InlineData("A$1", 1, 1, "B$1")]
    [InlineData("$A1", 1, 1, "$A2")]
    [InlineData("C3:D4", -1, -1, "B2:C3")]
    [InlineData("B2*3+C5", 2, 3, "D5*3+E8")]
    [InlineData("AA10:AB20", 1, 1, "AB11:AC21")]
    [InlineData("A1", 0, 0, "A1")]
    [InlineData("SUMIF(A1:A5,\">100\")", 1, 0, "SUMIF(B1:B5,\">100\")")]
    public void Copy_ShiftsReferences(string formula, int columnOffset, int rowOffset, string expected)
    {
        Assert.Equal(expected, ExcelFormula.Copy(formula, columnOffset, rowOffset));
    }

    [Theory]
    [InlineData("Sheet1!A1")]
    [InlineData("'My Sheet'!A1")]
    public void Copy_KeepsSheetQualifiedReferences(string formula)
    {
        Assert.Equal(formula, ExcelFormula.Copy(formula, 1, 1));
    }

    [Fact]
    public void ShiftForInsert_Rows_GrowsRangeEndingOnInsertLine()
    {
        Assert.Equal("SUM(B3:B7)", ExcelFormula.ShiftForInsert("SUM(B3:B5)", ExcelAxis.Rows, 5, 2, true));
    }

    [Fact]
    public void ShiftForInsert_Rows_WithoutGrowingKeepsRangeEndingOnInsertLine()
    {
        Assert.Equal("SUM(B3:B5)", ExcelFormula.ShiftForInsert("SUM(B3:B5)", ExcelAxis.Rows, 5, 2, false));
    }

    [Fact]
    public void ShiftForInsert_Rows_ShiftsCrossingRange()
    {
        Assert.Equal("SUM(B1:B9)", ExcelFormula.ShiftForInsert("SUM(B1:B7)", ExcelAxis.Rows, 5, 2, true));
    }

    [Fact]
    public void ShiftForInsert_Columns_GrowsRangeEndingOnInsertLine()
    {
        Assert.Equal("A1:E5", ExcelFormula.ShiftForInsert("A1:C5", ExcelAxis.Columns, 3, 2, true));
    }

    [Fact]
    public void ShiftForInsert_Columns_WithoutGrowingKeepsRangeEndingOnInsertLine()
    {
        Assert.Equal("A1:C5", ExcelFormula.ShiftForInsert("A1:C5", ExcelAxis.Columns, 3, 2, false));
    }

    [Fact]
    public void ShiftForInsert_FixedReferenceAtInsertLine_Stays()
    {
        Assert.Equal("$C$1", ExcelFormula.ShiftForInsert("$C$1", ExcelAxis.Columns, 3, 2, true));
    }

    [Fact]
    public void ShiftForInsert_FixedReferenceAfterInsertLine_Shifts()
    {
        Assert.Equal("$F$1", ExcelFormula.ShiftForInsert("$D$1", ExcelAxis.Columns, 3, 2, true));
    }

    [Fact]
    public void ShiftForInsert_RangeWithFixedFirstPoint()
    {
        Assert.Equal("$A1:C7", ExcelFormula.ShiftForInsert("$A1:C5", ExcelAxis.Rows, 5, 2, true));
    }
}