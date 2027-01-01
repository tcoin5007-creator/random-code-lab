using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using PersonalOfficeSuite.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHealthChecks(
    "/health/live",
    new HealthCheckOptions
    {
        Predicate = _ => false
    });

app.MapGet("/api/v1/system/status", () =>
{
    var response = new SystemStatus(
        ProductName: "Personal Office Suite",
        ServiceName: "personal-office-suite-api",
        Phase: "foundation-runtime",
        LifecycleStatus: "operational",
        ApiVersion: "v1",
        Engines: EngineRegistry.GetAll());

    return Results.Ok(response);
});

app.MapGet("/api/v1/engines", () => Results.Ok(EngineRegistry.GetAll()));

app.Run();

public sealed record SystemStatus(
    string ProductName,
    string ServiceName,
    string Phase,
    string LifecycleStatus,
    string ApiVersion,
    IReadOnlyList<EngineDescriptor> Engines);
