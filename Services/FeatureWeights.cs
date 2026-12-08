namespace Playr.Services;

// Edit these values to tune the model. All local weights are in [0, 1].
public static class FeatureWeights
{
    // Squared vector length is shared 60/30/10 when every feature has weight 1.
    public const double Tags = 0.60;
    public const double Genres = 0.30;
    public const double Categories = 0.10;

    public const double DefaultTag = 1.0;
    public const double DefaultGenre = 0.7;
    public const double DefaultCategory = 0.5;

    public static readonly IReadOnlyDictionary<string, double> Tag =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["free to play"] = 0.1,
            ["indie"] = 0.2,
            ["casual"] = 0.3,
            ["action"] = 0.5,
            ["adventure"] = 0.6,
            ["singleplayer"] = 0.2,
            ["multiplayer"] = 0.2,
            ["pve"] = 0.3,
            ["pvp"] = 0.3
        };

    public static readonly IReadOnlyDictionary<string, double> Genre =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["free to play"] = 0.1,
            ["indie"] = 0.3,
            ["casual"] = 0.4,
            ["action"] = 0.7,
            ["adventure"] = 0.8,
            ["rpg"] = 1.0,
            ["strategy"] = 1.0,
            ["simulation"] = 1.0
        };

    public static readonly IReadOnlyDictionary<string, double> Category =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["steam achievements"] = 0,
            ["steam cloud"] = 0,
            ["steam trading cards"] = 0,
            ["family sharing"] = 0,
            ["full controller support"] = 0.1,
            ["single-player"] = 0.4,
            ["multi-player"] = 0.4,
            ["co-op"] = 0.8,
            ["online co-op"] = 0.8
        };
}
