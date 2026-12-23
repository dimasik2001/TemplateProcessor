namespace TemplateProcessor.Excel
{

    /// <summary>Властивості стилю клітинки, від яких залежить розмір тексту.</summary>
    internal struct CellTextStyle
    {
        public CellTextStyle(TextFont font, bool wrap, int indent, string numberFormat)
        {
            Font = font;
            Wrap = wrap;
            Indent = indent;
            NumberFormat = numberFormat;
        }

        public TextFont Font { get; }

        public bool Wrap { get; }

        public int Indent { get; }

        /// <summary>Код формату чисел, наприклад <c>#,##0.00 "грн"</c>.</summary>
        public string NumberFormat { get; }
    }
}
