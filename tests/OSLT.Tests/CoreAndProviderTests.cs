using System.Text;
using OSLT.Core.Models;
using OSLT.Core.Services;
using OSLT.Providers;
using Xunit;

namespace OSLT.Tests;

public class CoreAndProviderTests
{
    [Fact]
    public void BoundingBox_FromCenterAndRadiusNm_ComputesExpectedBounds()
    {
        var box = BoundingBox.FromCenterAndRadiusNm(51.4700, -0.4543, 60.0);

        Assert.InRange(box.MinLatitude, 50.46, 50.48);
        Assert.InRange(box.MaxLatitude, 52.46, 52.48);
        Assert.True(box.MinLongitude < -0.4543);
        Assert.True(box.MaxLongitude > -0.4543);
    }

    [Fact]
    public async Task OpenSkyProvider_ParseStatesAsync_ParsesValidStateVector()
    {
        const string json = """
        {
          "time": 1700000000,
          "states": [
            ["4ca123", "BAW123  ", "United Kingdom", 1700000000, 1700000000, -0.4543, 51.4700, 10000.0, false, 230.0, 270.0, 5.0]
          ]
        }
        """;

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var aircraft = await OpenSkyProvider.ParseStatesAsync(stream);

        Assert.Single(aircraft);
        Assert.Equal("4ca123", aircraft[0].Icao24);
        Assert.Equal("BAW123", aircraft[0].Callsign);
        Assert.Equal(51.4700, aircraft[0].Latitude, 4);
        Assert.Equal(-0.4543, aircraft[0].Longitude, 4);
        Assert.False(aircraft[0].OnGround);
        Assert.True(aircraft[0].AltitudeFeet > 32000);
    }

    [Fact]
    public void AircraftCfgScanner_Parse_ExtractsTypeTitleAndAirline()
    {
        const string cfg = """
        [GENERAL]
        icao_type_designator = "A320"

        [FLTSIM.0]
        title="FSLTL_FAIB_A320_BAW" ; British Airways
        icao_airline="BAW"

        [FLTSIM.1]
        title="FSLTL_FAIB_A320_ZZZ"
        """;

        using var reader = new StringReader(cfg);
        var models = AircraftCfgScanner.Parse(reader);

        Assert.Equal(2, models.Count);
        Assert.Equal("FSLTL_FAIB_A320_BAW", models[0].Title);
        Assert.Equal("A320", models[0].IcaoType);
        Assert.Equal("BAW", models[0].AirlineIcao);
        Assert.Null(models[1].AirlineIcao);
    }

    [Fact]
    public void ModelMatcher_Match_FollowsExactTypeFallbackChain()
    {
        var models = new[]
        {
            new InstalledModel("FSLTL_A320_Generic", "A320", null),
            new InstalledModel("FSLTL_A320_BAW", "A320", "BAW"),
            new InstalledModel("FSLTL_B738_DAL", "B738", "DAL")
        };

        var matcher = new ModelMatcher(models, "Default_Fallback");

        Assert.Equal("FSLTL_A320_BAW", matcher.Match("A320", "BAW"));
        Assert.Equal("FSLTL_A320_Generic", matcher.Match("A320", "AFR"));
        Assert.Equal("FSLTL_B738_DAL", matcher.Match("B738", "UAL"));
        Assert.Equal("FSLTL_A320_Generic", matcher.Match("A388", "UAE"));
    }

    [Fact]
    public async Task AdsbdbRouteEnricher_ParseRouteAsync_ExtractsOriginAndDestination()
    {
        const string json = """
        {
          "response": {
            "flightroute": {
              "origin": { "icao_code": "EGLL" },
              "destination": { "icao_code": "KJFK" }
            }
          }
        }
        """;

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var (origin, destination) = await AdsbdbRouteEnricher.ParseRouteAsync(stream);

        Assert.Equal("EGLL", origin);
        Assert.Equal("KJFK", destination);
    }
}
