using Playr.Models;

namespace Playr.Components.Pages;

public partial class Library
{
    private List<Game> savedGames = new();
    private List<(string Name, int Count)> topGenres = new();
    private Game? selectedGame;
    private bool bookmarksLoaded;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            // localStorage is available only after the interactive render.
            await Bookmarks.LoadAsync();
            bookmarksLoaded = true;
            RefreshLibrary();
            StateHasChanged();
        }
    }

    private void RefreshLibrary()
    {
        var savedAppIds = Bookmarks.GetBookmarkedAppIds().ToHashSet();

        // IDs absent from the current dataset are simply ignored.
        savedGames = GameRepository.GetAll()
            .Where(game => savedAppIds.Contains(game.AppId))
            .DistinctBy(game => game.AppId)
            .OrderBy(game => game.Name)
            .ToList();

        topGenres = savedGames
            .SelectMany(game => SplitGenres(game.Genres).Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(genre => genre, StringComparer.OrdinalIgnoreCase)
            .Select(group => (Name: group.First(), Count: group.Count()))
            .OrderByDescending(genre => genre.Count)
            .ThenBy(genre => genre.Name)
            .Take(5)
            .ToList();
    }

    private async Task RemoveGameAsync(int appId)
    {
        if (Bookmarks.IsBookmarked(appId))
        {
            await Bookmarks.ToggleAsync(appId);
            RefreshLibrary();
        }
    }

    private void OpenGame(Game game) => selectedGame = game;

    private void CloseGame() => selectedGame = null;

    private static int GetRating(Game game)
    {
        int total = game.Positive + game.Negative;
        return total == 0 ? 0 : (int)Math.Round((double)game.Positive / total * 100);
    }

    private static string GetPrice(Game game) => game.Price switch
    {
        null => "Unknown",
        0 => "Free",
        _ => $"${game.Price.Value:0.00}"
    };

    private static string GetGenres(Game game)
    {
        var genres = string.Join(", ", SplitGenres(game.Genres).Take(3));
        return genres.Length > 0 ? genres : "Game";
    }

    private static IEnumerable<string> SplitGenres(string? genres) =>
        string.IsNullOrWhiteSpace(genres)
            ? Array.Empty<string>()
            : genres.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(genre => genre.Trim())
                .Where(genre => genre.Length > 0);
}
