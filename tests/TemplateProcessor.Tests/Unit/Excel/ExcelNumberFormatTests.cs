using System.Globalization;
using TemplateProcessor.Excel;

namespace TemplateProcessor.Tests.Unit.Excel;

public class ExcelNumberFormatTests
{
    [Theory]
    [InlineData("0", "1234.5", "1235")]
    [InlineData("#,##0", "1234567", "1,234,567")]
    [InlineData("#,##0.00\\ \"грн\"", "1234.5", "1,234.50 грн")]
    [InlineData("#,##0.00\" грн.\"", "-1234.5", "-1,234.50 грн.")]
    [InlineData("#,##0.00\\ [$₴-422]", "1234.5", "1,234.50 ₴")]
    [InlineData("[$€-2]\\ #,##0", "1234", "€ 1,234")]
    [InlineData("0\" шт\"", "7", "7 шт")]
    [InlineData("\"№ \"000", "7", "№ 007")]
    [InlineData("0.0%", "0.1234", "12.3%")]
    [InlineData("0.0,,\" млн\"", "1250000", "1.3 млн")]
    [InlineData("#,##0,\" тис.\"", "1234567", "1,235 тис.")]
    [InlineData("000\\-00\\-00", "1234567", "123-45-67")]
    [InlineData("0.00E+00", "123456", "1.23E+05")]
    [InlineData("#.##", "5", "5.")]
    [InlineData("", "5", "")]
    public void Format_Number(string code, string number, string expected)
    {
        Assert.Equal(expected, Format(number, code));
    }

    [Theory]
    [InlineData("0.00;[Red]\\(0.00\\)", "-5", "(5.00)")]
    [InlineData("0.00;[Red]-0.00", "5", "5.00")]
    [InlineData("0;-0;\"немає\"", "0", "немає")]
    [InlineData("0;-0;;@", "0", "")]
    [InlineData("0\";\"0;0", "12", "1;2")]
    [InlineData("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", "2500000", "2.5M")]
    [InlineData("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", "2500", "2.5K")]
    [InlineData("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", "25", "25")]
    public void Format_ChoosesSection(string code, string number, string expected)
    {
        Assert.Equal(expected, Format(number, code));
    }

    // Відступ «_x» показується самим символом x: він такий самий завширшки.
    [Theory]
    [InlineData("_-* #,##0.00\\ \"₴\"_-;\\-* #,##0.00\\ \"₴\"_-", "1234.5", "-1,234.50 ₴-")]
    [InlineData("#,##0_);(#,##0)", "12", "12)")]
    public void Format_KeepsWidthOfSpacing(string code, string number, string expected)
    {
        Assert.Equal(expected, Format(number, code));
    }

    [Theory]
    [InlineData("12.34", "12.34")]
    [InlineData("-5", "-5")]
    [InlineData("0.00005", "0.00005")]
    [InlineData("0.33333333333333333333", "0.333333333")]
    [InlineData("1234567.891234", "1234567.891")]
    [InlineData("123456789012", "1.23457E+11")]
    [InlineData("0.0000123456", "1.23456E-05")]
    public void Format_General(string number, string expected)
    {
        Assert.Equal(expected, Format(number, "General"));
    }

    [Theory]
    [InlineData("dd.mm.yyyy", "23.12.2026")]
    [InlineData("dd.mm.yyyy\\ \"р.\"", "23.12.2026 р.")]
    [InlineData("dd.mm.yyyy hh:mm", "23.12.2026 14:05")]
    [InlineData("d/m/yy h:mm:ss", "23/12/26 14:05:30")]
    [InlineData("h:mm AM/PM", "2:05 PM")]
    [InlineData("mm:ss", "05:30")]
    [InlineData("[$-422]d mmmm yyyy", "23 грудень 2026")]
    [InlineData("[$-FC22]d mmmm yyyy\" р.\";@", "23 грудень 2026 р.")]
    [InlineData("[$-409]dddd, mmm d", "Wednesday, Dec 23")]
    public void Format_Date(string code, string expected)
    {
        var date = new DateTime(2026, 12, 23, 14, 5, 30).ToOADate().ToString(CultureInfo.InvariantCulture);
        Assert.Equal(expected, Format(date, code));
    }

    [Fact]
    public void Format_ElapsedTimeIsNotLimitedToOneDay()
    {
        Assert.Equal("36:30:00", Format("1.520833333333", "[h]:mm:ss"));
    }

    [Theory]
    [InlineData("# ?/?", "2.5", "2 0/0")]
    [InlineData("# ??/??", "-12.25", "-12 00/00")]
    public void Format_FractionKeepsNumberOfDigits(string code, string number, string expected)
    {
        Assert.Equal(expected, Format(number, code));
    }

    [Theory]
    [InlineData(0, "General")]
    [InlineData(3, "#,##0")]
    [InlineData(9, "0%")]
    [InlineData(22, "dd.mm.yyyy h:mm")]
    [InlineData(60, "#,##0.00")]
    public void BuiltInCode_KnowsStandardFormats(uint id, string expected)
    {
        Assert.Equal(expected, ExcelNumberFormat.BuiltInCode(id));
    }

    private static string Format(string number, string code)
    {
        return ExcelNumberFormat.Format(decimal.Parse(number, CultureInfo.InvariantCulture), code);
    }
}
