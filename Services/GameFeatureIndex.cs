using Playr.Models;

namespace Playr.Services;

// Reusable, user-independent binary feature vectors built once from the loaded repository.
public sealed class GameFeatureIndex
{
    private sealed record IndexedGame(Game Game, string[] Features, double Norm);

    private readonly IndexedGame[] _games;
    private readonly Dictionary<int, IndexedGame> _byAppId;

    public GameFeatureIndex(IEnumerable<Game> games)
    {
        _games = games
            .DistinctBy(game => game.AppId)
            .Select(game =>
            {
                var features = ExtractFeatures(game).ToArray();
                return new IndexedGame(game, features, Math.Sqrt(features.Length));
            })
            .ToArray();
        _byAppId = _games.ToDictionary(game => game.Game.AppId);
    }

    public static IReadOnlyCollection<string> ExtractFeatures(Game game) =>
        SplitFeatures(game.Genres, "genre:")
            .Concat(SplitFeatures(game.Categories, "category:"))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<string> SplitFeatures(string? values, string prefix)
    {
        if (string.IsNullOrWhiteSpace(values))
        {
            return Array.Empty<string>();
        }

        return values.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim().ToLowerInvariant())
            .Where(value => value.Length > 0 &&
                value is not "null" and not "n/a" and not "none" and not "nan" and not "[]" and not "-")
            .Select(value => prefix + value);
    }

    public RecommendationResult Recommend(
        IReadOnlyCollection<int> bookmarkedAppIds,
        Func<IReadOnlyList<Game>> getBaselineGames,
        int count = 50)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        var savedIds = bookmarkedAppIds.ToHashSet();
        var savedGames = savedIds
            .Select(id => _byAppId.GetValueOrDefault(id))
            .Where(game => game is not null)
            .ToArray();

        // The user vector is the mean of all bookmarked binary game vectors.
        // Games without metadata still count in the average, with zeroes in every position.
        var profile = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var game in savedGames)
        {
            foreach (var feature in game!.Features)
            {
                profile[feature] = profile.GetValueOrDefault(feature) + 1;
            }
        }

        if (profile.Count == 0)
        {
            var fallback = getBaselineGames()
                .Where(game => !savedIds.Contains(game.AppId))
                .DistinctBy(game => game.AppId)
                .Take(count)
                .Select(game => new Recommendation(game, null, Array.Empty<string>()))
                .ToArray();
            return new RecommendationResult(false, fallback);
        }

        foreach (var feature in profile.Keys.ToArray())
        {
            profile[feature] /= savedGames.Length;
        }

        // A vector norm is the square root of the sum of squared coordinates.
        var profileNorm = Math.Sqrt(profile.Values.Sum(weight => weight * weight));
        var ranked = _games
            .Where(game => !savedIds.Contains(game.Game.AppId))
            .Select(game =>
            {
                // The dot product sums products at shared feature coordinates.
                var matches = game.Features.Where(profile.ContainsKey).ToArray();
                var dot = matches.Sum(feature => profile[feature]);
                // Cosine similarity divides the dot product by both vector norms.
                var similarity = profileNorm == 0 || game.Norm == 0
                    ? 0
                    : dot / (profileNorm * game.Norm);
                return new Recommendation(game.Game, similarity, matches);
            })
            .OrderByDescending(result => result.Similarity)
            .ThenByDescending(result => (long)result.Game.Positive + result.Game.Negative)
            .ThenBy(result => result.Game.AppId)
            .Take(count)
            .ToArray();

        return new RecommendationResult(true, ranked);
    }

    public static double CosineSimilarity(
        IReadOnlyDictionary<string, double> first,
        IReadOnlyDictionary<string, double> second)
    {
        var firstNorm = Math.Sqrt(first.Values.Sum(value => value * value));
        var secondNorm = Math.Sqrt(second.Values.Sum(value => value * value));
        if (firstNorm == 0 || secondNorm == 0)
        {
            return 0;
        }

        var dot = first.Sum(pair => pair.Value * second.GetValueOrDefault(pair.Key));
        return dot / (firstNorm * secondNorm);
    }
}
