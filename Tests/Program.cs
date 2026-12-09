using Playr.Models;
using Playr.Services;
using Playr.Data;
using CsvHelper;
using System.Diagnostics;
using System.Globalization;

var failures = new List<string>();

void Check(string name, bool passes)
{
    if (!passes) failures.Add(name);
}

var action = new Dictionary<string, double> { ["genre:action"] = 1 };
var actionCopy = new Dictionary<string, double> { ["genre:action"] = 1 };
var strategy = new Dictionary<string, double> { ["genre:strategy"] = 1 };
var zero = new Dictionary<string, double>();
Check("identical vectors", Math.Abs(GameFeatureIndex.CosineSimilarity(action, actionCopy) - 1) < 1e-10);
Check("orthogonal vectors", GameFeatureIndex.CosineSimilarity(action, strategy) == 0);
Check("zero vectors", GameFeatureIndex.CosineSimilarity(zero, action) == 0 &&
    GameFeatureIndex.CosineSimilarity(zero, zero) == 0);

Game Game(int id, string genre, string category = "", int reviews = 0, string tags = "") => new()
{
    AppId = id,
    Name = $"Game {id}",
    Genres = genre,
    Categories = category,
    Tags = tags,
    Positive = reviews
};

var games = new[]
{
    Game(1, "Action"),
    Game(2, "Strategy"),
    Game(3, " action ", "Single-player", 20),
    Game(4, "strategy", "Single-player", 10),
    Game(5, "", "", 100),
    Game(3, "Strategy", "", 500), // Duplicate AppId must not become a second candidate.
    Game(6, " Action; ACTION; ; n/a ", " Action,action, null ")
};
var index = new GameFeatureIndex(games);
var baseline = games.OrderByDescending(game => game.Positive).Take(50).ToArray();

var actionResults = index.Recommend(new[] { 1 }, () => baseline, 10);
var strategyResults = index.Recommend(new[] { 2 }, () => baseline, 10);
Check("bookmark profiles change ranking", actionResults.Games[0].Game.AppId == 3 &&
    strategyResults.Games[0].Game.AppId == 4);
Check("bookmarked games excluded", actionResults.Games.All(result => result.Game.AppId != 1));
Check("duplicate AppIds excluded", actionResults.Games.Select(result => result.Game.AppId).Distinct().Count() == actionResults.Games.Count);
Check("missing metadata safely scores zero", actionResults.Games.Single(result => result.Game.AppId == 5).Similarity == 0);
Check("actual score and feature explanation", actionResults.Games[0].Similarity > 0 &&
    actionResults.Games[0].MatchingFeatures.Contains("genre:action"));
Check("feature cleanup and distinctness", GameFeatureIndex.ExtractFeatures(games[6])
    .Order().SequenceEqual(new[] { "category:action", "genre:action" }));

var emptyLibrary = index.Recommend(Array.Empty<int>(), () => baseline, 3);
Check("empty Library uses baseline", !emptyLibrary.IsPersonalized &&
    emptyLibrary.Games.Select(result => result.Game.AppId).SequenceEqual(
        baseline.DistinctBy(game => game.AppId).Take(3).Select(game => game.AppId)) &&
    emptyLibrary.Games.All(result => result.Similarity is null));
var noUsableFeatures = index.Recommend(new[] { 5 }, () => baseline, 3);
Check("unusable features use baseline", !noUsableFeatures.IsPersonalized &&
    noUsableFeatures.Games.All(result => result.Game.AppId != 5));

var weightedGames = new[]
{
    Game(100, "Free to Play,RPG", "Steam Cloud,Steam Achievements", tags: "Open World,Story Rich"),
    Game(101, "Action", tags: "Open World,Story Rich"),
    Game(102, "Free to Play,Indie", "Steam Cloud", 10_000, "Indie,Casual"),
    Game(103, "Strategy", tags: "Open World,Story Rich,Horror,Survival,Sandbox,Crafting"),
    Game(104, "Strategy", tags: "Horror,Survival"),
    Game(105, "Simulation", tags: "Horror,Survival"),
    Game(106, "Free to Play,Strategy", tags: "Horror,Survival"),
    Game(107, "Action", tags: null!)
};
var weightedIndex = new GameFeatureIndex(weightedGames);
var fromRpg = weightedIndex.Recommend(new[] { 100 }, () => weightedGames, 10);
var fromHorror = weightedIndex.Recommend(new[] { 104 }, () => weightedGames, 10);
var tagMatch = fromRpg.Games.Single(result => result.Game.AppId == 101);
var genericMatch = fromRpg.Games.Single(result => result.Game.AppId == 102);
Check("meaningful tags outrank generic overlap", tagMatch.Similarity > genericMatch.Similarity);
Check("Free to Play alone is weak among other metadata",
    fromRpg.Games.Single(result => result.Game.AppId == 106).Similarity < 0.2);
