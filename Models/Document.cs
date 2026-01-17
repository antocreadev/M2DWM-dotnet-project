namespace projet_net.Models;

public class Document
{
  public int Id { get; set; }
  public string FileName { get; set; } = string.Empty;
  public string OriginalFileName { get; set; } = string.Empty;
  public string ContentType { get; set; } = string.Empty;
  public long FileSize { get; set; }
  public string? MemoryDocumentId { get; set; } // ID dans Kernel Memory
  public string? EmbeddingJson { get; set; } // Embedding stocké en JSON pour persistance
  public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

  // Foreign key
  public int UserId { get; set; }
  public User User { get; set; } = null!;

  // Navigation properties pour le graphe de similarité
  public ICollection<DocumentSimilarity> SimilaritiesAsSource { get; set; } = new List<DocumentSimilarity>();
  public ICollection<DocumentSimilarity> SimilaritiesAsTarget { get; set; } = new List<DocumentSimilarity>();
}
