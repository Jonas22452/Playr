using Playr.Models;

namespace Playr.Services;

// User-independent weighted vectors are built once from the repository's loaded games.
public sealed class GameFeatureIndex
{
    private readonly record struct FeatureValue(int Id, double Value);
    private sealed record IndexedGame(Game Game, FeatureValue[] Features, double Norm);
    private readonly record struct ScoredGame(IndexedGame Indexed, double Similarity);

    private readonly IndexedGame[] _games;
    private readonly Dictionary<int, IndexedGame> _byAppId;
    private readonly Dictionary<string, int> _featureIds = new(StringComparer.Ordinal);
    private readonly List<string> _featureNames = new();

    public GameFeatureIndex(IEnumerable<Game> games)
    {
        _games = games
            .DistinctBy(game => game.AppId)
            .Select(game =>
            {
                var features = BuildVector(game);
                return new IndexedGame(game, features,
                    Math.Sqrt(features.Sum(feature => feature.Value * feature.Value)));
            })
            .ToArray();
        _byAppId = _games.ToDictionary(game => game.Game.AppId);
    }

    public static IReadOnlyCollection<string> ExtractFeatures(Game game) =>
        SplitFeatures(game.Tags, "tag:")
            .Concat(SplitFeatures(game.Genres, "genre:"))
            .Concat(SplitFeatures(game.Categories, "category:"))
            .ToArray();

    private static string[] SplitFeatures(string? values, string prefix)
    {
        if (string.IsNullOrWhiteSpace(values))
        {
            return Array.Empty<string>();
        }

        return values.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim().ToLowerInvariant())
            .Where(value => value.Length > 0 &&
                value is not "null" and not "n/a" and not "none" and not "nan" and not "[]" and not "-")
            .Distinct(StringComparer.Ordinal)
            .Select(value => prefix + value)
            .ToArray();
    }

    private FeatureValue[] BuildVector(Game game)
    {
        var features = new List<FeatureValue>();
        AddGroup(features, SplitFeatures(game.Tags, "tag:"), FeatureWeights.Tags,
            FeatureWeights.Tag, FeatureWeights.DefaultTag);
        AddGroup(features, SplitFeatures(game.Genres, "genre:"), FeatureWeights.Genres,
            FeatureWeights.Genre, FeatureWeights.DefaultGenre);
        AddGroup(features, SplitFeatures(game.Categories, "category:"), FeatureWeights.Categories,
            FeatureWeights.Category, FeatureWeights.DefaultCategory);
        return features.ToArray();
    }

    private void AddGroup(List<FeatureValue> vector, string[] features, double groupWeight,
        IReadOnlyDictionary<string, double> localWeights, double defaultWeight)
    {
        if (features.Length == 0)
        {
            return;
        }

        var activeFeatures = features
            .Select(feature => (Feature: feature,
                Weight: localWeights.GetValueOrDefault(feature[(feature.IndexOf(':') + 1)..], defaultWeight)))
            .Where(item => item.Weight > 0)
            .ToArray();
        if (activeFeatures.Length == 0)
        {
            return;
        }

        // Divide by sqrt(feature count): many tags cannot dominate just by being numerous.
        // Sqrt(group weight) gives the group its intended share of squared vector length.
        // The local feature weight is applied here once; the profile averages these values.
        var scale = Math.Sqrt(groupWeight / activeFeatures.Length);
        foreach (var (feature, weight) in activeFeatures)
        {
            if (!_featureIds.TryGetValue(feature, out var id))
            {
                id = _featureNames.Count;
                _featureIds.Add(feature, id);
                _featureNames.Add(feature);
            }

            vector.Add(new FeatureValue(id, weight * scale));
        }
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

        // The user profile is the mean of bookmarked weighted game vectors.
        // Missing metadata contributes zero coordinates but still counts as a bookmark.
        // Feature IDs form one fixed coordinate space; an array avoids a dictionary lookup
        // for every feature of every candidate during a recommendation request.
        var profile = new double[_featureNames.Count];
        var hasFeatures = false;
        foreach (var game in savedGames)
        {
            foreach (var feature in game!.Features)
            {
                profile[feature.Id] += feature.Value;
                hasFeatures = true;
            }
        }

        if (!hasFeatures)
        {
            var fallback = getBaselineGames()
                .Where(game => !savedIds.Contains(game.AppId))
                .DistinctBy(game => game.AppId)
                .Take(count)
                .Select(game => new Recommendation(game, null, Array.Empty<string>()))
                .ToArray();
            return new RecommendationResult(false, fallback);
        }

        var squaredNorm = 0.0;
        for (var id = 0; id < profile.Length; id++)
        {
            profile[id] /= savedGames.Length;
            squaredNorm += profile[id] * profile[id];
        }

        // A vector norm is the square root of the sum of squared coordinates.
        var profileNorm = Math.Sqrt(squaredNorm);
        // Keep only the best N while scanning; sorting the whole Steam dataset is unnecessary.
        var top = new PriorityQueue<ScoredGame, (double Score, long Reviews, long NegativeAppId)>();
        foreach (var game in _games)
        {
            if (savedIds.Contains(game.Game.AppId) || count == 0)
            {
                continue;
            }

            var score = Score(game, profile, profileNorm);
            var priority = (score, (long)game.Game.Positive + game.Game.Negative, -(long)game.Game.AppId);
            if (top.Count < count)
            {
                top.Enqueue(new ScoredGame(game, score), priority);
            }
            else if (top.TryPeek(out _, out var worst) && priority.CompareTo(worst) > 0)
            {
                top.Dequeue();
                top.Enqueue(new ScoredGame(game, score), priority);
            }
        }

        var ranked = top.UnorderedItems
            .Select(item => item.Element)
            .OrderByDescending(result => result.Similarity)
            .ThenByDescending(result => (long)result.Indexed.Game.Positive + result.Indexed.Game.Negative)
            .ThenBy(result => result.Indexed.Game.AppId)
            .Select(result => new Recommendation(result.Indexed.Game, result.Similarity,
                GetMatches(result.Indexed, profile)))
            .ToArray();

        return new RecommendationResult(true, ranked);
    }

    private static double Score(IndexedGame game, double[] profile,
        double profileNorm)
    {
        if (profileNorm == 0 || game.Norm == 0)
        {
            return 0;
        }

        // Dot product sums matching coordinate products; cosine divides by both norms.
        var dot = 0.0;
        foreach (var feature in game.Features)
        {
            dot += feature.Value * profile[feature.Id];
        }
        return Math.Clamp(dot / (profileNorm * game.Norm), 0, 1);
    }

    private string[] GetMatches(IndexedGame game, double[] profile) =>
        game.Features
            .Select(feature => (feature.Id,
                Contribution: feature.Value * profile[feature.Id]))
            .Where(match => match.Contribution > 0)
            .OrderByDescending(match => match.Contribution)
            .ThenBy(match => _featureNames[match.Id], StringComparer.Ordinal)
            .Select(match => _featureNames[match.Id])
            .ToArray();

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
