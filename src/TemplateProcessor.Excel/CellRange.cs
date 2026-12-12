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

    public struct CellRange
    {
        public const int MaxColumn = 16384;
        public const int MaxRow = 1048576;

        private static readonly Regex CellReference = new Regex(@"^\$?[A-Za-z]{1,3}\$?\d+$", RegexOptions.Compiled);

        public CellRange(CellAddress first, CellAddress last)
        {
            First = first;
            Last = last;
        }

        public CellAddress First { get; }

        public CellAddress Last { get; }

        public static CellRange Everything => Between(1, 1, MaxColumn, MaxRow);

        public bool IsInsideSheet =>
            First.Column >= 1 && First.Row >= 1 && Last.Column <= MaxColumn && Last.Row <= MaxRow;

        public static CellRange Row(int row)
        {
            return Between(1, row, MaxColumn, row);
        }

        public static CellRange Columns(int firstColumn, int lastColumn)
        {
            return Between(firstColumn, 1, lastColumn, MaxRow);
        }

        public static CellRange Between(int firstColumn, int firstRow, int lastColumn, int lastRow)
        {
            return new CellRange(new CellAddress(firstColumn, firstRow), new CellAddress(lastColumn, lastRow));
        }

        public static bool TryParse(string reference, out CellRange range)
        {
            range = new CellRange();
            var parts = reference.Split(':');
            if (parts.Length > 2 || !parts.All(part => CellReference.IsMatch(part)))
            {
                return false;
            }
            var first = CellAddress.Parse(parts[0]);
            range = new CellRange(first, parts.Length == 2 ? CellAddress.Parse(parts[1]) : first);
            return true;
        }

        public bool Contains(CellAddress address)
        {
            return address.Column >= First.Column && address.Column <= Last.Column
                && address.Row >= First.Row && address.Row <= Last.Row;
        }

        public bool Contains(CellRange range)
        {
            return Contains(range.First) && Contains(range.Last);
        }

        public CellRange Offset(int columns, int rows)
        {
            return new CellRange(First.Offset(columns, rows), Last.Offset(columns, rows));
        }

        public CellRange ShiftedForInsert(ExcelAxis axis, int after, int count, bool growOverInsert)
        {
            var endsOnInsertLine = First.Coordinate(axis) <= after && Last.Coordinate(axis) == after;
            var last = growOverInsert && endsOnInsertLine
                ? Last.MoveAlong(axis, count)
                : Last.ShiftedForInsert(axis, after, count);
            return new CellRange(First.ShiftedForInsert(axis, after, count), last);
        }

        public override string ToString()
        {
            return First.Equals(Last) ? First.ToString() : First + ":" + Last;
        }
    }
}
