using System.Text.Json.Serialization;
using DeviceTransfers;
using DeviceTransfers.Api;
using DeviceTransfers.Application;
using DeviceTransfers.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured");

builder.Services.AddDeviceTransfers(connectionString);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HeaderCurrentUser>();
builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());

    // The answer to a malformed body does not name the classes it was read into
    options.AllowInputFormatterExceptionMessages = false;
});

var app = builder.Build();

// A sample host may create its own tables on start
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Database.MigrateAsync();
}

app.UseMiddleware<ApiExceptionMiddleware>();
app.MapControllers();

app.Run();
