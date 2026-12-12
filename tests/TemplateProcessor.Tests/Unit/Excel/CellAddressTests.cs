using TemplateProcessor.Excel;

namespace TemplateProcessor.Tests.Unit.Excel;

public class CellAddressTests
{
    [Theory]
    [InlineData("A1", 1, 1)]
    [InlineData("B7", 2, 7)]
    [InlineData("AA10", 27, 10)]
    [InlineData("$C$5", 3, 5)]
    [InlineData("a3", 1, 3)]
    [InlineData("XFD1048576", 16384, 1048576)]
    public void Parse_ReadsColumnAndRow(string reference, int column, int row)
    {
        var address = CellAddress.Parse(reference);
        Assert.Equal(column, address.Column);
        Assert.Equal(row, address.Row);
    }

    [Theory]
    [InlineData("A", 1)]
    [InlineData("Z", 26)]
    [InlineData("AA", 27)]
    [InlineData("AZ", 52)]
    [InlineData("BA", 53)]
    [InlineData("ZZ", 702)]
    [InlineData("AAA", 703)]
    [InlineData("XFD", 16384)]
    public void ColumnIndex_ConvertsLetters(string letters, int expected)
    {
        Assert.Equal(expected, CellAddress.ColumnIndex(letters));
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(52, "AZ")]
    [InlineData(53, "BA")]
    [InlineData(702, "ZZ")]
    [InlineData(703, "AAA")]
    [InlineData(16384, "XFD")]
    public void ColumnName_ConvertsIndex(int column, string expected)
    {
        Assert.Equal(expected, CellAddress.ColumnName(column));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(26)]
    [InlineData(27)]
    [InlineData(702)]
    [InlineData(703)]
    [InlineData(16384)]
    public void RoundTrip_ParseAndColumnName(int column)
    {
        var address = CellAddress.Parse(CellAddress.ColumnName(column) + "5");
        Assert.Equal(column, address.Column);
        Assert.Equal(5, address.Row);
    }

    [Fact]
    public void Offset_MovesBothAxes()
    {
        var address = new CellAddress(2, 3).Offset(4, 5);
        Assert.Equal(new CellAddress(6, 8), address);
    }

    [Fact]
    public void Coordinate_ReturnsAxisValue()
    {
        var address = new CellAddress(4, 9);
        Assert.Equal(9, address.Coordinate(ExcelAxis.Rows));
        Assert.Equal(4, address.Coordinate(ExcelAxis.Columns));
    }

    [Fact]
    public void MoveAlong_MovesOnlyChosenAxis()
    {
        var address = new CellAddress(4, 9);
        Assert.Equal(new CellAddress(4, 11), address.MoveAlong(ExcelAxis.Rows, 2));
        Assert.Equal(new CellAddress(6, 9), address.MoveAlong(ExcelAxis.Columns, 2));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(3, false)]
    [InlineData(2, false)]
    public void ShiftedForInsert_Columns_ShiftsOnlyAfterInsertPoint(int column, bool shifted)
    {
        var address = new CellAddress(column, 7).ShiftedForInsert(ExcelAxis.Columns, 3, 2);
        Assert.Equal(shifted ? column + 2 : column, address.Column);
        Assert.Equal(7, address.Row);
    }

    [Fact]
    public void ShiftedForInsert_Rows_ShiftsRows()
    {
        var address = new CellAddress(4, 9).ShiftedForInsert(ExcelAxis.Rows, 5, 2);
        Assert.Equal(new CellAddress(4, 11), address);
    }

    [Fact]
    public void ToString_FormatsReference()
    {
        Assert.Equal("A1", new CellAddress(1, 1).ToString());
        Assert.Equal("AA10", new CellAddress(27, 10).ToString());
        Assert.Equal("XFD1048576", new CellAddress(16384, 1048576).ToString());
    }

    [Fact]
    public void Equals_StructComparesByValue()
    {
        Assert.Equal(new CellAddress(1, 2), new CellAddress(1, 2));
        Assert.NotEqual(new CellAddress(1, 2), new CellAddress(2, 1));
    }
}