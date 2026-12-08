using ClothRentingStore.Core.Interfaces.Repositories;
using ClothRentingStore.Data.Context;
using ClothRentingStore.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothRentingStore.Data;

/// <summary>
/// Dependency injection extensions for the data access layer.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the Entity Framework Core DbContext, generic repositories, and unit of work.
    /// </summary>
    public static IServiceCollection AddDataServices(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<ClothRentingDbContext>(options =>
            options.UseSqlite(connectionString));

        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
