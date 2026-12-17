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

    internal static class ExcelFormula
    {
        private static readonly Regex CellReference = new Regex(
            @"(?<![\w!'\.\$:])(\$?)([A-Z]{1,3})(\$?)(\d+)(?::(\$?)([A-Z]{1,3})(\$?)(\d+))?(?![\w\(!])",
            RegexOptions.Compiled);

        // Те саме, але й посилання на інші аркуші ('Аркуш'!A1): так Excel зсуває спільні (shared) формули.
        private static readonly Regex AnySheetCellReference = new Regex(
            @"(?<![\w'\.\$:])(\$?)([A-Z]{1,3})(\$?)(\d+)(?::(\$?)([A-Z]{1,3})(\$?)(\d+))?(?![\w\(!])",
            RegexOptions.Compiled);

        /// <summary>
        /// Текст клітинки спільної формули: формула головної клітинки, зсунута на відстань до клітинки.
        /// </summary>
        public static string ExpandShared(string masterFormula, int columnOffset, int rowOffset)
        {
            return AnySheetCellReference.Replace(masterFormula, match =>
            {
                var reference = ReadReference(match);
                return new FormulaReference
                {
                    First = reference.First.MovedBy(columnOffset, rowOffset),
                    Last = reference.Last.MovedBy(columnOffset, rowOffset),
                    IsRange = reference.IsRange
                }.ToString();
            });
        }

        public static string Copy(string formula, int columnOffset, int rowOffset)
        {
            return RewriteReferences(formula, reference => new FormulaReference
            {
                First = reference.First.MovedBy(columnOffset, rowOffset),
                Last = reference.Last.MovedBy(columnOffset, rowOffset),
                IsRange = reference.IsRange
            });
        }

        public static string ShiftForInsert(string formula, ExcelAxis axis, int after, int count, bool growRanges)
        {
            return RewriteReferences(formula, reference =>
            {
                var range = new CellRange(reference.First.Address, reference.Last.Address)
                    .ShiftedForInsert(axis, after, count, growRanges && reference.IsRange);
                return new FormulaReference
                {
                    First = reference.First.At(range.First),
                    Last = reference.Last.At(range.Last),
                    IsRange = reference.IsRange
                };
            });
        }

        /// <summary>
        /// Формула після видалення рядків/колонок: посилання нижче піднімаються, діапазони стискаються,
        /// посилання, що повністю потрапили у видалене, стають #REF!.
        /// </summary>
        public static string ShiftForDelete(string formula, ExcelAxis axis, int first, int count)
        {
            return CellReference.Replace(formula, match =>
            {
                var reference = ReadReference(match);
                CellRange shifted;
                if (!new CellRange(reference.First.Address, reference.Last.Address).TryShiftForDelete(axis, first, count, out shifted))
                {
                    return "#REF!";
                }
                return new FormulaReference
                {
                    First = reference.First.At(shifted.First),
                    Last = reference.Last.At(shifted.Last),
                    IsRange = reference.IsRange
                }.ToString();
            });
        }

        private static string RewriteReferences(string formula, Func<FormulaReference, FormulaReference> rewrite)
        {
            return CellReference.Replace(formula, match => rewrite(ReadReference(match)).ToString());
        }

        private static FormulaReference ReadReference(Match match)
        {
            var first = ReadPoint(match, 1);
            var isRange = match.Groups[6].Success;
            return new FormulaReference { First = first, Last = isRange ? ReadPoint(match, 5) : first, IsRange = isRange };
        }

        private static ReferencePoint ReadPoint(Match match, int firstGroup)
        {
            return new ReferencePoint
            {
                ColumnFixed = match.Groups[firstGroup].Length > 0,
                RowFixed = match.Groups[firstGroup + 2].Length > 0,
                Address = new CellAddress(
                    CellAddress.ColumnIndex(match.Groups[firstGroup + 1].Value),
                    int.Parse(match.Groups[firstGroup + 3].Value, CultureInfo.InvariantCulture))
            };
        }

        private struct FormulaReference
        {
            public ReferencePoint First;
            public ReferencePoint Last;
            public bool IsRange;

            public override string ToString()
            {
                return IsRange ? First + ":" + Last : First.ToString();
            }
        }

        private struct ReferencePoint
        {
            public CellAddress Address;
            public bool ColumnFixed;
            public bool RowFixed;

            public ReferencePoint MovedBy(int columns, int rows)
            {
                return At(Address.Offset(ColumnFixed ? 0 : columns, RowFixed ? 0 : rows));
            }

            public ReferencePoint At(CellAddress address)
            {
                return new ReferencePoint { Address = address, ColumnFixed = ColumnFixed, RowFixed = RowFixed };
            }

            public override string ToString()
            {
                return (ColumnFixed ? "$" : string.Empty) + CellAddress.ColumnName(Address.Column)
                    + (RowFixed ? "$" : string.Empty) + Address.Row.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
