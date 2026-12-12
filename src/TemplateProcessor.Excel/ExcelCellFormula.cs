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

    public sealed class ExcelCellFormula
    {
        public const string RowToken = "{row}";

        public ExcelCellFormula(string text)
        {
            Text = text;
        }

        public string Text { get; }
    }
}
