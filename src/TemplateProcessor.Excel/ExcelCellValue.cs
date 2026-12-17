namespace TemplateProcessor.Excel
{
    /// <summary>
    /// Значення ключа разом із приміткою (Note), яку треба поставити на клітинку.
    /// Примітка ставиться лише тоді, коли значення не порожнє (не null і не порожній рядок).
    /// </summary>
    public sealed class ExcelCellValue
    {
        public ExcelCellValue(object value, string note)
        {
            Value = value is ExcelCellValue inner ? inner.Value : value;
            Note = note;
        }

        public object Value { get; }

        public string Note { get; }

        internal bool HasNote => !string.IsNullOrWhiteSpace(Note) && !IsEmpty(Value);

        internal static object Unwrap(object value)
        {
            return value is ExcelCellValue cellValue ? cellValue.Value : value;
        }

        internal static bool IsEmpty(object value)
        {
            return value == null || (value is string text && text.Length == 0);
        }
    }
}
