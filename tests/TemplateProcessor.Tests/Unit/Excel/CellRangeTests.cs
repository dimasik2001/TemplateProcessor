using TemplateProcessor.Excel;

namespace TemplateProcessor.Tests.Unit.Excel;

public class CellRangeTests
{
    [Theory]
    [InlineData("A1", 1, 1, 1, 1)]
    [InlineData("A1:B2", 1, 1, 2, 2)]
    [InlineData("$A$1:$C$3", 1, 1, 3, 3)]
    [InlineData("D5:AA10", 4, 5, 27, 10)]
    [InlineData("a1:b2", 1, 1, 2, 2)]
    public void TryParse_ValidReferences(string reference, int firstColumn, int firstRow, int lastColumn, int lastRow)
    {
        Assert.True(CellRange.TryParse(reference, out var range));
        Assert.Equal(new CellAddress(firstColumn, firstRow), range.First);
        Assert.Equal(new CellAddress(lastColumn, lastRow), range.Last);
    }

    [Theory]
    [InlineData("A1:B2:C3")]
    [InlineData("1A")]
    [InlineData("A")]
    [InlineData("")]
    [InlineData("A1:")]
    [InlineData(":A1")]
    [InlineData("A1B2")]
    public void TryParse_InvalidReferences(string reference)
    {
        Assert.False(CellRange.TryParse(reference, out var range));
        Assert.Equal(default, range);
    }

    [Fact]
    public void Everything_CoversWholeSheet()
    {
        var range = CellRange.Everything;
        Assert.Equal(new CellAddress(1, 1), range.First);
        Assert.Equal(new CellAddress(CellRange.MaxColumn, CellRange.MaxRow), range.Last);
        Assert.True(range.IsInsideSheet);
    }

    [Fact]
    public void Row_CoversWholeRow()
    {
        var range = CellRange.Row(5);
        Assert.Equal(new CellAddress(1, 5), range.First);
        Assert.Equal(new CellAddress(CellRange.MaxColumn, 5), range.Last);
    }

    [Fact]
    public void Columns_CoversWholeColumns()
    {
        var range = CellRange.Columns(2, 4);
        Assert.Equal(new CellAddress(2, 1), range.First);
        Assert.Equal(new CellAddress(4, CellRange.MaxRow), range.Last);
    }

    [Fact]
    public void Between_BuildsRange()
    {
        var range = CellRange.Between(2, 3, 5, 7);
        Assert.Equal(new CellAddress(2, 3), range.First);
        Assert.Equal(new CellAddress(5, 7), range.Last);
    }

    [Theory]
    [InlineData(2, 2, true)]
    [InlineData(1, 2, true)]
    [InlineData(3, 3, true)]
    [InlineData(0, 2, false)]
    [InlineData(4, 2, false)]
    [InlineData(2, 1, false)]
    [InlineData(1, 1, false)]
    [InlineData(2, 4, false)]
    public void Contains_Address(int column, int row, bool expected)
    {
        Assert.Equal(expected, CellRange.Between(1, 2, 3, 3).Contains(new CellAddress(column, row)));
    }

    [Fact]
    public void Contains_Range_RequiresBothEnds()
    {
        var range = CellRange.Between(2, 2, 4, 4);
        Assert.True(range.Contains(CellRange.Between(3, 3, 3, 3)));
        Assert.True(range.Contains(CellRange.Between(2, 2, 4, 4)));
        Assert.False(range.Contains(CellRange.Between(1, 2, 3, 3)));
        Assert.False(range.Contains(CellRange.Between(3, 3, 5, 5)));
    }

    [Theory]
    [InlineData(1, 1, 16384, 1048576, true)]
    [InlineData(0, 1, 100, 100, false)]
    [InlineData(1, 0, 100, 100, false)]
    [InlineData(1, 1, 16385, 100, false)]
    [InlineData(1, 1, 100, 1048577, false)]
    public void IsInsideSheet_ChecksBounds(int firstColumn, int firstRow, int lastColumn, int lastRow, bool expected)
    {
        Assert.Equal(expected, CellRange.Between(firstColumn, firstRow, lastColumn, lastRow).IsInsideSheet);
    }

    [Fact]
    public void Offset_MovesBothEnds()
    {
        var range = CellRange.Between(1, 1, 2, 2).Offset(3, 4);
        Assert.Equal(new CellAddress(4, 5), range.First);
        Assert.Equal(new CellAddress(5, 6), range.Last);
    }

    [Fact]
    public void ShiftedForInsert_Rows_GrowsRangeEndingOnInsertLine()
    {
        var range = CellRange.Between(2, 3, 3, 5).ShiftedForInsert(ExcelAxis.Rows, 5, 2, true);
        Assert.Equal(new CellAddress(2, 3), range.First);
        Assert.Equal(new CellAddress(3, 7), range.Last);
    }

    [Fact]
    public void ShiftedForInsert_Rows_WithoutGrowingKeepsRangeEndingOnInsertLine()
    {
        var range = CellRange.Between(2, 3, 3, 5).ShiftedForInsert(ExcelAxis.Rows, 5, 2, false);
        Assert.Equal(new CellAddress(2, 3), range.First);
        Assert.Equal(new CellAddress(3, 5), range.Last);
    }

    [Fact]
    public void ShiftedForInsert_Rows_ShiftsRangeCrossingInsertLine()
    {
        var range = CellRange.Between(2, 3, 3, 7).ShiftedForInsert(ExcelAxis.Rows, 5, 2, true);
        Assert.Equal(new CellAddress(2, 3), range.First);
        Assert.Equal(new CellAddress(3, 9), range.Last);
    }

    [Fact]
    public void ShiftedForInsert_Columns_ShiftsRangeRightOfInsertLine()
    {
        var range = CellRange.Between(4, 1, 6, 5).ShiftedForInsert(ExcelAxis.Columns, 3, 2, false);
        Assert.Equal(new CellAddress(6, 1), range.First);
        Assert.Equal(new CellAddress(8, 5), range.Last);
    }

    [Fact]
    public void ToString_SingleCellOrRange()
    {
        Assert.Equal("A1", CellRange.Between(1, 1, 1, 1).ToString());
        Assert.Equal("B2:D4", CellRange.Between(2, 2, 4, 4).ToString());
    }
}