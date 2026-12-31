using ClosedXML.Excel;
using Microsoft.Extensions.Options;
using Milvasoft.Attributes.Annotations;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Milvasoft.Components.Excel;

/// <summary>
/// Exports lists to xlsx with ClosedXML.
/// </summary>
/// <remarks>
/// Texts are never written as formulas. Texts Excel would read as a formula when the cell is edited also get the quote prefix.
/// </remarks>
/// <param name="localizer">Localizer of enum and boolean texts.</param>
/// <param name="options">Options used when an export does not get its own.</param>
public partial class ExcelExporter(IMilvaLocalizer localizer = null, IOptions<ExcelExportOptions> options = null) : IExcelExporter
{
    private const int _maxCellTextLength = 32_767;
    private const int _maxSheetNameLength = 31;
    private const int _maxDataRowCount = 1_048_575;
    private const long _maxExactNumber = 9_007_199_254_740_992;

    private readonly IMilvaLocalizer _localizer = localizer;
    private readonly ExcelExportOptions _options = options?.Value ?? new ExcelExportOptions();

    /// <inheritdoc/>
    public MemoryStream Export<T>(IEnumerable<T> items, IReadOnlyList<ExcelColumn<T>> columns = null, ExcelExportOptions options = null)
    {
        var stream = new MemoryStream();

        ExportTo(stream, items, columns, options);

        stream.Position = 0;

        return stream;
    }

    /// <inheritdoc/>
    public MemoryStream Export<T>(ListResponse<T> response, ExcelExportOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(response);

        var exportOptions = options ?? _options;
        var columns = response.Metadatas is { Count: > 0 } ? GetColumns<T>(response.Metadatas, exportOptions) : null;

        return Export(response.Data, columns, exportOptions);
    }

    /// <inheritdoc/>
    public void ExportTo<T>(Stream destination, IEnumerable<T> items, IReadOnlyList<ExcelColumn<T>> columns = null, ExcelExportOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(destination);

        var exportOptions = options ?? _options;

        if (columns is not { Count: > 0 })
            columns = GetColumns<T>(exportOptions);

        using var workbook = new XLWorkbook();

        Write(workbook.AddWorksheet(ToSheetName(exportOptions.SheetName)), items ?? [], columns, exportOptions);

        workbook.SaveAs(destination);
    }

    private void Write<T>(IXLWorksheet worksheet, IEnumerable<T> items, IReadOnlyList<ExcelColumn<T>> columns, ExcelExportOptions options)
    {
        var maxRowCount = Math.Min(options.MaxRowCount, _maxDataRowCount);

        if (items.TryGetNonEnumeratedCount(out var count) && count > maxRowCount)
            throw RowLimitExceeded(options, maxRowCount);

        for (var column = 0; column < columns.Count; column++)
        {
            var cell = worksheet.Cell(1, column + 1);

            WriteText(cell, columns[column].Header);

            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        var row = 1;

        foreach (var item in items)
        {
            if (row > maxRowCount)
                throw RowLimitExceeded(options, maxRowCount);

            row++;

            if (item == null)
                continue;

            for (var column = 0; column < columns.Count; column++)
            {
                var value = columns[column].Value(item);

                if (value != null)
                    WriteValue(worksheet.Cell(row, column + 1), value, columns[column].NumberFormat, options);
            }
        }

        if (options.ColumnWidthSampleSize <= 0)
            return;

        // Measuring every cell is slow and allocates a lot, the first rows are enough.
        var lastSampleRow = (int)Math.Min(row, options.ColumnWidthSampleSize + 1L);

        for (var column = 0; column < columns.Count; column++)
            worksheet.Column(column + 1).AdjustToContents(1, lastSampleRow, 8, 80);
    }

    private void WriteValue(IXLCell cell, object value, string numberFormat, ExcelExportOptions options)
    {
        if (options.WriteValuesAsText)
        {
            WriteText(cell, ToText(value, options));

            if (value is DateTime or DateTimeOffset)
                numberFormat ??= options.DateTimeFormat;

            if (numberFormat != null)
                cell.Style.NumberFormat.Format = numberFormat;

            return;
        }

        if (value is DateTimeOffset offset)
            value = offset.UtcDateTime;

        switch (value)
        {
            // Excel has no dates before 1900, they are written as texts below.
            case DateTime date when date.Year >= 1900:
                cell.Value = date;
                numberFormat ??= options.DateTimeFormat;
                break;
            case DateOnly date when date.Year >= 1900:
                cell.Value = date.ToDateTime(TimeOnly.MinValue);
                numberFormat ??= options.DateFormat;
                break;
            case TimeOnly time:
                cell.Value = time.ToTimeSpan();
                numberFormat ??= "HH:mm:ss";
                break;
            case TimeSpan duration when duration >= TimeSpan.Zero:
                cell.Value = duration;
                numberFormat ??= "[h]:mm:ss";
                break;
            case byte or sbyte or short or ushort or int or uint:
            case long number when number is >= -_maxExactNumber and <= _maxExactNumber:
            case ulong unsigned when unsigned <= _maxExactNumber:
                cell.Value = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                break;
            case float single when float.IsFinite(single):
                cell.Value = double.Parse(single.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
                break;
            case double number when double.IsFinite(number):
                cell.Value = number;
                break;
            case decimal number:
                cell.Value = number;
                break;
            default:
                WriteText(cell, ToText(value, options));
                return;
        }

        if (numberFormat != null)
            cell.Style.NumberFormat.Format = numberFormat;
    }

    private static void WriteText(IXLCell cell, string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        if (text.Length > _maxCellTextLength)
            text = text[..(char.IsHighSurrogate(text[_maxCellTextLength - 1]) ? _maxCellTextLength - 1 : _maxCellTextLength)];

        var quotePrefix = text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '\'';

        // ClosedXML takes a leading apostrophe as the quote prefix itself, a second one keeps the apostrophe of the text.
        cell.Value = text[0] == '\'' ? $"'{text}" : text;

        if (quotePrefix)
            cell.Style.IncludeQuotePrefix = true;
    }

    private string ToText(object value, ExcelExportOptions options)
    {
        if (options.WriteValuesAsText)
            return value?.ToString();

        switch (value)
        {
            case null or byte[]:
                return null;
            case string text:
                return text;
            case bool flag:
                var key = flag ? options.YesKey : options.NoKey;
                return Localize(key) ?? key;
            case Enum enumValue:
                return Localize($"{enumValue.GetType().Name}.{enumValue}") ?? enumValue.ToString();
            case DateTime date:
                return date.ToString(options.DateTimeFormat, CultureInfo.InvariantCulture);
            case DateTimeOffset date:
                return date.UtcDateTime.ToString(options.DateTimeFormat, CultureInfo.InvariantCulture);
            case DateOnly date:
                return date.ToString(options.DateFormat, CultureInfo.InvariantCulture);
            case IEnumerable items:
                return string.Join(", ", items.Cast<object>().Select(i => ToText(i, options)).Where(t => !string.IsNullOrEmpty(t)));
            case IFormattable formattable:
                return formattable.ToString(null, CultureInfo.InvariantCulture);
        }

        // Other objects show their name only, their ToString could contain any of their members.
        var name = value.GetType().GetProperties().FirstOrDefault(p => p.Name == "Name" && p.GetIndexParameters().Length == 0);

        return name == null ? null : ToText(name.GetValue(value), options);
    }

    private string Localize(string key)
    {
        var localized = _localizer?[key];

        return localized?.ResourceFound == true ? localized.Value : null;
    }

    private static List<ExcelColumn<T>> GetColumns<T>(ExcelExportOptions options)
    {
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);

        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(Guid) || type == typeof(DateTime))
            return [new ExcelColumn<T>("Value", item => item)];

        var columns = GetProperties<T>(options).Where(IsVisible)
                                               .Select(p => new ExcelColumn<T>(p.Name, item => p.GetValue(item)))
                                               .ToList();

        return columns.Count > 0 ? columns : throw new MilvaDeveloperException($"The type '{type.Name}' has no property to export, pass the columns.");
    }

