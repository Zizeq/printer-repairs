using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using PrinterRepair.BAH.Application.Abstractions.Messaging;
using PrinterRepair.BAH.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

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

builder.Services.AddBahInfrastructure(builder.Configuration);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Mandatory for compliance with enum: [Issued, Paid, HandedOver, StorageFeeApplied, Cancelled] in openapi-bah.yaml
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var problemDetails = new ValidationProblemDetails(context.ModelState)
            {
                Type = "https://printerrepair.local/errors/validation.contract_violation",
                Title = "Contract input validation failed",
                Status = StatusCodes.Status400BadRequest,
                Detail = "One or more request fields violate the OpenAPI 3.1 contract constraints.",
                Instance = context.HttpContext.Request.Path
            };
            problemDetails.Extensions["errorCode"] = "validation.contract_violation";

            return new BadRequestObjectResult(problemDetails)
            {
                ContentTypes = { "application/problem+json" }
            };
        };
    });

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    await app.Services.ApplyBahMigrationsAsync();
}

app.MapHealthChecks("/health/live");
app.MapControllers();

app.Run();

public partial class Program { }
