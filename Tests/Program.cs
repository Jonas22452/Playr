using Playr.Models;
using Playr.Services;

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

Game Game(int id, string genre, string category = "", int reviews = 0) => new()
{
    AppId = id,
    Name = $"Game {id}",
    Genres = genre,
    Categories = category,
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

if (failures.Count > 0)
{
    Console.Error.WriteLine("Failed: " + string.Join(", ", failures));
    return 1;
}

Console.WriteLine("All recommendation tests passed.");
return 0;
