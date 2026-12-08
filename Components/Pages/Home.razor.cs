
using Playr.Models;

namespace Playr.Components.Pages;

public partial class Home
{
    // Time between automatic featured game transitions.
    private const int CarouselIntervalSeconds = 7;

    private List<Game> games = new();
    private RecommendationResult? recommendations;
    private Dictionary<int, Recommendation> recommendationsByAppId = new();
    private Game? selectedGame;
    private Game? featuredGame;
    private Game? previousFeaturedGame;

    private string searchText = string.Empty;
    private string sortBy = "recommended";
    private bool homeMenuOpen = true;
    private bool bookmarksLoaded;
    private int featuredIndex;
    private CancellationTokenSource? carouselCancellation;

    protected override void OnInitialized()
    {
        // Load the baseline recommendations and randomly select the first
        // featured game so the carousel doesn't always start with the same title.
        games = Recommender.GetMostPopular();

        if (games.Count == 0)
        {
            return;
        }

        featuredIndex = Random.Shared.Next(games.Count);
        featuredGame = games[featuredIndex];
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Start the carousel only once, after the initial interactive render.
        // A cancellation token allows us to stop the timer when leaving the page.
        if (firstRender && games.Count > 1)
        {
            carouselCancellation = new CancellationTokenSource();
            _ = RunCarouselAsync(carouselCancellation.Token);
        }

        if (firstRender)
        {
            await Bookmarks.LoadAsync();
            bookmarksLoaded = true;
            RefreshRecommendations();
        }
    }

    private void RefreshRecommendations()
    {
        recommendations = Personalized.GetRecommendations(10);
        recommendationsByAppId = recommendations.Games
            .ToDictionary(recommendation => recommendation.Game.AppId);
        StateHasChanged();
    }

    private async Task RunCarouselAsync(CancellationToken cancellationToken)
    {
        try
        {
            // PeriodicTimer avoids blocking the UI thread while waiting
            // between automatic carousel transitions.
            using var timer = new PeriodicTimer(
                TimeSpan.FromSeconds(CarouselIntervalSeconds));

            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                // Blazor component state must be updated through its
                // synchronization context when called from a background timer.
                await InvokeAsync(() =>
                    ChangeFeatured((featuredIndex + 1) % games.Count));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancellation is expected when the user navigates away.
        }
    }

    private void ToggleHomeMenu() => homeMenuOpen = !homeMenuOpen;

    private void PreviousFeatured() =>
        ChangeFeatured((featuredIndex - 1 + games.Count) % games.Count);

    private void NextFeatured() =>
        ChangeFeatured((featuredIndex + 1) % games.Count);

    private void ChangeFeatured(int index)
    {
        // Ignore invalid indexes and avoid unnecessary rerenders
        // when the requested game is already featured.
        if (index == featuredIndex || index < 0 || index >= games.Count)
        {
            return;
        }

        // Keep the previous game available for the fade-out animation.
        previousFeaturedGame = featuredGame;
        featuredIndex = index;
        featuredGame = games[index];
        StateHasChanged();
    }

    private bool IsShowingRecommendations =>
        sortBy == "recommended" && string.IsNullOrWhiteSpace(searchText);

    private bool IsShowingPersonalized =>
        IsShowingRecommendations && recommendations?.IsPersonalized == true;

    private List<Game> filteredGames
    {
        get
        {
            // Empty search shows recommendations; typed text searches every game.
            bool isSearching = !string.IsNullOrWhiteSpace(searchText);
            if (!isSearching && IsShowingRecommendations)
            {
                if (!bookmarksLoaded || recommendations is null)
                {
                    return new List<Game>();
                }

                return recommendations.Games
                    .Where(recommendation => !recommendations.IsPersonalized || recommendation.Similarity > 0)
                    .Select(recommendation => recommendation.Game)
                    .ToList();
            }

            IEnumerable<Game> result = isSearching
                ? Recommender.SearchGames(searchText.Trim())
                : games.Where(game => game.AppId != featuredGame?.AppId);

            // Keep sorting separate from filtering so users can change
            // the display order without changing which games are available.
            result = sortBy switch
            {
                "rated" => result.OrderByDescending(GetRating),
                "name" => result.OrderBy(game => game.Name),
                "recommended" => result.OrderByDescending(game => game.Positive + game.Negative),
                _ => result.OrderByDescending(game => game.Positive + game.Negative)
            };

            // Keep the page responsive even when a short query matches many games.
            return result.Take(50).ToList();
        }
    }

    private Recommendation? GetRecommendation(Game game) =>
        recommendationsByAppId.GetValueOrDefault(game.AppId);

    private static string GetMatchExplanation(Recommendation recommendation)
    {
        var features = recommendation.MatchingFeatures
            // Meaningful tags and genres explain the match before technical categories.
            .OrderBy(feature => feature.StartsWith("category:", StringComparison.Ordinal) ? 1 : 0)
            .Select(feature => feature[(feature.IndexOf(':') + 1)..])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .Select(feature => feature.Equals("rpg", StringComparison.OrdinalIgnoreCase)
                ? "RPG"
                : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(feature))
            .ToArray();

        return features.Length switch
        {
            0 => "Matches your saved games' genres or tags.",
            1 => $"Matches your interest in {features[0]}.",
            2 => $"Matches your interest in {features[0]} and {features[1]}.",
            _ => $"Matches your interest in {string.Join(", ", features[..^1])}, and {features[^1]}."
        };
    }

    private void OpenGame(Game game)
    {
        selectedGame = game;
    }

    private void CloseGame()
    {
        selectedGame = null;
    }

    private static int GetRating(Game game)
    {
        // Calculate the percentage of positive reviews.
        // Return zero when no reviews exist to avoid division by zero.
        int total = game.Positive + game.Negative;
        return total == 0 ? 0 : (int)Math.Round((double)game.Positive / total * 100);
    }

    private static string FormatReviews(int reviews)
    {
        // Shorten large review counts to keep the UI compact.
        // For example: 12500 -> 12.5K and 1500000 -> 1.5M.
        if (reviews >= 1_000_000)
        {
            return $"{reviews / 1_000_000.0:0.0}M";
        }

        if (reviews >= 1_000)
        {
            return $"{reviews / 1_000.0:0.#}K";
        }

        return reviews.ToString();
    }

    private static IEnumerable<string> SplitValues(string? values)
    {
        // Steam dataset fields may contain multiple values separated
        // by commas or semicolons. Split them for individual UI badges.
        if (string.IsNullOrWhiteSpace(values))
        {
            return Array.Empty<string>();
        }

        return values.Split(
                new[] { ',', ';' },
                StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim());
    }

    private static string FirstGenre(string? genres) =>
        SplitValues(genres).FirstOrDefault() ?? "Game";

    public ValueTask DisposeAsync()
    {
        // Stop the background carousel when Blazor disposes this component.
        // This prevents the timer from continuing after navigation.
        carouselCancellation?.Cancel();
        carouselCancellation?.Dispose();
        return ValueTask.CompletedTask;
    }
}
