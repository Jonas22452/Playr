using Playr.Models;

namespace Playr.Services;

public sealed class PersonalizedRecommender
{
    private readonly GameFeatureIndex _features;
    private readonly BasicRecommender _baseline;
    private readonly BookmarkService _bookmarks;

    public PersonalizedRecommender(
        GameFeatureIndex features,
        BasicRecommender baseline,
        BookmarkService bookmarks)
    {
        _features = features;
        _baseline = baseline;
        _bookmarks = bookmarks;
    }

    // Read bookmarks for every call so add/remove actions immediately change the profile.
    public RecommendationResult GetRecommendations(int count = 50) =>
        _features.Recommend(_bookmarks.GetBookmarkedAppIds(), () => _baseline.GetMostPopular(), count);
}
