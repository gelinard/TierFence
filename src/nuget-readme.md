# TierFence

Give every subscription tier its own view of your API's JSON, without masking code that leaks the day someone adds a field.

You mark each property with who may see it, and System.Text.Json leaves out everything the caller's tier doesn't include. A property nobody marked is a build error, so a new field can't slip out to every tier by accident.

> **Preview.** Versions 0.x can change the API from one release to the next.

## Packages

| Package | What it's for |
|---|---|
| `TierFence` | The attributes, the policy, per-tier serializer options, delays and the catalog. Includes the TF0001 analyzer. No dependencies beyond .NET. |
| `TierFence.AspNetCore` | Minimal APIs, MVC and Azure Functions: finds the caller's tier, writes the response for it and guards against shortcuts. |
| `TierFence.Cosmos` | Azure Cosmos DB queries that load only the tier's fields and released items, with cursor paging. |

All three need .NET 10.

## Quick start

```
dotnet add package TierFence.AspNetCore --prerelease
```

Mark the type:

```csharp
[TierFenced]
public sealed class StationReading
{
    [Public] public required string StationId { get; init; }
    [Public, DelayAnchor] public required DateTimeOffset ObservedAt { get; init; }
    [Public] public double TemperatureC { get; init; }
    [Gate("humidity")] public double? Humidity { get; init; }
    [Gate("wind")] public double? WindSpeed { get; init; }
}
```

Declare the tiers, lowest first, and the tier each feature unlocks from:

```csharp
builder.Services.AddTierFence(f => f
    .Tiers("guest", "free", "standard", "premium")
    .Feature("humidity").From("free")
    .Feature("wind").From("standard")
    .Delay(TimeSpan.FromMinutes(60), "guest", "free")
    .AddTypesFrom(typeof(StationReading).Assembly));

builder.Services.AddScoped<ITierResolver, SubscriptionTierResolver>();   // your code: finds the caller's tier
```

Return responses through TierFence:

```csharp
var readings = app.MapGroup("/readings").WithTierFence();

readings.MapGet("/{id}", async (string id, ReadingStore store) =>
    await store.FindAsync(id) is { } reading ? TierFenceResults.Ok(reading) : Results.NotFound());
```

A `free` caller now gets `stationId`, `observedAt`, `temperatureC` and `humidity`, and only for readings older than an hour. A `standard` caller also gets `windSpeed`.

## What you get

- **Deny by default, checked twice:** a property without `[Gate]` or `[Public]` is a build error (TF0001), and the app won't start with one either.
- **Hidden means gone:** hidden properties are left out of the JSON, never sent as null. Nested objects and lists are covered.
- **Delays that fail closed:** lower tiers can get new items later.
- **Entitlements you can review:** `ExportCatalogJson()` lists what every tier can see. Commit it as a snapshot test.
- **A guard against shortcuts:** a fenced object returned through `Results.Ok(...)` fails the request instead of sending every field.

## Learn more

- [Full documentation and comparison with other approaches](https://github.com/gelinard/TierFence#readme)
- [Sample: Azure Functions and Cosmos DB](https://github.com/gelinard/TierFence/tree/main/samples/WeatherStations.Functions)
- [TF0001](https://github.com/gelinard/TierFence/blob/main/docs/TF0001.md)
- [Cosmos DB recipes](https://github.com/gelinard/TierFence/blob/main/docs/cosmos-recipes.md)
- [Changelog](https://github.com/gelinard/TierFence/blob/main/CHANGELOG.md)

MIT licensed.
