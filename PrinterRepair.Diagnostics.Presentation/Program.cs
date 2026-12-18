using System.Text.Json.Serialization;
using PrinterRepair.Diagnostics.Application.Abstractions.Messaging;
using PrinterRepair.Diagnostics.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

var applicationAssembly = typeof(ICommand<>).Assembly;
foreach (var implementationType in applicationAssembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
{
    var handlerInterfaces = implementationType.GetInterfaces()
        .Where(i => i.IsGenericType &&
                    (i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) ||
                     i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)));

    foreach (var handlerInterface in handlerInterfaces)
    {
        builder.Services.AddScoped(handlerInterface, implementationType);
    }
}

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    await app.Services.InitializeDatabaseAsync();
}

app.MapHealthChecks("/health/live");
app.MapControllers();

app.Run();
