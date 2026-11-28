# Contributing

Issues and small pull requests are welcome. For a larger change, open an issue first so we can agree on the approach before you spend time on it.

## Build and test

You need the .NET 10 SDK.

```
dotnet build
dotnet test
```

The tests run on Microsoft.Testing.Platform, which `global.json` selects.

The Cosmos DB tests, in `tests/TierFence.Cosmos.Tests` and the sample's test project, start the Cosmos DB emulator in Docker. Without Docker they are skipped. Set `TIERFENCE_EMULATOR=require` to make a missing Docker an error, or `TIERFENCE_EMULATOR=skip` to skip them without trying.

## Guidelines

- Every rule TierFence enforces has a test that fails when the rule is broken. Changes to a rule come with such a test.
- Public APIs need XML docs. The build treats warnings as errors.
- The TF0001 analyzer and the startup check enforce the same rule. If you change which properties one of them checks, change the other as well; `AgreementTests` compares the two.
- If a change alters the catalog, `CatalogTests` fails and writes a `*.received.json` file next to the approved one. Check the difference, and if it's intended, copy it over the `*.approved.json` file.
- The core `TierFence` package has no dependencies outside .NET itself. Please keep it that way.
