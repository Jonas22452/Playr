using Microsoft.AspNetCore.Components;
using Playr.Models;
using Playr.Services;

namespace Playr.Components;

public partial class GameDetailModal
{
    [Parameter, EditorRequired] public Game Game { get; set; } = default!;
    [Parameter] public bool BookmarksLoaded { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }
    [Parameter] public EventCallback OnBookmarkChanged { get; set; }

    private bool showExtraDetails;
    private bool bookmarkSaving;

    private Task CloseAsync() => OnClose.InvokeAsync();

    private void ToggleExtraDetails() => showExtraDetails = !showExtraDetails;

    private async Task ToggleBookmarkAsync()
    {
        if (!BookmarksLoaded || bookmarkSaving)
        {
            return;
        }

        bookmarkSaving = true;
        try
        {
            // ToggleAsync updates the in-memory bookmark before its browser storage call.
            // Render the star immediately, then finish persistence and ranking.
            var save = Bookmarks.ToggleAsync(Game.AppId);
            StateHasChanged();
            await Task.Yield();
            await save;
            await OnBookmarkChanged.InvokeAsync();
        }
        finally
        {
            bookmarkSaving = false;
        }
    }

    private static int GetRating(Game game)
    {
        int total = game.Positive + game.Negative;
        return total == 0 ? 0 : (int)Math.Round((double)game.Positive / total * 100);
    }

    private static string FormatReviews(int reviews)
    {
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

    private static string GetPrice(Game game)
    {
        if (!game.Price.HasValue)
        {
            return "Unknown";
        }

        return game.Price.Value == 0 ? "Free" : $"${game.Price.Value:0.00}";
    }

    private static IEnumerable<string> SplitValues(string? values)
    {
        if (string.IsNullOrWhiteSpace(values))
        {
            return Array.Empty<string>();
        }

        return values.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim());
    }
}
