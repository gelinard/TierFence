using System.Text.Json;
using Azure.Core.Serialization;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TierFence;
using WeatherStations;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

builder.Services.AddWeatherStations(builder.Configuration);

// HTTP responses go through ASP.NET Core, whose JSON options AddTierFence already guards.
// The worker has its own serializer (used by output bindings); guard that one too.
builder.Services.Configure<WorkerOptions>(worker =>
{
    var json = new JsonSerializerOptions(JsonSerializerOptions.Web);
    TierFenceGuard.Protect(json);
    worker.Serializer = new JsonObjectSerializer(json);
});

if (builder.Environment.IsDevelopment())
    builder.UseMiddleware<DemoAuthentication>();

builder.Build().Run();
