using TierFence;

namespace WeatherStations.Tests;

public class EntitlementsTests
{
    // Any change to who sees what changes this file, so it shows up in code review.
    [Fact]
    public void Entitlements_are_unchanged()
    {
        var approved = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "entitlements.approved.json")).ReplaceLineEndings("\n");

        TierPolicy.Create(WeatherStationsServices.ConfigureTiers).ExportCatalogJson().ShouldBe(approved);
    }
}
