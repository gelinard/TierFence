# Azure Cosmos DB recipes

How the [weather stations sample](https://github.com/gelinard/TierFence/tree/main/samples/WeatherStations.Functions) uses Cosmos DB, and why. Each section is a common mistake and its fix. The ones marked **TierFence.Cosmos** use the package; the rest is plain Cosmos DB SDK code.

| Mistake | Fix |
|---|---|
| The query loads restricted fields and the app masks them afterwards | [Load only what the tier sees](#load-only-what-the-tier-sees) (TierFence.Cosmos) |
| Dates stored in a format that doesn't sort as text | [Store dates as fixed-width UTC](#store-dates-as-fixed-width-utc) (TierFence.Cosmos) |
| Every page drained into one list | [Page with a cursor and a maximum page size](#page-with-a-cursor) (TierFence.Cosmos) |
| Database and container created on every request | [Create them once](#create-the-database-and-container-once) |
| Partition key path repeated at every call site | [Keep container and partition key in one place](#keep-container-and-partition-key-in-one-place) |
| One partition key value for everything | [Partition on something with many values](#partition-on-something-with-many-values) |
| Replace without an ETag, so concurrent edits are lost | [Use ETags](#use-etags) |
| Account keys in configuration | [Sign in with Microsoft Entra ID](#sign-in-with-microsoft-entra-id) |
| No idea what a request costs | [Watch the request charge](#watch-the-request-charge) |

## Load only what the tier sees

`CreateCosmosQuery` writes the tier's rules into the query, so hidden data never leaves the database:

```csharp
var query = policy.CreateCosmosQuery<StationReading>(tier,
        where: "c.stationId = @stationId",
        orderBy: "c.observedAt DESC")
    .WithParameter("@stationId", stationId);
```

For a `free` caller this becomes:

```sql
SELECT VALUE {"id": c["id"], "stationId": c["stationId"], "observedAt": c["observedAt"],
              "conditions": c["conditions"], "temperatureC": c["temperatureC"], "humidity": c["humidity"]}
FROM c
WHERE c["observedAt"] <= @tierFenceCutoff AND (c.stationId = @stationId)
ORDER BY c.observedAt DESC
```

- The `SELECT` lists the top-level properties the tier can see and the delay anchor, which the serializer needs to check the item is released. Nested objects come back whole and are trimmed when the response is written.
- The `WHERE` holds back items that aren't released to a delayed tier. Items without an anchor never match, so they stay hidden.
- The cutoff comes first and your condition is wrapped in parentheses, so an `OR` in it can't get around the cutoff.
- The response is still written with the tier's serializer options, which check everything again. A query that gets this wrong gives a 500 error, not a leak.

It works when the stored document has the shape of the fenced type. A gated property that is `required` (or a required constructor parameter) can't be read back from a document that leaves it out, so `CreateCosmosQuery` refuses such types.

A point read (`ReadItemAsync`) loads the whole document. That's fine for single items: it is the cheapest read, and `TierFenceResults.Ok` leaves out hidden fields and returns 404 for an item that isn't released yet.

## Store dates as fixed-width UTC

Cosmos DB compares dates as strings. System.Text.Json writes `2026-03-14T10:30:00+02:00` and drops trailing zeros from fractions, and such strings don't sort in time order. `UseTierFenceJson` stores every `DateTimeOffset` as `2026-03-14T08:30:00.0000000Z` and sends the cutoff in the same format:

```csharp
var options = new CosmosClientOptions().UseTierFenceJson(policy);
```

It also switches the client to System.Text.Json with the policy's JSON settings, so stored names match the names in the query. Documents written before you made this change keep their old format; rewrite them, or the delay filter can treat them wrongly.

## Page with a cursor

Reading every page into a list costs RUs and memory in proportion to the whole result. Read one page and hand the client a cursor:

```csharp
var page = await container.ReadPageAsync<StationReading>(query, cursor, pageSize, new PartitionKey(stationId));
// page.Items, page.NextCursor (null on the last page)
```

- Check the caller's page size against your own maximum (the sample allows 1 to 100).
- The cursor is the Cosmos continuation token, made URL-safe. A cursor Cosmos rejects becomes an `ArgumentException`; return 400.
- A tampered cursor can't reveal anything: the tier's filter runs again on every page.
- The Linux emulator ignores the page size for queries with `ORDER BY` and returns everything at once (seen with `vnext-latest` in November 2026). Azure Cosmos DB pages normally.

## Create the database and container once

Creating them on every request costs a round trip each time and fails without control-plane permissions. Create them with infrastructure as code. For local runs, the sample creates them once at startup when `Cosmos:Provision` is true (`CosmosProvisioning` in [Cosmos.cs](https://github.com/gelinard/TierFence/blob/main/samples/WeatherStations.Functions/Cosmos.cs)).

## Keep container and partition key in one place

When every call site passes a container name and a partition key, one of them eventually gets it wrong. In the sample, `ReadingStore` is the only class that knows readings live in `readings` and are partitioned by `stationId`; everything else calls its methods.

## Partition on something with many values

A partition key with one value (say, the document type) puts everything in one logical partition, which caps its size and throughput. Readings are partitioned on `/stationId`: queries for one station stay in one partition, and load spreads across stations. If one key isn't enough, for example per tenant and then per station, use a hierarchical partition key:

```csharp
new ContainerProperties("readings", partitionKeyPaths: ["/tenantId", "/stationId"]);
var key = new PartitionKeyBuilder().Add(tenantId).Add(stationId).Build();
```

## Use ETags

Two writers who read, change and replace the same item lose one of the edits. Replace only when the item still has the ETag you read:

```csharp
await container.ReplaceItemAsync(reading, reading.Id, key, new ItemRequestOptions { IfMatchEtag = etag });
```

The sample maps the outcomes to HTTP: a duplicate id on create is 409, a stale ETag is 412, and a replace without `If-Match` is 428.

Don't send ETags with tiered reads. An ETag changes whenever any field changes, including fields the caller can't see, so a guest could watch it to tell when hidden data changes. The sample returns ETags only to writers, from create and replace.

## Sign in with Microsoft Entra ID

Account keys give full access and have to be rotated. In Azure, the sample signs in with the app's managed identity:

```csharp
new CosmosClient(endpoint, new DefaultAzureCredential(), options);
```

Give the identity the "Cosmos DB Built-in Data Contributor" role on the account. The emulator's connection string, whose key is public, is used only locally (`Cosmos:EmulatorConnectionString`). Create one `CosmosClient` for the app and reuse it.

## Watch the request charge

Every response has a `RequestCharge`. To see it per operation in your traces, collect the SDK's OpenTelemetry spans:

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource("Azure.Cosmos.Operation"));
```

The emulator doesn't report real charges, so check costs against Azure Cosmos DB.
