using OSLT.Core.Models;

namespace OSLT.Core.Services;

/// <summary>
/// Matches live aircraft states to installed MSFS AI model container titles.
/// </summary>
public sealed class ModelMatcher
{
    private readonly IReadOnlyList<InstalledModel> _models;
    private readonly string _fallbackTitle;

    public ModelMatcher(IEnumerable<InstalledModel> models, string fallbackTitle = "Asobo_Generic_Airliner_TwinEngines")
    {
        _models = models.ToList();
        _fallbackTitle = fallbackTitle;
    }

    public string Match(AircraftState aircraft) => Match(aircraft.AircraftType, aircraft.AirlineIcao);

    public string Match(string? icaoType, string? airlineIcao)
    {
        if (!string.IsNullOrWhiteSpace(icaoType))
        {
            if (!string.IsNullOrWhiteSpace(airlineIcao))
            {
                var exact = _models.FirstOrDefault(m =>
                    string.Equals(m.IcaoType, icaoType, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(m.AirlineIcao, airlineIcao, StringComparison.OrdinalIgnoreCase));

                if (exact is not null)
                    return exact.Title;
            }

            var typeMatch = _models.FirstOrDefault(m =>
                string.Equals(m.IcaoType, icaoType, StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(m.AirlineIcao))
                ?? _models.FirstOrDefault(m =>
                    string.Equals(m.IcaoType, icaoType, StringComparison.OrdinalIgnoreCase));

            if (typeMatch is not null)
                return typeMatch.Title;
        }

        return _fallbackTitle;
    }
}
