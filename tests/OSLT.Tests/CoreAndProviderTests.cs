using System.Text;
using OSLT.Core.Models;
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
}
