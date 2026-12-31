using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Milvasoft.Components.Excel;

/// <summary>
/// Registration of the excel exporter.
/// </summary>
public static class ExcelServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="IExcelExporter"/> as scoped, if it is not registered yet.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Sets the options of the exports. When null, the defaults are used.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaExcelExporter(this IServiceCollection services, Action<ExcelExportOptions> configure = null)
    {
        var builder = services.AddOptions<ExcelExportOptions>();

        if (configure != null)
            builder.Configure(configure);

        services.TryAddScoped<IExcelExporter, ExcelExporter>();

        return services;
    }
}
