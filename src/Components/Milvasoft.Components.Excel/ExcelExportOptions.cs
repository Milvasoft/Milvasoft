namespace Milvasoft.Components.Excel;

/// <summary>
/// Options of an export.
/// </summary>
public class ExcelExportOptions
{
    /// <summary>
    /// Name of the sheet. Characters Excel does not allow are replaced and the name is cut to 31 characters.
    /// </summary>
    public string SheetName { get; set; } = "Sheet1";

    /// <summary>
    /// Largest number of rows to export. A longer list throws a <see cref="Core.Exceptions.MilvaUserFriendlyException"/> with
    /// <see cref="RowLimitMessageKey"/>, nothing is cut silently. The workbook is built in memory, so raise it with care.
    /// </summary>
    public int MaxRowCount { get; set; } = 100_000;

    /// <summary>
    /// Localizer key of the error thrown when the list is longer than <see cref="MaxRowCount"/>. The limit is its format argument.
    /// </summary>
    public string RowLimitMessageKey { get; set; } = "ExportRowLimitExceeded";

    /// <summary>
    /// Excel format of date and time cells.
    /// </summary>
    public string DateTimeFormat { get; set; } = "yyyy-MM-dd HH:mm:ss";

    /// <summary>
    /// Excel format of date cells.
    /// </summary>
    public string DateFormat { get; set; } = "yyyy-MM-dd";

    /// <summary>
    /// Localizer key of true. Written as it is when there is no resource.
    /// </summary>
    public string YesKey { get; set; } = "Yes";

    /// <summary>
    /// Localizer key of false. Written as it is when there is no resource.
    /// </summary>
    public string NoKey { get; set; } = "No";

    /// <summary>
    /// Number of rows the column widths are calculated from. Zero keeps the default widths.
    /// </summary>
    public int ColumnWidthSampleSize { get; set; } = 100;

    /// <summary>
    /// Writes the <c>ToString()</c> text of every value in the current culture instead of typed cells. Default is false. When enabled, Excel
    /// cannot sum, sort or filter the values as numbers and dates, enums and booleans are not localized, and an object of the application shows
    /// everything its <c>ToString()</c> returns, for a record all of its members.
    /// </summary>
    public bool WriteValuesAsText { get; set; }

    /// <summary>
    /// Property names that are not exported when the columns are taken from the row type. Case insensitive.
    /// </summary>
    public ISet<string> ExcludedProperties { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