Check("many tags do not automatically boost similarity", tagMatch.Similarity >
    fromRpg.Games.Single(result => result.Game.AppId == 103).Similarity);
Check("different tag bookmarks change ranking", fromRpg.Games[0].Game.AppId != fromHorror.Games[0].Game.AppId);
Check("missing tags safe", fromRpg.Games.Any(result => result.Game.AppId == 107));
Check("scores within cosine range", fromRpg.Games.Concat(fromHorror.Games)
    .All(result => result.Similarity is >= 0 and <= 1));
Check("tag explanations use actual strongest overlaps",
    tagMatch.MatchingFeatures.Take(2).Order().SequenceEqual(new[] { "tag:open world", "tag:story rich" }));
Check("tag normalization and deduplication", GameFeatureIndex.ExtractFeatures(
    Game(108, "RPG", tags: " Open World,open world, , Story Rich, null "))
    .Order().SequenceEqual(new[] { "genre:rpg", "tag:open world", "tag:story rich" }));
Check("top N preserves ranking", weightedIndex.Recommend(new[] { 100 }, () => weightedGames, 3)
    .Games.Select(result => result.Game.AppId)
    .SequenceEqual(fromRpg.Games.Take(3).Select(result => result.Game.AppId)));
var technicalOnly = new[]
{
    Game(200, "", "Steam Cloud,Steam Achievements"),
    Game(201, "", "Steam Cloud,Steam Trading Cards")
};
Check("technical-only categories trigger baseline",
    !new GameFeatureIndex(technicalOnly).Recommend(new[] { 200 }, () => technicalOnly).IsPersonalized);

if (failures.Count > 0)
{
    Console.Error.WriteLine("Failed: " + string.Join(", ", failures));
    return 1;
}

Console.WriteLine("All recommendation tests passed.");
Console.WriteLine($"Synthetic scores: shared meaningful tags {tagMatch.Similarity:F3}; " +
    $"generic overlap {genericMatch.Similarity:F3}; Free to Play only " +
    $"{fromRpg.Games.Single(result => result.Game.AppId == 106).Similarity:F3}.");

if (args.Contains("--full", StringComparer.Ordinal))
{
    var path = Path.GetFullPath(Path.Combine("Data", "games.csv"));
    var timer = Stopwatch.StartNew();
    using var reader = new StreamReader(path);
    using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);
    csv.Context.RegisterClassMap<GameMap>();
    var fullGames = csv.GetRecords<Game>().ToList();
    var loadTime = timer.Elapsed;
    var fullIndex = new GameFeatureIndex(fullGames);
    var indexTime = timer.Elapsed - loadTime;
    var saved = fullGames.Where(game => !string.IsNullOrWhiteSpace(game.Tags))
        .Take(3).Select(game => game.AppId).ToArray();
    var requestTime = Stopwatch.StartNew();
    for (var i = 0; i < 3; i++)
    {
        var result = fullIndex.Recommend(saved,
            () => fullGames.OrderByDescending(game => (long)game.Positive + game.Negative)
                .Take(50).ToArray(), 10);
        Check("full dataset results", result.IsPersonalized && result.Games.Count == 10 &&
            result.Games.All(game => game.Similarity is >= 0 and <= 1));
    }
    requestTime.Stop();
    Console.WriteLine($"Full dataset: {fullGames.Count:N0} games; CSV load {loadTime.TotalSeconds:F2}s; " +
        $"feature index {indexTime.TotalSeconds:F2}s; 3 requests {requestTime.Elapsed.TotalSeconds:F2}s; " +
        $"managed memory {GC.GetTotalMemory(false) / 1024 / 1024:N0} MiB.");
    if (failures.Count > 0) return 1;
}

return 0;
