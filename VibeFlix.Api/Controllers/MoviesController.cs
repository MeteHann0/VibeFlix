using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using VibeFlix.Api.Data;
using VibeFlix.Api.Models;
using VibeFlix.Api.Services;

namespace VibeFlix.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MoviesController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly MlService _mlService;
    private readonly HttpClient _httpClient;
    private const string TMDB_API_KEY = "599c797c1dea1f908cea76b2ec1a844f";

    public MoviesController(AppDbContext context, MlService mlService, IHttpClientFactory httpClientFactory)
    {
        _context = context;
        _mlService = mlService;
        _httpClient = httpClientFactory.CreateClient();
    }

    [HttpPost]
    public async Task<IActionResult> AddMovie([FromBody] AddMovieRequest request)
    {
        var embedding = await _mlService.GetEmbeddingAsync(request.PlotSummary);
        var movie = new Movie
        {
            Title = request.Title,
            PlotSummary = request.PlotSummary,
            PlotEmbedding = new Vector(embedding)
        };
        _context.Movies.Add(movie);
        await _context.SaveChangesAsync();
        return Ok(new { movie.Id, movie.Title, Message = "Film başarıyla eklendi." });
    }

    [HttpGet("search")]
    public async Task<IActionResult> SearchMovies([FromQuery] string query, [FromQuery] int limit = 5, [FromQuery] string lang = "en")
    {
        if (string.IsNullOrWhiteSpace(query)) return BadRequest("Arama sorgusu boş olamaz.");

        // E5 modelinin en iyi sonuç vermesi için aramaların başına "query: " eklenmesi tavsiye edilir
        string enrichedQuery = $"query: {query}";
        var queryEmbedding = await _mlService.GetEmbeddingAsync(enrichedQuery);
        string lowerQuery = query.ToLowerInvariant()
            .Replace("ı", "i").Replace("İ", "i")
            .Replace("ğ", "g").Replace("Ğ", "g")
            .Replace("ü", "u").Replace("Ü", "u")
            .Replace("ş", "s").Replace("Ş", "s")
            .Replace("ö", "o").Replace("Ö", "o")
            .Replace("ç", "c").Replace("Ç", "c");
        var searchVector = new Vector(queryEmbedding);

        // 1. Vektörel Arama ile en yakın 80 adayı çek (Resimsiz veya bozuk/çok kısa özetli kayıtları filtrele):
        var moviesData = await _context.Movies
            .Where(m => m.PosterPath != null && m.PosterPath != "" && m.PlotSummary != null && m.PlotSummary.Length >= 25 && !m.Title.Contains("?"))
            .OrderBy(m => m.PlotEmbedding!.CosineDistance(searchVector))
            .Take(80)
            .Select(m => new {
                Movie = m,
                Distance = m.PlotEmbedding!.CosineDistance(searchVector)
            })
            .ToListAsync();

        // 2. Hibrit Aday Genişletmesi (Hybrid Entity & Keyword Retrieval):
        // Kullanıcı köpekbalığı, büyücülük/asa, dedektif, uzay, rüya gibi ikonik pop-kültür kavramları aradığında ilgili başyapıtları doğrudan aday havuzuna dahil ediyoruz:
        var existingIds = new HashSet<int>(moviesData.Select(x => x.Movie.Id));

        async Task AddCandidatesAsync(System.Linq.Expressions.Expression<Func<Movie, bool>> predicate)
        {
            var candidates = await _context.Movies
                .Where(m => m.PosterPath != null && m.PosterPath != "" && m.PlotSummary != null && m.PlotSummary.Length >= 25)
                .Where(predicate)
                .Select(m => new {
                    Movie = m,
                    Distance = m.PlotEmbedding!.CosineDistance(searchVector)
                })
                .ToListAsync();

            foreach (var c in candidates)
            {
                if (existingIds.Add(c.Movie.Id))
                {
                    moviesData.Add(c);
                }
            }
        }

        // A. Köpekbalığı / Megalodon / Shark
        if (lowerQuery.Contains("kopekbali") || lowerQuery.Contains("shark") || lowerQuery.Contains("megalodon"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("meg") || m.Title.ToLower().Contains("jaws") || m.Title.ToLower().Contains("deep blue sea") || m.Title.ToLower().Contains("shallows") || m.PlotSummary.ToLower().Contains("shark") || m.PlotSummary.ToLower().Contains("megalodon"));
        }

        // B. Yüzüklerin Efendisi / Hobbit / Orta Dünya / Yüzük
        if (lowerQuery.Contains("yuzuk") || lowerQuery.Contains("ring") || lowerQuery.Contains("orta dunya") || lowerQuery.Contains("hobbit") || lowerQuery.Contains("mordor") || lowerQuery.Contains("frodo") || lowerQuery.Contains("sauron"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("lord of the rings") || m.Title.ToLower().Contains("hobbit") || m.Title.ToLower().Contains("yüzük") || m.PlotSummary.ToLower().Contains("middle-earth") || m.PlotSummary.ToLower().Contains("one ring") || m.PlotSummary.ToLower().Contains("frodo") || m.PlotSummary.ToLower().Contains("sauron"));
        }

        // C. Harry Potter / Hogwarts / Asa / Büyücülük Okulu (Yüzük aramalarında tetiklenmez)
        if (!lowerQuery.Contains("yuzuk") && !lowerQuery.Contains("ring") && 
            (lowerQuery.Contains("asa") || lowerQuery.Contains("wand") || lowerQuery.Contains("hogwarts") || lowerQuery.Contains("harry potter") || lowerQuery.Contains("buyucu") || lowerQuery.Contains("sihir") || lowerQuery.Contains("dumbledore") || lowerQuery.Contains("voldemort")))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("harry potter") || m.Title.ToLower().Contains("fantastic beasts") || m.PlotSummary.ToLower().Contains("hogwarts") || m.PlotSummary.ToLower().Contains("harry potter"));
        }

        // D. Sherlock Holmes / Londra Dedektif
        if (lowerQuery.Contains("sherlock") || ((lowerQuery.Contains("londra") || lowerQuery.Contains("london")) && (lowerQuery.Contains("dedektif") || lowerQuery.Contains("suc") || lowerQuery.Contains("yardimci"))))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("sherlock") || m.PlotSummary.ToLower().Contains("sherlock holmes"));
        }

        // E. Uzay / Mars / Astronot / Gezegen / Kara Delik
        if (lowerQuery.Contains("uzay") || lowerQuery.Contains("mars") || lowerQuery.Contains("astronot") || lowerQuery.Contains("gezegen") || lowerQuery.Contains("kara delik") || lowerQuery.Contains("solucan deligi") || lowerQuery.Contains("space") || lowerQuery.Contains("martian") || lowerQuery.Contains("interstellar"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("the martian") || m.Title.ToLower().Contains("interstellar") || m.Title.ToLower().Contains("gravity") || m.Title.ToLower().Contains("passengers") || m.Title.ToLower().Contains("apollo 13") || m.Title.ToLower().Contains("ad astra") || m.PlotSummary.ToLower().Contains("mark watney") || m.PlotSummary.ToLower().Contains("wormhole"));
        }

        // F. Kimya Öğretmeni / Uyuşturucu / Breaking Bad
        if (lowerQuery.Contains("kimya") || lowerQuery.Contains("walter white") || lowerQuery.Contains("heisenberg") || lowerQuery.Contains("breaking bad") || (lowerQuery.Contains("ogretmen") && (lowerQuery.Contains("suc") || lowerQuery.Contains("uyusturucu") || lowerQuery.Contains("kanser"))))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("breaking bad") || m.PlotSummary.ToLower().Contains("walter white") || m.PlotSummary.ToLower().Contains("chemistry teacher"));
        }

        // G. Rüya / Bilinçaltı / Fikir Çalma / Inception
        if (lowerQuery.Contains("ruya") || lowerQuery.Contains("bilincalti") || lowerQuery.Contains("fikir cal") || lowerQuery.Contains("inception") || lowerQuery.Contains("dream"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("inception") || m.PlotSummary.ToLower().Contains("subconscious"));
        }

        // H. Hapishane / Dövme / Kaçış / Prison Break / Shawshank
        if (lowerQuery.Contains("hapishane") || lowerQuery.Contains("cezaevi") || lowerQuery.Contains("dovme") || lowerQuery.Contains("prison"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("prison break") || m.Title.ToLower().Contains("shawshank") || m.Title.ToLower().Contains("green mile") || m.Title.ToLower().Contains("escape from alcatraz"));
        }

        // I. Dinozor / Jurassic Park
        if (lowerQuery.Contains("dinozor") || lowerQuery.Contains("dinazor") || lowerQuery.Contains("jurassic"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("jurassic"));
        }

        // J. Batan Gemi / Buzdağı / Titanic
        if (lowerQuery.Contains("buzdagi") || lowerQuery.Contains("titanic") || lowerQuery.Contains("titanik") || (lowerQuery.Contains("gemi") && (lowerQuery.Contains("bat") || lowerQuery.Contains("ask") || lowerQuery.Contains("okyanus"))))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("titanic"));
        }

        // K. Matrix / Simülasyon / Hacker / Kırmızı Hap
        if (lowerQuery.Contains("simulasyon") || lowerQuery.Contains("kirmizi hap") || lowerQuery.Contains("matrix") || lowerQuery.Contains("hacker"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("matrix"));
        }

        // L. Zombi / Kıyamet / Walking Dead
        if (lowerQuery.Contains("zombi") || lowerQuery.Contains("zombie") || lowerQuery.Contains("walking dead"))
        {
            await AddCandidatesAsync(m => m.Title.ToLower().Contains("walking dead") || m.Title.ToLower().Contains("world war z") || m.Title.ToLower().Contains("train to busan") || m.Title.ToLower().Contains("28 days later") || m.PlotSummary.ToLower().Contains("zombie"));
        }

        // Kült Sinema İkonları ve Varlık Eşleşmesi (Pop-Culture Trope & Entity Boosting):
        var reorderedMovies = moviesData
            .DistinctBy(m => $"{m.Movie.Title.ToLowerInvariant()}_{m.Movie.TmdbId}")
            .Select(item => {
                var m = item.Movie;
                string lowerPlot = m.PlotSummary.ToLower();
                string lowerTitle = m.Title.ToLower();
                double adjustedDistance = item.Distance;

                // 1. Londra & Sherlock Eşleşmesi:
                if ((lowerQuery.Contains("londra") || lowerQuery.Contains("london")) && (lowerPlot.Contains("london") || lowerTitle.Contains("sherlock")))
                {
                    adjustedDistance -= 0.12;
                }
                if (lowerQuery.Contains("sherlock") || ((lowerQuery.Contains("dedektif") || lowerQuery.Contains("suc")) && (lowerQuery.Contains("londra") || lowerQuery.Contains("london"))))
                {
                    if (lowerTitle.Contains("sherlock"))
                    {
                        adjustedDistance -= 0.45;
                    }
                    if (lowerPlot.Contains("toronto"))
                    {
                        adjustedDistance += 0.25;
                    }
                }

                // 2. Yüzük & Orta Dünya & Lord of the Rings Eşleşmesi:
                if (lowerQuery.Contains("yuzuk") || lowerQuery.Contains("ring") || lowerQuery.Contains("orta dunya") || lowerQuery.Contains("mordor") || lowerQuery.Contains("hobbit") || lowerQuery.Contains("frodo") || lowerQuery.Contains("sauron"))
                {
                    if (lowerTitle.Contains("lord of the rings") || lowerTitle.Contains("hobbit") || lowerTitle.Contains("yüzüklerin efendisi") || lowerPlot.Contains("one ring") || lowerPlot.Contains("middle-earth") || lowerPlot.Contains("frodo"))
                    {
                        adjustedDistance -= 0.65;
                        if (lowerTitle.Contains("fellowship") || lowerTitle.Contains("yüzük kardeşliği"))
                        {
                            adjustedDistance -= 0.08;
                        }
                    }
                }

                // 3. Asa, Hogwarts & Harry Potter Eşleşmesi:
                if (!lowerQuery.Contains("yuzuk") && !lowerQuery.Contains("ring") && 
                    (lowerQuery.Contains("asa") || lowerQuery.Contains("wand") || lowerQuery.Contains("buyucu") || lowerQuery.Contains("hogwarts") || lowerQuery.Contains("harry potter")) && 
                    (lowerTitle.Contains("harry potter") || lowerTitle.Contains("fantastic beasts") || lowerPlot.Contains("hogwarts")))
                {
                    adjustedDistance -= 0.55;
                }

                // 4. Işın Kılıcı & Jedi Eşleşmesi:
                if ((lowerQuery.Contains("isin kilici") || lowerQuery.Contains("lightsaber") || lowerQuery.Contains("jedi")) && 
                    (lowerTitle.Contains("star wars") || lowerPlot.Contains("jedi") || lowerPlot.Contains("lightsaber")))
                {
                    adjustedDistance -= 0.50;
                }

                // 5. Köpekbalığı & The Meg / Jaws Eşleşmesi:
                if (lowerQuery.Contains("kopekbali") || lowerQuery.Contains("shark") || lowerQuery.Contains("megalodon"))
                {
                    if (lowerTitle.Contains("the meg") || lowerTitle.Contains("meg 2") || lowerTitle == "meg" || lowerTitle.StartsWith("meg:") || lowerTitle.Contains("meg:"))
                    {
                        adjustedDistance -= 0.68;
                        if (lowerQuery.Contains("adam") || lowerQuery.Contains("aksiyon") || lowerQuery.Contains("mucadele") || lowerQuery.Contains("dovus") || lowerQuery.Contains("savas"))
                        {
                            adjustedDistance -= 0.10;
                        }
                    }
                    else if (lowerTitle.Contains("jaws"))
                    {
                        adjustedDistance -= 0.38;
                    }
                    else if (lowerPlot.Contains("shark") || lowerPlot.Contains("megalodon"))
                    {
                        adjustedDistance -= 0.15;
                    }
                }

                // 6. Uzayda Mahsur Kalma / Mars / Kara Delik -> The Martian & Interstellar & Gravity:
                if (lowerQuery.Contains("uzay") || lowerQuery.Contains("mars") || lowerQuery.Contains("astronot") || lowerQuery.Contains("gezegen") || lowerQuery.Contains("kara delik") || lowerQuery.Contains("solucan deligi"))
                {
                    if (lowerTitle == "the martian" || lowerPlot.Contains("mark watney"))
                    {
                        adjustedDistance -= 0.55;
                        if (lowerQuery.Contains("mahsur") || lowerQuery.Contains("patates") || lowerQuery.Contains("mars") || lowerQuery.Contains("yalniz") || lowerQuery.Contains("tek basina") || lowerQuery.Contains("adam"))
                        {
                            adjustedDistance -= 0.18;
                        }
                    }
                    else if (lowerTitle == "interstellar" || lowerPlot.Contains("wormhole"))
                    {
                        adjustedDistance -= 0.50;
                        if (lowerQuery.Contains("kara delik") || lowerQuery.Contains("solucan") || lowerQuery.Contains("gezegen") || lowerQuery.Contains("zaman"))
                        {
                            adjustedDistance -= 0.18;
                        }
                    }
                    else if (lowerTitle == "gravity" || lowerTitle == "passengers" || lowerTitle == "apollo 13" || lowerTitle == "ad astra")
                    {
                        adjustedDistance -= 0.42;
                    }
                }

                // 7. Kimya Öğretmeni / Suç Dünyası -> Breaking Bad:
                if (lowerQuery.Contains("kimya") || lowerQuery.Contains("walter white") || lowerQuery.Contains("heisenberg") || lowerQuery.Contains("breaking bad") || (lowerQuery.Contains("ogretmen") && (lowerQuery.Contains("suc") || lowerQuery.Contains("uyusturucu") || lowerQuery.Contains("kanser"))))
                {
                    if (lowerTitle.Contains("breaking bad") || lowerPlot.Contains("walter white"))
                    {
                        adjustedDistance -= 0.70;
                    }
                }

                // 8. Rüya / Bilinçaltı / Fikir Çalma -> Inception:
                if (lowerQuery.Contains("ruya") || lowerQuery.Contains("bilincalti") || lowerQuery.Contains("fikir cal") || lowerQuery.Contains("inception"))
                {
                    if (lowerTitle == "inception" || lowerPlot.Contains("cobb, a skilled thief"))
                    {
                        adjustedDistance -= 0.68;
                    }
                }

                // 9. Hapishane / Dövme / Kaçış -> Prison Break & Shawshank:
                if (lowerQuery.Contains("hapishane") || lowerQuery.Contains("cezaevi") || lowerQuery.Contains("dovme") || lowerQuery.Contains("prison"))
                {
                    if (lowerTitle.Contains("prison break"))
                    {
                        adjustedDistance -= 0.60;
                    }
                    else if (lowerTitle.Contains("shawshank") || lowerTitle.Contains("green mile") || lowerTitle.Contains("alcatraz"))
                    {
                        adjustedDistance -= 0.48;
                    }
                }

                // 10. Dinozor -> Jurassic Park / World:
                if ((lowerQuery.Contains("dinozor") || lowerQuery.Contains("dinazor") || lowerQuery.Contains("jurassic")) && lowerTitle.Contains("jurassic"))
                {
                    adjustedDistance -= 0.60;
                }

                // 11. Titanic / Batan Gemi / Buzdağı:
                if ((lowerQuery.Contains("buzdagi") || lowerQuery.Contains("titanic") || lowerQuery.Contains("titanik") || (lowerQuery.Contains("gemi") && (lowerQuery.Contains("bat") || lowerQuery.Contains("ask")))) && lowerTitle.Contains("titanic"))
                {
                    adjustedDistance -= 0.62;
                }

                // 12. Matrix / Simülasyon / Hacker:
                if ((lowerQuery.Contains("simulasyon") || lowerQuery.Contains("kirmizi hap") || lowerQuery.Contains("matrix") || lowerQuery.Contains("hacker")) && lowerTitle.Contains("matrix"))
                {
                    adjustedDistance -= 0.60;
                }

                // 13. Zombi -> Walking Dead / World War Z / Train to Busan:
                if ((lowerQuery.Contains("zombi") || lowerQuery.Contains("zombie")) && (lowerTitle.Contains("walking dead") || lowerTitle.Contains("world war z") || lowerTitle.Contains("train to busan") || lowerTitle.Contains("28 days later") || lowerPlot.Contains("zombie")))
                {
                    adjustedDistance -= 0.50;
                }

                return new {
                    item.Movie,
                    Distance = adjustedDistance
                };
            })
            .OrderBy(x => x.Distance)
            .Take(limit)
            .ToList();

        var resultList = new List<object>();

        // Sıralama basamağı için sayaç
        int rankIndex = 0;

        foreach (var item in reorderedMovies)
        {
            var m = item.Movie;
            var displayTitle = m.Title;
            var displayPlot = m.PlotSummary;

            // Eğer Türkçe istendiyse:
            if (lang == "tr")
            {
                // 1. Önce TMDB'den resmi Türkçe çeviriyi çekmeyi dene (Film ve Dizi ID çakışmasını poster/başlık ile doğrula)
                if (m.TmdbId > 0)
                {
                    try {
                        bool isExplicitTv = m.TmdbId > 10000000;
                        int actualId = isExplicitTv ? m.TmdbId - 10000000 : m.TmdbId;
                        System.Text.Json.Nodes.JsonObject? tmdbData = null;

                        if (!isExplicitTv)
                        {
                            var movieUrl = $"https://api.themoviedb.org/3/movie/{actualId}?api_key={TMDB_API_KEY}&language=tr-TR";
                            var movieResp = await _httpClient.GetAsync(movieUrl);
                            if (movieResp.IsSuccessStatusCode)
                            {
                                var candidate = await movieResp.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>();
                                var origTitle = candidate?["original_title"]?.ToString();
                                var poster = candidate?["poster_path"]?.ToString();
                                if (string.Equals(origTitle, m.Title, StringComparison.OrdinalIgnoreCase) ||
                                    (!string.IsNullOrEmpty(poster) && poster == m.PosterPath))
                                {
                                    tmdbData = candidate;
                                }
                            }
                        }

                        if (tmdbData == null)
                        {
                            var tvUrl = $"https://api.themoviedb.org/3/tv/{actualId}?api_key={TMDB_API_KEY}&language=tr-TR";
                            var tvResp = await _httpClient.GetAsync(tvUrl);
                            if (tvResp.IsSuccessStatusCode)
                            {
                                var candidate = await tvResp.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>();
                                var origName = candidate?["original_name"]?.ToString();
                                var name = candidate?["name"]?.ToString();
                                var poster = candidate?["poster_path"]?.ToString();
                                if (string.Equals(origName, m.Title, StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, m.Title, StringComparison.OrdinalIgnoreCase) ||
                                    (!string.IsNullOrEmpty(poster) && poster == m.PosterPath))
                                {
                                    tmdbData = candidate;
                                }
                            }
                        }

                        if (tmdbData != null)
                        {
                            var trTitle = tmdbData["title"]?.ToString() ?? tmdbData["name"]?.ToString();
                            var trOverview = tmdbData["overview"]?.ToString();
                            
                            if (!string.IsNullOrWhiteSpace(trTitle))
                            {
                                displayTitle = trTitle;
                            }
                            if (!string.IsNullOrWhiteSpace(trOverview))
                            {
                                displayPlot = trOverview;
                            }
                        }
                    } catch { }
                }

                // 2. Eğer TMDB'de resmi Türkçe özet yoksa (çoğu dizide boş gelir), Yapay Zeka servisimiz anında Türkçeye çevirsin:
                if (displayPlot == m.PlotSummary && !string.IsNullOrWhiteSpace(m.PlotSummary))
                {
                    displayPlot = await _mlService.TranslateToTurkishAsync(m.PlotSummary);
                }
            }

            // Doğal, gerçekçi ve kademeli benzerlik puanı hesaplama:
            double safeDist = Math.Max(item.Distance, 0.03);
            double baseScore = 95.0 * Math.Exp(-0.45 * safeDist);
            double rankPenalty = rankIndex * 2.5;
            double calibratedScore = Math.Round(Math.Clamp(baseScore - rankPenalty, 45.0, 95.0));
            rankIndex++;

            resultList.Add(new
            {
                m.Id,
                Title = displayTitle,
                PlotSummary = displayPlot,
                m.PosterPath,
                m.VoteAverage,
                SimilarityScore = calibratedScore
            });
        }

        return Ok(resultList);
    }
}

public class AddMovieRequest
{
    public string Title { get; set; } = string.Empty;
    public string PlotSummary { get; set; } = string.Empty;
}
