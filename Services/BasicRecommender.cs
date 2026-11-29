using Playr.Models;
using Playr.Repositories;

namespace Playr.Services
{
    public class BasicRecommender
    {

        private readonly GameRepository _gameRepository;

        public BasicRecommender(GameRepository gameRepository)
        {
            _gameRepository = gameRepository;
        }

        public List<Game> GetMostPopular()
        {
            return _gameRepository
                .GetAll()
                .OrderByDescending(game => game.Positive + game.Negative)
                .Take(50) // n = aantal games dat je wilt zien
                .ToList(); // Geef n populairste games terug op basis van aantal reviews
        }

        public IEnumerable<Game> SearchGames(string name)
        {
            // Search the whole dataset, not only the 50 games shown by default.
            return _gameRepository.GetAll().Where(game =>
                game.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
        }
    }
}
