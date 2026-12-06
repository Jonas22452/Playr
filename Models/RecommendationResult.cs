namespace Playr.Models;

public sealed record Recommendation(Game Game, double? Similarity, IReadOnlyList<string> MatchingFeatures);

public sealed record RecommendationResult(bool IsPersonalized, IReadOnlyList<Recommendation> Games);
