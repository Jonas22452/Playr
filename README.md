# Playr

Playr toont populaire games uit een lokale Steam-dataset. Op de startpagina kun je games zoeken, sorteren en de details bekijken. De Library-pagina is nog in ontwikkeling.

## Opstarten

Je hebt Git en een draaiende Docker Desktop nodig. De repository bevat een voorbeelddataset; `games.csv` is optioneel.

```powershell
git clone https://github.com/Jonas22452/Playr.git
cd Playr
```

Zet `games.csv` in de map `Data`, zodat het bestand op `Data/games.csv` staat. De data blijft lokaal en zit niet in de repository.

Maak daarna zelf een `.env`-bestand aan op basis van het voorbeeld en vul je eigen gewenste poort in:

```powershell
Copy-Item .env.example .env
```

Open `.env` en pas `PLAYR_PORT` aan als je een andere vrije poort wilt. `.env.example` bevat alleen een voorbeeldwaarde; `.env` blijft lokaal en wordt niet gecommit.

Start Playr de eerste keer met:

```powershell
docker compose up --build -d
```

Open daarna `http://localhost:<PLAYR_PORT>` (met de voorbeeldwaarde: http://localhost:8080). De eerste build kan een paar minuten duren. Bij volgende keren volstaat `docker compose up`. Gebruik `--build` opnieuw als je de code of afhankelijkheden hebt aangepast.

Docker start twee containers: `frontend` levert de statische bestanden en stuurt Blazor-verzoeken door; `backend` draait de C#-app en leest `Data/games.csv`.

## Stoppen

Voer uit:

```powershell
docker compose down
```

## Hoe het project in elkaar zit

| Onderdeel | Bestand(en) | Taak |
| --- | --- | --- |
| Start en HTTP-routes | `Program.cs` | Registreert de onderdelen en biedt de pagina's en `/api/recommendations` aan. |
| Data-inleeslaag | `Repositories/GameRepository.cs`, `Data/GameMap.cs`, `Models/Game.cs` | Leest bij voorkeur `Data/games.csv`, anders de sample, en zet CSV-kolommen om naar `Game`-objecten. |
| Aanbevelingen | `Services/BasicRecommender.cs` | Sorteert op het aantal reviews en geeft de 50 populairste spellen terug. |
| Persoonlijke aanbevelingen | `Services/PersonalizedRecommender.cs`, `Services/GameFeatureIndex.cs`, `Services/FeatureWeights.cs` | Maakt een gemiddeld profiel van de gebookmarkte tags, genres en categorieën en rangschikt andere spellen met cosine similarity. |
| Pagina's | `Components/Pages/Home.razor`, `Home.razor.cs`, `Library.razor` | Toont de spellen en beheert zoek-, sorteer-, carousel- en detailstatus. |
| Vormgeving | `Styles/input.css`, `wwwroot/js/playr-scroll.js` | Bouwt Tailwind CSS en bedient de scrolnavigatie. |

In `Home.razor` staan korte herkenningspunten direct boven de scrolnavigatie, zijbalk, zoekbalk, uitgelichte game, spellenkaarten en het detailvenster. De bijbehorende interactie staat in `Home.razor.cs`.

## Persoonlijke aanbevelingen (Batch 3)

`PersonalizedRecommender.GetRecommendations(count)` leest bij elke aanroep de huidige Library. Het resultaat bevat `IsPersonalized` en per spel een `Similarity` (cosine similarity, geen kans dat iemand het spel leuk vindt) plus `MatchingFeatures`, zoals `tag:open world` of `genre:rpg`. Bij een lege Library of zonder bruikbare kenmerken is `IsPersonalized` false en komen de resultaten van `BasicRecommender`; de similarity is dan `null`. De bestaande `/api/recommendations` blijft bij de baseline.

De CSV bevat tags als kommagescheiden namen zonder stemtotalen. Elk uniek kenmerk in een groep krijgt de vectorwaarde `lokale_gewicht * sqrt(groepsgewicht / aantal_bruikbare_kenmerken_in_de_groep)`. De groepsgewichten zijn tags 0,60, genres 0,30 en categorieën 0,10. Daardoor geven veel tags op zichzelf geen hogere vectornorm. De lokale gewichten staan centraal in `FeatureWeights.cs`; technische Steam-categorieën krijgen gewicht nul. Het gebruikersprofiel is het gemiddelde van de gewogen vectoren van opgeslagen spellen. De ranking gebruikt daarna `dot(profiel, spel) / (norm(profiel) * norm(spel))`; de gewichten worden niet opnieuw toegepast. De uitleg noemt de sterkste werkelijk gedeelde tags en genres.

Op Home staat nu standaard de modus **Recommended For You** met ongeveer tien spellen. Bij een bruikbaar Library-profiel toont elke kaart de matchscore en een korte uitleg uit de daadwerkelijk gedeelde tags, genres en categorieën. Bij een lege Library verschijnen baseline-spellen met een link naar Library. De sorteerkeuzes **Most Popular** en **Highest Rated** blijven beschikbaar. Een bookmarkwijziging via het detailvenster ververst de aanbevelingen zonder paginavernieuwing; de uitgelichte carousel blijft de bestaande populaire spellen gebruiken.

De gamekenmerken worden één keer uit de geladen dataset gehaald. Gebruikersprofielen en rankings worden per aanroep berekend en niet globaal opgeslagen. De gerichte tests draaien met `dotnet run --project Tests/Playr.Tests.csproj` vanuit de projectmap. Met `dotnet run --project Tests/Playr.Tests.csproj -- --full` wordt ook de volledige lokale dataset geladen en de index- en aanvraagtijd gemeten.

## Lokaal ontwikkelen zonder Docker

Met .NET 8 SDK en Node.js kun je vanuit de projectmap werken:

```powershell
npm ci
npm run build:css
dotnet run
```

Ook hierbij heeft `Data/games.csv` voorrang op `SampleData/games.csv`. De URL staat in de `dotnet run`-uitvoer. `npm run dev:css` houdt de CSS tijdens het aanpassen automatisch bij.
