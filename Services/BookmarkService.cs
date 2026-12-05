using System.Text.Json;
using Microsoft.JSInterop;

namespace Playr.Services;

public class BookmarkService
{
    private const string StorageKey = "playr.library";
    private readonly IJSRuntime _jsRuntime;
    private readonly HashSet<int> _bookmarkedAppIds = new();

    public BookmarkService(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public bool IsBookmarked(int appId) => _bookmarkedAppIds.Contains(appId);

    public IReadOnlyCollection<int> GetBookmarkedAppIds() => _bookmarkedAppIds.ToArray();

    public async Task LoadAsync()
    {
        // Call this only after the component's first interactive render.
        var storedValue = await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", StorageKey);
        _bookmarkedAppIds.Clear();

        if (string.IsNullOrWhiteSpace(storedValue))
        {
            return;
        }

        try
        {
            var appIds = JsonSerializer.Deserialize<int[]>(storedValue);
            if (appIds is not null)
            {
                _bookmarkedAppIds.UnionWith(appIds.Where(appId => appId > 0));
            }
        }
        catch (JsonException)
        {
            // An invalid saved value is treated as an empty library.
        }
    }

    public async Task ToggleAsync(int appId)
    {
        if (appId <= 0)
        {
            return;
        }

        if (!_bookmarkedAppIds.Add(appId))
        {
            _bookmarkedAppIds.Remove(appId);
        }

        // A set prevents duplicates; persist only the Steam IDs, not Game objects.
        var appIds = _bookmarkedAppIds.Order().ToArray();
        await _jsRuntime.InvokeVoidAsync("localStorage.setItem", StorageKey,
            JsonSerializer.Serialize(appIds));
    }
}
