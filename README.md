<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/logo-dark.svg">
    <img alt="TierFence" src="docs/assets/logo-light.svg" width="380">
  </picture>
</p>

<p align="center">
  <strong>Give every subscription tier its own view of your API's JSON,<br>
  without masking code that leaks the day someone adds a field.</strong>
</p>

<p align="center">
  <a href="https://github.com/gelinard/TierFence/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/gelinard/TierFence/actions/workflows/ci.yml/badge.svg"></a>
  <a href="https://www.nuget.org/packages/TierFence"><img alt="NuGet" src="https://img.shields.io/nuget/vpre/TierFence?label=nuget"></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4">
  <img alt="OWASP API3:2023" src="https://img.shields.io/badge/OWASP-API3%3A2023-1f6feb">
  <img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-green">
  <img alt="Status: preview" src="https://img.shields.io/badge/status-preview-orange">
</p>

<p align="center">
  <sub>System.Text.Json · ASP.NET Core · Azure Functions · Azure Cosmos DB · Roslyn analyzer</sub>
</p>

<p align="center">
  <a href="#quick-start">Quick start</a> ·
  <a href="#how-it-works">How it works</a> ·
  <a href="#how-it-compares">How it compares</a> ·
  <a href="#try-the-sample">Sample</a> ·
  <a href="#faq">FAQ</a>
</p>

---

**TierFence** is a small .NET library for freemium and tiered APIs. You mark each property with who may see it, and System.Text.Json leaves out everything the caller's tier doesn't include. A property nobody marked is a build error, so a new field can't slip out to every tier by accident.

> **One model. Each tier sees what it pays for. Forget an attribute and the build fails.**

## The problem this solves

You run an API with subscription plans. Every caller gets the same `StationReading`, but:

- **Free** callers see the temperature and humidity.
- **Standard** callers also see wind.
- **Guests** see new readings only after an hour.

The usual fix is a bit of masking code before the response goes out:

```csharp
if (!caller.HasPlan("standard"))
{
    reading.WindSpeed = null;
    // WindGust was added last month. Nobody remembered to add it here.
}
return Results.Ok(reading);
```

It works until someone adds a field next to a restricted one. Now `windGust` goes to every caller, `windSpeed: null` reads as "no wind data", and nothing fails. Nested objects and lists need their own masking, the delay is another `if` that's easy to forget, and nobody can see the whole "who sees what" picture in a code review.

