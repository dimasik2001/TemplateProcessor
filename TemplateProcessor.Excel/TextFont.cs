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

    public struct TextFont
    {
        public TextFont(string name, double size, bool bold, bool italic)
        {
            Name = name;
            Size = size;
            Bold = bold;
            Italic = italic;
        }

        public string Name { get; }

        public double Size { get; }

        public bool Bold { get; }

        public bool Italic { get; }
    }
}
