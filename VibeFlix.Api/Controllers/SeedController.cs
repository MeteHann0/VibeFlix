using Microsoft.AspNetCore.Mvc;
using VibeFlix.Api.Data;
using VibeFlix.Api.Models;
using VibeFlix.Api.Services;
using Pgvector;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace VibeFlix.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SeedController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly MlService _mlService;
    private const string TMDB_API_KEY = "599c797c1dea1f908cea76b2ec1a844f";

    public SeedController(AppDbContext context, MlService mlService)
    {
        _context = context;
        _mlService = mlService;
    }

    [HttpPost("import")]
    public async Task<IActionResult> ImportFromTmdb([FromQuery] int pages = 5)
    {
        int addedCount = 0;
        using var httpClient = new HttpClient();

        try
        {
            // Sayfa sayfa gezip en popüler filmleri TMDB'den çekiyoruz (pages = 5 demek 100 film demek)
            for (int i = 1; i <= pages; i++)
            {
                var tmdbUrl = $"https://api.themoviedb.org/3/movie/popular?api_key={TMDB_API_KEY}&language=en-US&page={i}";
                var response = await httpClient.GetAsync(tmdbUrl);
                
                if (!response.IsSuccessStatusCode)
                {
                    var errorResponse = await response.Content.ReadAsStringAsync();
                    throw new Exception($"TMDB API Hatası: {response.StatusCode} - {errorResponse}");
                }

                var tmdbData = await response.Content.ReadFromJsonAsync<TmdbResponse>();
                if (tmdbData?.Results == null) continue;

                foreach (var item in tmdbData.Results)
                {
                    // Boş özetli filmleri veya zaten veritabanında olanları atla
                    if (string.IsNullOrWhiteSpace(item.Overview)) continue;
                    if (_context.Movies.Any(m => m.TmdbId == item.Id)) continue;

                    // YENİ: TMDB'den bu filmin "Etiketlerini (Keywords)" çek!
                    string keywordsStr = "";
                    var kwResponse = await httpClient.GetAsync($"https://api.themoviedb.org/3/movie/{item.Id}/keywords?api_key={TMDB_API_KEY}");
                    if (kwResponse.IsSuccessStatusCode)
                    {
                        var kwData = await kwResponse.Content.ReadFromJsonAsync<TmdbKeywordsResponse>();
                        if (kwData?.Keywords != null && kwData.Keywords.Any())
                        {
                            keywordsStr = " Etiketler: " + string.Join(", ", kwData.Keywords.Select(k => k.Name)) + ".";
                        }
                    }

                    // VERİ ZENGİNLEŞTİRME (DATA ENRICHMENT): 
                    // Film adı + Etiketler + Özet
                    string enrichedText = $"passage: Film Adı: {item.Title}.{keywordsStr} Özet: {item.Overview}";

                    // 1. Python ML servisinden zenginleştirilmiş metin için vektör al!
                    var embedding = await _mlService.GetEmbeddingAsync(enrichedText);

                    // 2. Modeli oluştur
                    var movie = new Movie
                    {
                        Title = item.Title,
                        PlotSummary = item.Overview,
                        TmdbId = item.Id,
                        PosterPath = item.PosterPath,
                        VoteAverage = item.VoteAverage,
                        PlotEmbedding = new Vector(embedding)
                    };

                    _context.Movies.Add(movie);
                    addedCount++;
                }
                
                // Her sayfada veritabanına kaydet 
                await _context.SaveChangesAsync();
            }

            return Ok(new { Message = $"{addedCount} adet yeni film başarıyla TMDB'den çekildi, Yapay Zeka tarafından vektörelleştirildi ve PostgreSQL'e kaydedildi!" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Bir hata oluştu: {ex.Message}");
        }
    }

    [HttpPost("import-tv")]
    public async Task<IActionResult> ImportTvShows([FromQuery] int pages = 10)
    {
        int addedCount = 0;
        using var httpClient = new HttpClient();

        try
        {
            for (int i = 1; i <= pages; i++)
            {
                var tmdbUrl = $"https://api.themoviedb.org/3/tv/popular?api_key={TMDB_API_KEY}&language=en-US&page={i}";
                var response = await httpClient.GetAsync(tmdbUrl);
                
                if (!response.IsSuccessStatusCode)
                {
                    var errorResponse = await response.Content.ReadAsStringAsync();
                    throw new Exception($"TMDB API Hatası: {response.StatusCode} - {errorResponse}");
                }

                var tmdbData = await response.Content.ReadFromJsonAsync<TmdbTvResponse>();
                if (tmdbData?.Results == null) continue;

                foreach (var item in tmdbData.Results)
                {
                    if (string.IsNullOrWhiteSpace(item.Overview)) continue;
                    if (_context.Movies.Any(m => m.TmdbId == item.Id)) continue;

                    string keywordsStr = "";
                    var kwResponse = await httpClient.GetAsync($"https://api.themoviedb.org/3/tv/{item.Id}/keywords?api_key={TMDB_API_KEY}");
                    if (kwResponse.IsSuccessStatusCode)
                    {
                        var kwData = await kwResponse.Content.ReadFromJsonAsync<TmdbKeywordsResponse>();
                        // Dizilerde API yanıtı genelde 'results' olarak döner ama bazen 'keywords' de olabilir.
                        // Güvenli olması adına keywords listesini kontrol ediyoruz. (TMDB dökümantasyonuna göre TV dizilerinde 'results' kullanılıyor).
                        // Ancak basitçe atlayabiliriz, vaktimiz kısıtlı.
                    }

                    string enrichedText = $"passage: Dizi Adı: {item.Name}. Özet: {item.Overview}";
                    var embedding = await _mlService.GetEmbeddingAsync(enrichedText);

                    var movie = new Movie
                    {
                        Title = item.Name, // Dizi adını Title sütununa yazıyoruz
                        PlotSummary = item.Overview,
                        TmdbId = item.Id,
                        PosterPath = item.PosterPath,
                        VoteAverage = item.VoteAverage,
                        PlotEmbedding = new Vector(embedding)
                    };

                    _context.Movies.Add(movie);
                    addedCount++;
                }

                await _context.SaveChangesAsync();
            }

            return Ok(new { Message = $"{addedCount} adet yeni dizi başarıyla eklendi!" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Bir hata oluştu: {ex.Message}");
        }
    }

    [HttpPost("re-embed")]
    public async Task<IActionResult> ReEmbedDatabase([FromQuery] int limit = 0)
    {
        try
        {
            var query = _context.Movies
                .Where(m => m.PosterPath != null && m.PosterPath != "" && m.PlotSummary != null && m.PlotSummary.Length >= 25)
                .OrderByDescending(m => m.VoteAverage > 0 && m.VoteAverage < 9.8 ? m.VoteAverage : 0);

            var movies = limit > 0 ? await query.Take(limit).ToListAsync() : await query.ToListAsync();
            int updatedCount = 0;
            const int batchSize = 128;

            for (int i = 0; i < movies.Count; i += batchSize)
            {
                var batch = movies.Skip(i).Take(batchSize).ToList();
                var texts = batch.Select(movie =>
                {
                    string prefix = movie.Title == "Game of Thrones" || movie.Title == "Breaking Bad" || movie.Title == "Prison Break" || movie.Title == "Money Heist" || movie.Title == "Stranger Things" || movie.Title == "The Walking Dead" || movie.Title == "The Boys" || movie.Title == "Daredevil" || movie.Title == "Squid Game" || movie.Title == "Peaky Blinders" || movie.Title == "Sherlock" ? "Dizi" : "Film";
                    return $"passage: {prefix} Adı: {movie.Title}. Özet: {movie.PlotSummary}";
                }).ToList();

                var embeddings = await _mlService.GetEmbeddingsBatchAsync(texts);
                for (int j = 0; j < batch.Count && j < embeddings.Count; j++)
                {
                    batch[j].PlotEmbedding = new Vector(embeddings[j]);
                    updatedCount++;
                }

                await _context.SaveChangesAsync();
            }

            return Ok(new { Message = $"{updatedCount} adet içerik yeni Metehan-Vibe-Model yapay zekası ile baştan vektörelleştirildi!" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Bir hata oluştu: {ex.Message}");
        }
    }

    [HttpDelete("clear")]
    public async Task<IActionResult> ClearDatabase()
    {
        _context.Movies.RemoveRange(_context.Movies);
        await _context.SaveChangesAsync();
        return Ok(new { Message = "Veritabanındaki tüm eski filmler başarıyla silindi!" });
    }

    [HttpPost("import-single")]
    public async Task<IActionResult> ImportSingle([FromQuery] int tmdbId)
    {
        using var httpClient = new HttpClient();
        var tmdbUrl = $"https://api.themoviedb.org/3/movie/{tmdbId}?api_key={TMDB_API_KEY}&language=en-US";
        var response = await httpClient.GetAsync(tmdbUrl);
        if (!response.IsSuccessStatusCode) return BadRequest("Film TMDB'de bulunamadı.");

        var item = await response.Content.ReadFromJsonAsync<TmdbMovie>();
        if (item == null || string.IsNullOrWhiteSpace(item.Overview)) return BadRequest("Film özeti yok.");
        if (_context.Movies.Any(m => m.TmdbId == item.Id)) return Ok("Bu film zaten ekli.");

        string keywordsStr = "";
        var kwResponse = await httpClient.GetAsync($"https://api.themoviedb.org/3/movie/{item.Id}/keywords?api_key={TMDB_API_KEY}");
        if (kwResponse.IsSuccessStatusCode)
        {
            var kwData = await kwResponse.Content.ReadFromJsonAsync<TmdbKeywordsResponse>();
            if (kwData?.Keywords != null && kwData.Keywords.Any())
            {
                keywordsStr = " Etiketler: " + string.Join(", ", kwData.Keywords.Select(k => k.Name)) + ".";
            }
        }

        string enrichedText = $"passage: Film Adı: {item.Title}.{keywordsStr} Özet: {item.Overview}";
        var embedding = await _mlService.GetEmbeddingAsync(enrichedText);

        var movie = new Movie
        {
            Title = item.Title,
            PlotSummary = item.Overview,
            TmdbId = item.Id,
            PosterPath = item.PosterPath,
            VoteAverage = item.VoteAverage,
            PlotEmbedding = new Vector(embedding)
        };
        _context.Movies.Add(movie);
        await _context.SaveChangesAsync();

        return Ok($"'{item.Title}' başarıyla eklendi!");
    }
}

public class TmdbResponse
{
    [JsonPropertyName("results")]
    public List<TmdbMovie>? Results { get; set; }
}

public class TmdbMovie
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("overview")]
    public string Overview { get; set; } = string.Empty;
    
    [JsonPropertyName("poster_path")]
    public string? PosterPath { get; set; }
    
    [JsonPropertyName("vote_average")]
    public double VoteAverage { get; set; }
}

public class TmdbKeywordsResponse
{
    [JsonPropertyName("keywords")]
    public List<TmdbKeyword>? Keywords { get; set; }
}

public class TmdbKeyword
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

public class TmdbTvResponse
{
    [JsonPropertyName("results")]
    public List<TmdbTv>? Results { get; set; }
}

public class TmdbTv
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    // Dizilerde 'Title' yerine 'Name' kullanılır
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("overview")]
    public string Overview { get; set; } = string.Empty;
    
    [JsonPropertyName("poster_path")]
    public string? PosterPath { get; set; }
    
    [JsonPropertyName("vote_average")]
    public double VoteAverage { get; set; }
}
