using Milvasoft.Components.Rest.MilvaResponse;

namespace Milvasoft.Components.Excel;

/// <summary>
/// Exports lists to xlsx.
/// </summary>
public interface IExcelExporter
{
    /// <summary>
    /// Exports the items.
    /// </summary>
    /// <typeparam name="T">Type of the rows.</typeparam>
    /// <param name="items">Rows of the sheet.</param>
    /// <param name="columns">Columns of the sheet. When null or empty, the public properties of <typeparamref name="T"/> are used.</param>
    /// <param name="options">Options of this export. When null, the registered options are used.</param>
    /// <returns>The workbook, positioned at its start.</returns>
    MemoryStream Export<T>(IEnumerable<T> items, IReadOnlyList<ExcelColumn<T>> columns = null, ExcelExportOptions options = null);

    /// <summary>
    /// Exports the data of a list response. When the response has metadata, its displayed columns, localized names, display formats and
    /// default values are used.
    /// </summary>
    /// <typeparam name="T">Type of the rows.</typeparam>
    /// <param name="response">Response of a list query.</param>
    /// <param name="options">Options of this export. When null, the registered options are used.</param>
    /// <returns>The workbook, positioned at its start.</returns>
    MemoryStream Export<T>(ListResponse<T> response, ExcelExportOptions options = null);

    /// <summary>
    /// Exports the items into <paramref name="destination"/>, for example a file.
    /// </summary>
    /// <typeparam name="T">Type of the rows.</typeparam>
    /// <param name="destination">Stream the workbook is written to.</param>
    /// <param name="items">Rows of the sheet.</param>
    /// <param name="columns">Columns of the sheet. When null or empty, the public properties of <typeparamref name="T"/> are used.</param>
    /// <param name="options">Options of this export. When null, the registered options are used.</param>
    void ExportTo<T>(Stream destination, IEnumerable<T> items, IReadOnlyList<ExcelColumn<T>> columns = null, ExcelExportOptions options = null);
}
