using ClothRentingStore.Core.Interfaces.Services;
using ClothRentingStore.Services.Barcodes;
using ClothRentingStore.Services.Reports;
using Microsoft.Extensions.DependencyInjection;

namespace ClothRentingStore.Services;

/// <summary>
/// Dependency injection extensions for the application services layer.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers domain and application services.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IBarcodeService, BarcodeService>();
        services.AddTransient<IPdfReportService, PdfReportService>();

        return services;
    }
}
