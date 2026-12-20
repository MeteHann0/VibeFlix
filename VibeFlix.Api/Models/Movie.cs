using Pgvector;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace VibeFlix.Api.Models;

public class Movie
{
    [Key]
    public int Id { get; set; }
    
    [Required]
    [MaxLength(255)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string PlotSummary { get; set; } = string.Empty;

    public int TmdbId { get; set; }

    public string? PosterPath { get; set; }
    
    public double VoteAverage { get; set; }

    // The 'multilingual-e5-base' model generates embeddings with 768 dimensions.
    [Column(TypeName = "vector(768)")]
    public Vector? PlotEmbedding { get; set; }
}