    private List<ExcelColumn<T>> GetColumns<T>(List<ResponseDataMetadata> metadatas, ExcelExportOptions options)
    {
        var properties = GetProperties<T>(options).ToList();
        var columns = new List<ExcelColumn<T>>();

        foreach (var metadata in metadatas.Where(m => m.Display))
        {
            var property = properties.Find(p => p.Name.Equals(metadata.Name, StringComparison.OrdinalIgnoreCase));

            if (property != null)
                columns.Add(new ExcelColumn<T>(metadata.LocalizedName ?? property.Name, CreateSelector<T>(property, metadata, options)));
        }

        return columns.Count > 0 ? columns : null;
    }

    private Func<T, object> CreateSelector<T>(PropertyInfo property, ResponseDataMetadata metadata, ExcelExportOptions options)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

        // Decimals stay numbers, their formats are usually currency signs for the screen.
        if (string.IsNullOrWhiteSpace(metadata.DisplayFormat) || type == typeof(decimal))
            return item => property.GetValue(item) ?? metadata.DefaultValue;

        return item =>
        {
            var hasMissingValue = false;

            var text = PlaceholderRegex().Replace(metadata.DisplayFormat, match =>
            {
                var value = ToText(GetValue(item, match.Groups[1].Value.Trim()), options);

                hasMissingValue |= value == null;

                return value;
            });

            return hasMissingValue ? metadata.DefaultValue : text;
        };
    }

    private static object GetValue(object source, string propertyPath)
    {
        foreach (var name in propertyPath.Split('.'))
        {
            var property = source?.GetType().GetProperty(name, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);

            source = property?.GetValue(source);
        }

        return source;
    }

    private static IEnumerable<PropertyInfo> GetProperties<T>(ExcelExportOptions options)
        => typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.GetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 && !options.ExcludedProperties.Contains(p.Name));

    // Without metadata the rules of these attributes cannot be applied, so their properties are left out.
    private static bool IsVisible(PropertyInfo property)
        => property.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false
           && !property.IsDefined(typeof(ExcludeFromMetadataAttribute))
           && !property.IsDefined(typeof(HideByRoleAttribute))
           && !property.IsDefined(typeof(MaskAttribute))
           && !property.IsDefined(typeof(MaskByRoleAttribute));

    private static string ToSheetName(string name)
    {
        name = SheetNameRegex().Replace(name ?? string.Empty, " ").Trim().Trim('\'');

        if (name.Length > _maxSheetNameLength)
            name = name[.._maxSheetNameLength].TrimEnd('\'');

        if (string.IsNullOrWhiteSpace(name))
            return "Sheet1";

        // Reserved by Excel.
        return name.Equals("History", StringComparison.OrdinalIgnoreCase) ? $"{name}_" : name;
    }

    private static MilvaUserFriendlyException RowLimitExceeded(ExcelExportOptions options, int maxRowCount)
        => new(options.RowLimitMessageKey, new object[] { maxRowCount });

    [GeneratedRegex(@"\{+([^{}]+)\}+")]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"[\\/?*\[\]:\x00-\x1F]")]
    private static partial Regex SheetNameRegex();
}
