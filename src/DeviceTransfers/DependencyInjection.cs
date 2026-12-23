using DeviceTransfers.Application;
using DeviceTransfers.Catalog;
using DeviceTransfers.Domain;
using DeviceTransfers.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DeviceTransfers;

public static class DependencyInjection
{
    // The host adds its own ICurrentUser
    public static IServiceCollection AddDeviceTransfers(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<InventoryDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IInventoryRouteRepository, InventoryRouteRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ProductCatalog>();
        services.AddScoped<IProductCatalog>(provider => provider.GetRequiredService<ProductCatalog>());
        services.AddScoped<IProductTransfers>(provider => provider.GetRequiredService<ProductCatalog>());

        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(config =>
        {
            config.RegisterServicesFromAssembly(assembly);

            // Behaviors run in registration order, and validation must happen before the transaction opens
            config.AddOpenBehavior(typeof(ValidationBehavior<,>));
            config.AddOpenBehavior(typeof(TransactionBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly);

        return services;
    }
}
