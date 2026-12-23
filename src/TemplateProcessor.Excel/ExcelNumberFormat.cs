using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TemplateProcessor.Excel
{

    /// <summary>
    /// Показує число або дату за кодом формату Excel, щоб виміряти ширину тексту. Розділювачі завжди «,» і «.»:
    /// вони не вужчі за пробіл і кому. Відступ «_x» і порожнє місце «?» замінюються символом тієї самої ширини.
    /// </summary>
    internal static class ExcelNumberFormat
    {
        private const string General = "General";
        private const int GeneralLength = 11;
        private const char DecimalPoint = '\u0001';
        private const double MaxDate = 2958466;

        private static readonly Regex Condition = new Regex(@"^(<=|>=|<>|<|>|=)\s*(-?[\d.]+)$", RegexOptions.Compiled);
        private static readonly Regex Elapsed = new Regex(@"^(h+|m+|s+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Fraction = new Regex(@"^(?<whole>[#0?,]+(?=[^#0?]))?(?<gap>[^#0?/]*)(?<top>[#0?]+)\s*/\s*(?<bottom>[#0?\d]+)", RegexOptions.Compiled);
        private static readonly NumberFormatInfo Separators = new NumberFormatInfo { NumberDecimalSeparator = DecimalPoint.ToString() };

        /// <summary>Вбудовані формати, яких Excel не описує у файлі.</summary>
        private static readonly Dictionary<uint, string> BuiltIn = new Dictionary<uint, string>
        {
            [0] = General, [1] = "0", [2] = "0.00", [3] = "#,##0", [4] = "#,##0.00",
            [9] = "0%", [10] = "0.00%", [11] = "0.00E+00", [12] = "# ?/?", [13] = "# ??/??",
            [14] = "dd.mm.yyyy", [15] = "d-mmm-yy", [16] = "d-mmm", [17] = "mmm-yy",
            [18] = "h:mm AM/PM", [19] = "h:mm:ss AM/PM", [20] = "h:mm", [21] = "h:mm:ss", [22] = "dd.mm.yyyy h:mm",
            [37] = "#,##0_);(#,##0)", [38] = "#,##0_);(#,##0)", [39] = "#,##0.00_);(#,##0.00)", [40] = "#,##0.00_);(#,##0.00)",
            [45] = "mm:ss", [46] = "[h]:mm:ss", [47] = "mm:ss.0", [48] = "##0.0E+0", [49] = "@"
        };

        public static string BuiltInCode(uint formatId)
        {
            string code;
            if (BuiltIn.TryGetValue(formatId, out code))
            {
                return code;
            }
            var isCurrency = (formatId >= 5 && formatId <= 8) || (formatId >= 41 && formatId <= 44);
            return isCurrency ? "_-#,##0.00 \"" + CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol + "\"_-" : "#,##0.00";
        }

        public static string Format(decimal number, string code)
        {
            var sections = Sections(code).Select(Section.Parse).ToList();
            var index = SectionFor(number, sections);
            var section = sections[index];
            var isNegativeSection = index == 1 && sections.All(s => s.Condition == null);
            if (section.IsDate)
            {
                return number >= 0 && (double)number < MaxDate ? section.FormatDate(number) : FormatGeneral(number);
            }
            return section.FormatNumber(isNegativeSection ? Math.Abs(number) : number);
        }

        private static int SectionFor(decimal number, List<Section> sections)
        {
            if (sections.Any(section => section.Condition != null))
            {
                var match = sections.FindIndex(section => section.Condition != null && section.Condition(number));
                return match >= 0 ? match : Math.Max(sections.FindIndex(section => section.Condition == null), 0);
            }
            if (number < 0 && sections.Count > 1)
            {
                return 1;
            }
            return number == 0 && sections.Count > 2 ? 2 : 0;
        }

        /// <summary>Формат «Загальний»: до 11 знаків, далі — експонента.</summary>
        private static string FormatGeneral(decimal number)
        {
            var size = Math.Abs(number);
            var plain = size.ToString("0.############################", CultureInfo.InvariantCulture);
            if (plain.Length <= GeneralLength)
            {
                return number < 0 ? "-" + plain : plain;
            }
            if (size >= 100000000000m || (size > 0 && size < 0.0001m))
            {
                return number.ToString("0.#####E+00", CultureInfo.InvariantCulture);
            }
            var wholeDigits = decimal.Truncate(size).ToString(CultureInfo.InvariantCulture).Length;
            return Math.Round(number, Math.Max(0, GeneralLength - 1 - wholeDigits), MidpointRounding.AwayFromZero)
                .ToString("0.##########", CultureInfo.InvariantCulture);
        }

        private static IEnumerable<string> Sections(string code)
        {
            var start = 0;
            for (var i = 0; i < code.Length; i++)
            {
                switch (code[i])
                {
                    case '"':
                        i = EndOf(code, '"', i);
                        break;
                    case '[':
                        i = EndOf(code, ']', i);
                        break;
                    case '\\': case '_': case '*':
                        i++;
                        break;
                    case ';':
                        yield return code.Substring(start, i - start);
                        start = i + 1;
                        break;
                }
            }
            yield return code.Substring(start);
        }

        private static int EndOf(string code, char closing, int opening)
        {
            var end = code.IndexOf(closing, opening + 1);
            return end < 0 ? code.Length : end;
        }

        /// <summary>Шматок формату: дослівний текст або код (цифрові місця чи літери дати).</summary>
        private struct Token
        {
            public Token(string text, bool isLiteral, bool isElapsed = false)
            {
                Text = text;
                IsLiteral = isLiteral;
                IsElapsed = isElapsed;
            }

            public string Text { get; }

            public bool IsLiteral { get; }

            public bool IsElapsed { get; }

            /// <summary>d, m, y, h, s або a (AM/PM) для частини дати, інакше '\0'.</summary>
            public char DatePart => !IsLiteral && !string.IsNullOrEmpty(Text) && "dmyhsa".IndexOf(char.ToLowerInvariant(Text[0])) >= 0
                ? char.ToLowerInvariant(Text[0])
                : '\0';
        }

        private sealed class Section
        {
            private readonly List<Token> _tokens = new List<Token>();
            private CultureInfo _culture = CultureInfo.CurrentCulture;

            public Func<decimal, bool> Condition { get; private set; }

            public bool IsDate => _tokens.Any(token => token.DatePart != '\0');

            public static Section Parse(string code)
            {
                var section = new Section();
                for (var i = 0; i < code.Length; i++)
                {
                    var c = code[i];
                    if (c == '"' || c == '[')
                    {
                        var end = EndOf(code, c == '"' ? '"' : ']', i);
                        var inside = code.Substring(i + 1, Math.Min(end, code.Length) - i - 1);
                        if (c == '"')
                        {
                            section._tokens.Add(new Token(inside, true));
                        }
                        else
                        {
                            section.AddBracketed(inside);
                        }
                        i = end;
                    }
                    else if (c == '\\' || c == '_')
                    {
                        i++;
                        section._tokens.Add(new Token(i < code.Length ? code[i].ToString() : string.Empty, true));
                    }
                    else if (c == '*')
                    {
                        i++;
                    }
                    else
                    {
                        var token = CodeAt(code, i);
                        section._tokens.Add(token);
                        i += token.Text.Length - 1;
                    }
                }
                return section;
            }

            private static Token CodeAt(string code, int start)
            {
                foreach (var word in new[] { General, "AM/PM", "A/P", "E+", "E-" })
                {
                    if (string.Compare(code, start, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        return new Token(code.Substring(start, word.Length), false);
                    }
                }
                var c = char.ToLowerInvariant(code[start]);
                if ("dmyhs".IndexOf(c) >= 0)
                {
                    var end = start;
                    while (end < code.Length && char.ToLowerInvariant(code[end]) == c)
                    {
                        end++;
                    }
                    return new Token(code.Substring(start, end - start), false);
                }
                return new Token(code[start].ToString(), "0#?.,%/@".IndexOf(c) < 0);
            }

            /// <summary>[$₴-422] — валюта і мова, [h] — години понад добу, [&gt;=1000] — умова, решта — колір.</summary>
            private void AddBracketed(string inside)
            {
                if (inside.StartsWith("$", StringComparison.Ordinal))
                {
                    var dash = inside.LastIndexOf('-');
                    _tokens.Add(new Token(dash < 0 ? inside.Substring(1) : inside.Substring(1, dash - 1), true));
                    _culture = dash < 0 ? _culture : CultureOf(inside.Substring(dash + 1)) ?? _culture;
                    return;
                }
                if (Elapsed.IsMatch(inside))
                {
                    _tokens.Add(new Token(inside, false, true));
                    return;
                }
                var condition = ExcelNumberFormat.Condition.Match(inside);
                decimal limit;
                if (condition.Success && decimal.TryParse(condition.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out limit))
                {
                    var comparison = condition.Groups[1].Value;
                    Condition = number => Matches(number.CompareTo(limit), comparison);
                }
            }

            private static bool Matches(int order, string comparison)
            {
                return comparison == "<>" ? order != 0
                    : (order < 0 && comparison[0] == '<') || (order > 0 && comparison[0] == '>') || (order == 0 && comparison.EndsWith("="));
            }

            private static CultureInfo CultureOf(string locale)
            {
                try
                {
                    int id;
                    if (!int.TryParse(locale, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id))
                    {
                        return CultureInfo.GetCultureInfo(locale);
                    }
                    id &= 0xFFFF;
                    if (id >= 0xF000 && id < 0xFC00)
                    {
                        return null; // F800 і F400 — системні дата і час
                    }
                    return CultureInfo.GetCultureInfo(id >= 0xFC00 ? 0x400 | (id & 0x3FF) : id);
                }
                catch (ArgumentException)
                {
                    return null;
                }
            }

            public string FormatNumber(decimal number)
            {
                if (_tokens.Any(token => IsCode(token, General) || IsCode(token, "@")))
                {
                    return string.Concat(_tokens.Select(token => token.IsLiteral ? token.Text : FormatGeneral(number)));
                }
                if (_tokens.Any(token => IsCode(token, "/")))
                {
                    return FormatFraction(number);
                }
                if (_tokens.Count == 0)
                {
                    return string.Empty;
                }
                // Решту вміє .NET: 0 # , . % E+ означають у ньому те саме, що в Excel.
                var format = new StringBuilder();
                var isAfterPoint = false;
                foreach (var token in _tokens)
                {
                    isAfterPoint |= IsCode(token, ".");
                    if (token.IsLiteral)
                    {
                        AppendLiteral(format, token.Text);
                    }
                    else if (isAfterPoint && token.Text == ",")
                    {
                        number /= 1000; // «0.0,» — тисячі; .NET ділить лише за коми перед розділювачем
                    }
                    else
                    {
                        format.Append(token.Text == "?" ? "0" : token.Text);
                    }
                }
                var text = number.ToString(format.ToString(), Separators);
                // На відміну від .NET, Excel показує розділювач і тоді, коли дробових цифр немає: «5,» для формату #.##
                var losesPoint = isAfterPoint && text.IndexOf(DecimalPoint) < 0;
                return text.Replace(DecimalPoint, '.') + (losesPoint ? "." : string.Empty);
            }

            private static bool IsCode(Token token, string code)
            {
                return !token.IsLiteral && string.Equals(token.Text, code, StringComparison.OrdinalIgnoreCase);
            }

            private static void AppendLiteral(StringBuilder format, string text)
            {
                foreach (var c in text)
                {
                    format.Append('\\').Append(c);
                }
            }

            /// <summary>Цифри дробу для ширини не важливі: важлива їхня кількість.</summary>
            private string FormatFraction(decimal number)
            {
                var code = string.Concat(_tokens.Select(token => token.Text));
                var fraction = Fraction.Match(code);
                if (!fraction.Success)
                {
                    return FormatGeneral(number);
                }
                var hasWhole = fraction.Groups["whole"].Success;
                var maxBottom = Math.Pow(10, fraction.Groups["bottom"].Length) - 1;
                var top = hasWhole ? string.Empty : Math.Ceiling(Math.Abs((double)number) * maxBottom).ToString("0", CultureInfo.InvariantCulture);
                return (number < 0 ? "-" : string.Empty)
                    + (hasWhole ? decimal.Truncate(Math.Abs(number)).ToString(CultureInfo.InvariantCulture) + fraction.Groups["gap"].Value : string.Empty)
                    + top.PadLeft(fraction.Groups["top"].Length, '0') + "/" + fraction.Groups["bottom"].Value.Replace('?', '0').Replace('#', '0')
                    + code.Substring(fraction.Length);
            }

            public string FormatDate(decimal number)
            {
                var date = DateTime.FromOADate(0).AddSeconds(Math.Round((double)number * 86400));
                var isTwelveHour = _tokens.Any(token => token.DatePart == 'a');
                var text = new StringBuilder();
                for (var i = 0; i < _tokens.Count; i++)
                {
                    var token = _tokens[i];
                    text.Append(token.DatePart == '\0'
                        ? token.Text
                        : token.IsElapsed ? ElapsedPart(token, number) : DatePart(token, date, isTwelveHour, IsMinutes(i)));
                }
                return text.ToString();
            }

            /// <summary>m — це хвилини одразу після годин або перед секундами, інакше — місяць.</summary>
            private bool IsMinutes(int index)
            {
                return _tokens.Take(index).LastOrDefault(token => token.DatePart != '\0').DatePart == 'h'
                    || _tokens.Skip(index + 1).FirstOrDefault(token => token.DatePart != '\0').DatePart == 's';
            }

            private static string ElapsedPart(Token token, decimal days)
            {
                var units = token.DatePart == 'h' ? 24 : token.DatePart == 'm' ? 1440 : 86400;
                return Math.Floor(Math.Round(days * 86400) * units / 86400).ToString(new string('0', token.Text.Length), CultureInfo.InvariantCulture);
            }

            private string DatePart(Token token, DateTime date, bool isTwelveHour, bool isMinutes)
            {
                var length = token.Text.Length;
                switch (token.DatePart)
                {
                    case 'a':
                        return (date.Hour < 12 ? "AM" : "PM").Substring(0, length == 3 ? 1 : 2);
                    case 'y':
                        return date.ToString(length > 2 ? "yyyy" : "yy", CultureInfo.InvariantCulture);
                    case 'd':
                        return length > 2 ? date.ToString(length == 3 ? "ddd" : "dddd", _culture) : TwoDigits(date.Day, length);
                    case 'h':
                        return TwoDigits(isTwelveHour ? (date.Hour + 11) % 12 + 1 : date.Hour, length);
                    case 's':
                        return TwoDigits(date.Second, length);
                }
                if (isMinutes || length < 3)
                {
                    return TwoDigits(isMinutes ? date.Minute : date.Month, length);
                }
                var names = _culture.DateTimeFormat;
                var month = date.Month - 1;
                if (length == 3)
                {
                    return Longer(names.AbbreviatedMonthNames[month], names.AbbreviatedMonthGenitiveNames[month]);
                }
                return length == 5 ? names.MonthNames[month].Substring(0, 1) : Longer(names.MonthNames[month], names.MonthGenitiveNames[month]);
            }

            private static string TwoDigits(int value, int length)
            {
                return value.ToString(length > 1 ? "00" : "0", CultureInfo.InvariantCulture);
            }

            /// <summary>Відмінок місяця Excel обирає залежно від мови формату («грудень» чи «грудня»), тож береться довший.</summary>
            private static string Longer(string first, string second)
            {
                return second.Length > first.Length ? second : first;
            }
        }
    }
}
