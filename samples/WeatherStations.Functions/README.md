# Weather stations sample

An Azure Functions app (isolated worker, .NET 10) that serves weather station readings from Azure Cosmos DB, with TierFence deciding who sees what.

| Tier | Sees | New readings |
|---|---|---|
| `guest` (anonymous) | station, time, conditions, temperature | an hour late |
| `free` | + humidity | an hour late |
| `standard` | + wind speed, gust and direction | right away |
| `premium` | + raw sensor data | right away |

## Run it

You need the .NET 10 SDK, Azure Functions Core Tools 4 and Docker.

1. Start the Cosmos DB emulator:

   ```
   docker run --rm -p 8081:8081 -p 8080:8080 mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-latest
   ```

2. In this folder, run `dotnet run` (or `func start`).
3. Open [WeatherStations.http](WeatherStations.http) and send the requests from top to bottom.

`local.settings.json` points the app at the emulator and creates the database and container at startup. The host reports `AzureWebJobsStorage` as unhealthy because no storage is set; HTTP functions don't need it.

## Where to look

- [StationReading.cs](StationReading.cs): every property says who can see it.
- [WeatherStationsServices.cs](WeatherStationsServices.cs): tiers, features and the delay.
- [ReadingStore.cs](ReadingStore.cs): `CreateCosmosQuery` loads only what the caller's tier sees, and only released readings. `ReadPageAsync` returns one page and a cursor.
- [ReadingFunctions.cs](ReadingFunctions.cs): `TierFenceResults.Ok` writes the response for the caller's tier. Writes use `ReadingInput` and ETags.
- [SubscriptionTierResolver.cs](SubscriptionTierResolver.cs): finds the caller's tier.
- [Tests](../WeatherStations.Functions.Tests): `entitlements.approved.json` is the committed entitlement snapshot, and `ReadingApiTests` checks every tier's responses against it on the emulator.

The [Cosmos DB recipes](https://github.com/gelinard/TierFence/blob/main/docs/cosmos-recipes.md) explain the Cosmos DB choices.

## Try breaking it

Remove `[Gate("wind")]` from `WindGust` in `StationReading.cs` and build. The build fails:

```
StationReading.cs(16,20): error TF0001: StationReading.WindGust: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it.
```

The app checks the same rule when it starts, so even with TF0001 turned off it refuses to run:

```
TierFence.TierFenceConfigurationException: TierFence configuration is invalid (1 problem):
  1. StationReading.WindGust: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it.
```

Return a reading with `Results.Ok(reading)` instead of `TierFenceResults.Ok(reading)`, and the request fails with a 500 instead of sending every field.

## Before you deploy it

- **Authentication.** `DemoAuthentication` trusts any `Authorization: Demo <user>` header and is only added in Development. In Azure every caller is a guest until you add real authentication, such as App Service authentication.
- **Subscriptions.** Replace `DemoSubscriptions` with a lookup in your own data.
- **Cosmos DB.** Set `Cosmos__Endpoint` and give the app's managed identity the "Cosmos DB Built-in Data Contributor" role. Create the `weather` database and the `readings` container (partition key `/stationId`) with infrastructure as code, and leave `Cosmos__Provision` off.
- **Writes** need a function key in Azure. Give one to each station.
