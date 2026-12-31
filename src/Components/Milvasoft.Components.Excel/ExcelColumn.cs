namespace Milvasoft.Components.Excel;

/// <summary>
/// One column of an exported sheet.
/// </summary>
/// <typeparam name="T">Type of the exported rows.</typeparam>
/// <param name="Header">Text of the header cell.</param>
/// <param name="Value">Selects the value of the cell from the row.</param>
/// <param name="NumberFormat">Excel number format of the numeric and date cells, for example <c>#,##0.00</c>.</param>
public sealed record ExcelColumn<T>(string Header, Func<T, object> Value, string NumberFormat = null);
