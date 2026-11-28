# Changelog

Notable changes per release. Versions follow [Semantic Versioning](https://semver.org); while the version is 0.x, any release may change the API.

## [Unreleased]

## [0.1.0-preview.1] - 2026-11-28

First preview.

### Added

- `[TierFenced]`, `[Gate]`, `[Public]` and `[DelayAnchor]` attributes.
- `TierPolicy.Create` to declare tiers, features, delays and fenced types, with optional base JSON options and `TimeProvider`.
- Startup validation that reports every problem at once: unannotated properties (properties JSON never writes, such as `[JsonIgnore]` ones, need no attribute), undeclared or unused features, values TierFence can't see inside, unfenced types behind public properties, and TierFence attributes on types that aren't `[TierFenced]`.
- Per-tier `JsonSerializerOptions` that leave hidden properties out, refuse to deserialize fenced types and refuse to write items that aren't released yet (`UnreleasedItemException`).
- Analyzer TF0001, included in the `TierFence` package: a build error for a property of a `[TierFenced]` type with neither `[Gate]` nor `[Public]`, or a `[Gate]` without a feature name. Its code fix adds `[Gate("")]`; no fix adds `[Public]`.
- `ExportCatalogJson` and `Fingerprint` to snapshot and identify the entitlement setup.
- `GetCutoff`, `IsReleased`, `IsItemReleased`, `GetVisiblePaths` and `GetWithheldFeatures` (which looks through wrappers and collections).
- `ITierResolver` and `TierResolution` to find a caller's tier.
- `TierFenceGuard.Protect` to make any serializer options refuse fenced types.
- New package `TierFence.AspNetCore`:
  - `AddTierFence`, which builds the policy at startup and protects the app's minimal API and MVC JSON options.
  - `TierFenceResults.Ok`, usable in minimal APIs, MVC and Azure Functions, and `WithTierFence()` for endpoint groups.
  - `HttpContext.GetTierAsync()`, resolved once per request.
  - Delay check before writing: 404 for an unreleased item, 500 and an error log when one is inside a larger response.
  - `TierFence-Withheld` response header.
  - `tierfence.resolutions` metric, a warning for signed-in callers without a tier record, a startup check for an `ITierResolver` and a startup log of the policy fingerprint.
- `TierPolicy.StorageJsonOptions`: the policy's JSON settings without any tier, for storing whole documents.
- New package `TierFence.Cosmos`:
  - `CreateCosmosQuery<T>`, which selects only the fields a tier can see and, for a delayed tier, only released items.
  - `UseTierFenceJson`, which makes the Cosmos client use the policy's JSON settings and store dates as fixed-width UTC.
  - `ReadPageAsync` and `CosmosPage<T>` for cursor paging.
- Sample: an Azure Functions app with Cosmos DB (`samples/WeatherStations.Functions`), with tests that run on the Cosmos DB emulator.

[Unreleased]: https://github.com/gelinard/TierFence/compare/v0.1.0-preview.1...HEAD
[0.1.0-preview.1]: https://github.com/gelinard/TierFence/releases/tag/v0.1.0-preview.1
