using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace VibeFlix.Api.Services;

public class MlService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public MlService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task<float[]> GetEmbeddingAsync(string text)
    {
        var mlUrl = _configuration["ML_SERVICE_URL"] ?? "http://localhost:8000/embed";
        var request = new { text = text };
        
        // Python FastAPI servisimize istek atıyoruz
        var response = await _httpClient.PostAsJsonAsync(mlUrl, request);
        response.EnsureSuccessStatusCode();
        
        var result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>();
        return result?.Embedding ?? Array.Empty<float>();
    }

    public async Task<List<float[]>> GetEmbeddingsBatchAsync(List<string> texts)
    {
        var mlUrl = _configuration["ML_SERVICE_URL"] ?? "http://localhost:8000/embed";
        var batchUrl = mlUrl.Replace("/embed", "/embed-batch");
        var response = await _httpClient.PostAsJsonAsync(batchUrl, new { texts });
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<BatchEmbeddingResponse>();
        return result?.Embeddings ?? new List<float[]>();
    }

    public async Task<string> TranslateToTurkishAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        try
        {
            var mlUrl = _configuration["ML_SERVICE_URL"] ?? "http://localhost:8000/embed";
            var translateUrl = mlUrl.Replace("/embed", "/translate");
            var response = await _httpClient.PostAsJsonAsync(translateUrl, new { text });
            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<TranslateResponse>();
                return result?.TranslatedText ?? text;
            }
        }
        catch { }
        return text;
    }
}

public class TranslateResponse
{
    [JsonPropertyName("translated_text")]
    public string TranslatedText { get; set; } = string.Empty;
}

public class EmbeddingResponse
{
    [JsonPropertyName("embedding")]
    public float[] Embedding { get; set; } = Array.Empty<float>();
}

public class BatchEmbeddingResponse
{
    [JsonPropertyName("embeddings")]
    public List<float[]> Embeddings { get; set; } = new();
}
