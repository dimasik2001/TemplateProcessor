using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Xl = DocumentFormat.OpenXml.Spreadsheet;

namespace TemplateProcessor.Excel
{

    public struct CellAddress
    {
        public CellAddress(int column, int row)
        {
            Column = column;
            Row = row;
        }

        public int Column { get; }

        public int Row { get; }

        public static CellAddress Parse(string reference)
        {
            var letters = new string(reference.Where(char.IsLetter).ToArray());
            var digits = new string(reference.Where(char.IsDigit).ToArray());
            return new CellAddress(ColumnIndex(letters), int.Parse(digits, CultureInfo.InvariantCulture));
        }

        public static int ColumnIndex(string letters)
        {
            return letters.ToUpperInvariant().Aggregate(0, (index, letter) => index * 26 + letter - 'A' + 1);
        }

        public static string ColumnName(int column)
        {
            var name = string.Empty;
            for (var rest = column; rest > 0; rest = (rest - 1) / 26)
            {
                name = (char)('A' + (rest - 1) % 26) + name;
            }
            return name;
        }

        public CellAddress Offset(int columns, int rows)
        {
            return new CellAddress(Column + columns, Row + rows);
        }

        public int Coordinate(ExcelAxis axis)
        {
            return axis == ExcelAxis.Rows ? Row : Column;
        }

        public CellAddress MoveAlong(ExcelAxis axis, int count)
        {
            return axis == ExcelAxis.Rows ? Offset(0, count) : Offset(count, 0);
        }

        public CellAddress ShiftedForInsert(ExcelAxis axis, int after, int count)
        {
            return Coordinate(axis) > after ? MoveAlong(axis, count) : this;
        }

        public override string ToString()
        {
            return ColumnName(Column) + Row.ToString(CultureInfo.InvariantCulture);
        }
    }
}