This kind of bug is common enough that OWASP lists it as [API3:2023 Broken Object Property Level Authorization](https://owasp.org/API-Security/editions/2023/en/0xa3-broken-object-property-level-authorization/).

**TierFence turns it around.** Every property says who can see it, and the serializer enforces it:

```csharp
[TierFenced]
public sealed class StationReading
{
    [Public] public required string StationId { get; init; }
    [Gate("wind")] public double? WindSpeed { get; init; }
    public double? WindGust { get; init; }   // error TF0001: has neither [Gate] nor [Public]
}
```

## The idea

```text
                                        ┌─► guest      stationId, temperatureC           an hour late
   StationReading                       │
   every property says ──► TierFence ───┼─► free       + humidity                        an hour late
   who can see it                       │
                                        └─► standard   + humidity, windSpeed, windGust   right away
```

1. **Mark every property** with `[Public]` or `[Gate("feature")]`. The analyzer and the startup check make sure none is missed.
2. **Declare tiers and features in code:** `wind` unlocks from `standard`. A typo fails at startup.
3. **Return responses through TierFence.** Each tier gets its own System.Text.Json contract. Hidden properties are left out, also inside nested objects and lists.
4. **Commit the catalog.** It's a JSON file listing what every tier can see. When a pull request changes who sees what, the reviewer sees the diff.

## What you get

- **Deny by default, checked twice.** A property without an attribute is a build error ([TF0001](https://github.com/gelinard/TierFence/blob/main/docs/TF0001.md)), and the app won't start with one either.
- **Hidden means gone.** Hidden properties are left out of the JSON, never sent as `null`, so a hidden `false` can't pass for a real `false`.
- **Nested objects and lists are covered.** The rules live in the serializer contract, not in your mapping code.
- **Delays that fail closed.** Lower tiers can get new items later. An item with no timestamp counts as not released.
- **Entitlements you can review.** `ExportCatalogJson()` lists every tier's visible JSON paths. Commit it as a snapshot test, log its fingerprint at startup, and use it for your pricing page.
- **A guard against shortcuts.** Return a fenced object through `Results.Ok(...)` by mistake and the request fails instead of sending every field.
- **Upgrade hints.** A `TierFence-Withheld` header names the features a response left out, so a UI can show a lock.
- **Less data out of the database.** With Azure Cosmos DB, the query selects only the tier's fields and released items.
- **No dependencies beyond .NET** in the core package.

## Quick start

```
dotnet add package TierFence.AspNetCore --prerelease
```

**1. Mark the type.**

```csharp
[TierFenced]
public sealed class StationReading
{
    [Public] public required string StationId { get; init; }
    [Public, DelayAnchor] public required DateTimeOffset ObservedAt { get; init; }
    [Public] public double TemperatureC { get; init; }
    [Gate("humidity")] public double? Humidity { get; init; }
    [Gate("wind")] public double? WindSpeed { get; init; }
    [Gate("wind")] public double? WindGust { get; init; }
}
```

**2. Declare tiers, lowest first, and the tier each feature unlocks from.**

```csharp
builder.Services.AddTierFence(f => f
    .Tiers("guest", "free", "standard", "premium")
    .Feature("humidity").From("free")
    .Feature("wind").From("standard")
    .Delay(TimeSpan.FromMinutes(60), "guest", "free")
    .AddTypesFrom(typeof(StationReading).Assembly));
```

**3. Tell TierFence who the caller is.**

```csharp
builder.Services.AddScoped<ITierResolver, SubscriptionTierResolver>();

public sealed class SubscriptionTierResolver(TierPolicy policy, SubscriptionStore subscriptions) : ITierResolver
{
    public async ValueTask<TierResolution> ResolveAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.Identity?.IsAuthenticated != true)
            return TierResolution.Anonymous;

        var plan = await subscriptions.FindPlanAsync(user.FindFirstValue("sub")!, cancellationToken);
        return plan is null ? TierResolution.UnknownUser : TierResolution.Resolved(policy.GetTier(plan));
    }
}
```

**4. Return responses through TierFence.**

```csharp
var readings = app.MapGroup("/readings").WithTierFence();

readings.MapGet("/{id}", async (string id, ReadingStore store) =>
    await store.FindAsync(id) is { } reading ? TierFenceResults.Ok(reading) : Results.NotFound());
```

That's it. The same reading, per tier:

```
guest:    {"stationId":"st-042","observedAt":"2026-03-14T09:30:00+00:00","temperatureC":11.5}
free:     {"stationId":"st-042","observedAt":"2026-03-14T09:30:00+00:00","temperatureC":11.5,"humidity":87}
standard: {"stationId":"st-042","observedAt":"2026-03-14T09:30:00+00:00","temperatureC":11.5,"humidity":87,"windSpeed":6.2,"windGust":11.8}
```

`TierFenceResults.Ok` also works as an MVC action result and in Azure Functions. Not using ASP.NET Core? The core `TierFence` package gives you per-tier `JsonSerializerOptions` to use anywhere.

## How it works

One request for a `free` caller, from sign-in to response:

```text
   GET /stations/st-042/readings
              │
              ▼
        ITierResolver                       your code: who is calling, and on which plan?
              │  tier = free
              ▼
     CreateCosmosQuery(tier)                Cosmos DB returns only free's fields,
              │                             and only readings older than an hour
              ▼
     TierFenceResults.Ok(page)              System.Text.Json with free's contract:
              │                             hidden properties are left out
              ▼
   200 OK
   TierFence-Withheld: wind                 the UI can offer "upgrade for wind data"
```

Every step checks again. If the query forgets the delay, the response step still refuses to send an unreleased item.

## When someone makes a mistake

TierFence assumes people will make mistakes, and plans for them:

| If someone… | TierFence… |
|---|---|
| adds a property and forgets the attribute | fails the build (TF0001), and the startup as a backup |
| returns a fenced object with `Results.Ok(...)` | fails the request with a 500 instead of sending every field |
| writes a query that forgets the delay | returns 404 for a single unreleased item, or a 500 and an error log for a list |
| puts a dictionary or `object` behind `[Public]` | fails at startup: TierFence can't see inside, so it must be gated as a whole |
| mistypes a feature name in `[Gate]` | fails at startup: features are declared in code |
| moves a field to a cheaper tier | changes the committed catalog, so the reviewer sees it |
| signs in a user who has no subscription record | gives them the lowest tier, logs a warning and counts it in a metric |
| has a subscription lookup that throws | fails the request, instead of quietly downgrading a paying caller |

## How it compares

These are good tools for what they're built for. The table only asks about one job: **different response fields per subscription tier, in a REST API**.

| | Masking by hand | A DTO per tier | [Privileged](https://github.com/loresoft/privileged) | [Hot Chocolate](https://chillicream.com/docs/hotchocolate/security/authorization) | **TierFence** |
|---|---|---|---|---|---|
| **REST, minimal APIs, Azure Functions** | Yes | Yes | Yes | GraphQL only | **Yes** |
| **Hides fields without per-field code** | No | No, a mapping per tier | No, you call `Allowed(...)` per field | Yes | **Yes** |
| **Hidden fields are left out, not null** | Usually null | Yes | Up to you | Null, with an error | **Yes** |
| **A forgotten field fails the build** | No | No | No | No | **Yes** |
| **New items reach lower tiers later** | By hand | By hand | No | No | **Yes** |
| **One reviewable list of who sees what** | No | No | No | No | **Yes** |

### Why not…

**…mask fields by hand?** That's how most APIs start, and it leaks in the way shown above. The check lives far from the field, so a new field ships unprotected.

**…write a DTO per tier?** It's safe when you're careful, but you pay with a class and a mapping per tier for every type, and more for every nested object. Shared base DTOs are where fields slip down to lower tiers, and nothing shows the whole map in one place.

**…use `[JsonIgnore]` or a custom contract resolver?** `[JsonIgnore]` is the same for every caller. A custom contract is the right building block, and TierFence is built on [System.Text.Json contract customization](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/custom-contracts). The work is everything around it: deny by default, checking nested types, one set of options per tier, delays and the catalog.

**…use Privileged?** [Privileged](https://github.com/loresoft/privileged) is a rule engine with field-level rules, such as "may read `title` of `Post`". Your code still asks for each field and removes what's denied, so a field nobody asks about still goes out. It has no tiers, delays or catalog.

**…use GraphQL field authorization?** If you already serve GraphQL, use it: [Hot Chocolate](https://chillicream.com/docs/hotchocolate/security/authorization) authorizes single fields. A denied field comes back as `null` with an error, and a field is open to everyone unless you add authorization to it or its type.

**…use feature flags?** [Microsoft.FeatureManagement](https://learn.microsoft.com/azure/azure-app-configuration/feature-management-dotnet-reference) decides whether a feature is on for a user. It doesn't touch the JSON you send, so you still have to hide the fields.

**…use Microsoft's redaction package?** [Microsoft.Extensions.Compliance.Redaction](https://learn.microsoft.com/dotnet/core/extensions/data-redaction) masks classified data in logs. It erases or hashes values by data classification, not by the caller's plan.

## Packages

| Package | What it's for |
|---|---|
| [`TierFence`](https://www.nuget.org/packages/TierFence) | The attributes, the policy, per-tier serializer options, delays and the catalog. Includes the TF0001 analyzer. No dependencies beyond .NET. |
| [`TierFence.AspNetCore`](https://www.nuget.org/packages/TierFence.AspNetCore) | Minimal APIs, MVC and Azure Functions: finds the caller's tier, writes the response for it and guards against shortcuts. |
| [`TierFence.Cosmos`](https://www.nuget.org/packages/TierFence.Cosmos) | Azure Cosmos DB queries that load only the tier's fields and released items, with cursor paging. |

All three need .NET 10.

## Features in detail

### Delays

`Delay(...)` holds new items back from the listed tiers. The `[DelayAnchor]` property gives each item's time:

```csharp
DateTimeOffset? cutoff = policy.GetCutoff(free);   // now minus 60 minutes; null for tiers without a delay
```

Use the cutoff in your query so delayed tiers never load newer items. As a safety net, the tier's serializer refuses to write an item that isn't released yet.

### Snapshot the catalog

```csharp
[Fact]
public void Entitlements_are_unchanged()
{
    var approved = File.ReadAllText("entitlements.approved.json").ReplaceLineEndings("\n");

    Assert.Equal(approved, AppTiers.CreatePolicy().ExportCatalogJson());
}
```

Gating a new field, or moving one to another feature, now changes a file the reviewer sees. This is the `free` tier from the quick start:

```json
{
  "name": "free",
  "rank": 1,
  "delay": "PT1H",
  "features": [
    "humidity"
  ],
  "types": {
    "StationReading": {
      "public": [
        "$.observedAt",
        "$.stationId",
        "$.temperatureC"
      ],
      "humidity": [
        "$.humidity"
      ]
    }
  }
}
```

### Your own JSON settings

Tier options start from `JsonSerializerOptions.Web`. If your app uses other settings, pass them with `.UseJsonOptions(appJsonOptions)` so names and converters match. TierFence copies the options and never changes yours.

### Azure Cosmos DB

```csharp
var cosmos = new CosmosClient(endpoint, new DefaultAzureCredential(),
    new CosmosClientOptions().UseTierFenceJson(policy));

var query = policy.CreateCosmosQuery<StationReading>(tier, where: "c.stationId = @stationId", orderBy: "c.observedAt DESC")
    .WithParameter("@stationId", stationId);

CosmosPage<StationReading> page = await container.ReadPageAsync<StationReading>(query, cursor, pageSize: 20, new PartitionKey(stationId));
```

The query selects only the fields the tier can see and, for a delayed tier, only released items. The [Cosmos DB recipes](https://github.com/gelinard/TierFence/blob/main/docs/cosmos-recipes.md) cover the details, along with ETags, partition keys and other Cosmos DB practices.

## Try the sample

[`samples/WeatherStations.Functions`](https://github.com/gelinard/TierFence/tree/main/samples/WeatherStations.Functions) is an Azure Functions app on Cosmos DB with four tiers, a delay, paging and writes with ETags.

**You need:** the [.NET 10 SDK](https://dotnet.microsoft.com/download), Docker and [Azure Functions Core Tools v4](https://learn.microsoft.com/azure/azure-functions/functions-run-local).

```bash
git clone https://github.com/gelinard/TierFence
cd TierFence
dotnet test            # every test; the Cosmos DB tests start their own emulator in Docker
```

Start the Cosmos DB emulator in one terminal:

```bash
docker run --rm -p 8081:8081 -p 8080:8080 mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-latest
```

Run the app in another:

```bash
cd samples/WeatherStations.Functions
dotnet run
```

Then open `WeatherStations.http` and send the requests from top to bottom. You'll see each tier get its own fields, guests wait an hour for new readings, and the withheld header.

**Try breaking it:** remove `[Gate("wind")]` from `WindGust` in `StationReading.cs` and build.

## Project structure

```text
TierFence/
├─ src/
│  ├─ TierFence/                          attributes, policy, serializer contract, catalog
│  ├─ TierFence.Analyzers/                TF0001, shipped inside the TierFence package
│  ├─ TierFence.Analyzers.CodeFixes/      the "Add [Gate("")]" quick fix
│  ├─ TierFence.AspNetCore/               minimal APIs, MVC, Azure Functions
│  └─ TierFence.Cosmos/                   Cosmos DB queries and paging
├─ tests/                                 one test project per package
├─ samples/WeatherStations.Functions/     Azure Functions and Cosmos DB, with its own tests
└─ docs/                                  TF0001, Cosmos DB recipes, design decisions
```

## When not to use it

- **Every caller sees the same fields.** `[JsonIgnore]` and a plain DTO are enough.
- **You already serve GraphQL.** Use your GraphQL server's field authorization.
- **Access depends on the record, not the plan,** like "users see their own email but nobody else's". That's resource-based authorization. TierFence decides by tier only.
- **Plans must change without a deploy.** TierFence keeps tiers and features in code on purpose, so every change goes through review.
- **You're not on .NET 10 yet.**

## FAQ

<details>
<summary><b>Why leave hidden fields out instead of sending null?</b></summary>

A hidden `false` would look exactly like a real `false`, and a hidden `0` like a real `0`. Leaving the field out is honest: the caller simply doesn't get it. See [ADR 0001](https://github.com/gelinard/TierFence/blob/main/docs/adr/0001-omit-not-null.md).
</details>

<details>
<summary><b>Isn't an attribute on every property a lot of noise?</b></summary>

It's one word per property, and it's the point. Leaks come from the field nobody thought about. With TierFence, somebody has to decide for every field, and the decision sits right next to it.
</details>

<details>
<summary><b>How does a UI know what's locked?</b></summary>

Each fenced response carries a `TierFence-Withheld` header, such as `humidity, wind`. For a pricing page, use the catalog: it lists every tier's features and fields.
</details>

<details>
<summary><b>Can I read requests with the tier options?</b></summary>

No. Tier options are for writing responses and refuse to read fenced types. Read requests with your own options and separate input types, so a caller can't set fields they can't see.
</details>

<details>
<summary><b>Does it slow responses down?</b></summary>

TierFence builds one set of serializer options per tier at startup, and System.Text.Json caches their contracts. A response is serialized into a buffer before it's sent, so a delay problem can still become a clean 404 or 500.
</details>

<details>
<summary><b>Is it ready for production?</b></summary>

It's a 0.x preview, so the API can still change between releases. Every rule has a test that fails when the rule breaks, and the Cosmos DB tests run against the emulator in CI.
</details>

## Roadmap

These are ideas, not promises. Is your use case missing? [Open an issue](https://github.com/gelinard/TierFence/issues).

- **EF Core:** select only the tier's columns, like `TierFence.Cosmos` does for Cosmos DB.
- **OpenAPI:** one schema per tier, generated from the catalog.
- **A pricing page example** built from the catalog.

## Built on

- [System.Text.Json contract customization](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/custom-contracts)
- [Roslyn analyzers](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/overview)
- [OWASP API Security Top 10](https://owasp.org/API-Security/editions/2023/en/0x11-t10/)

## Contributing

Issues, questions and pull requests are welcome. See [CONTRIBUTING.md](https://github.com/gelinard/TierFence/blob/main/CONTRIBUTING.md) to build, test and propose a change. Please report security problems privately, as described in [SECURITY.md](https://github.com/gelinard/TierFence/blob/main/SECURITY.md).

If TierFence keeps a field from leaking in your API, a star helps other teams find it.

## License

[MIT](https://github.com/gelinard/TierFence/blob/main/LICENSE)
