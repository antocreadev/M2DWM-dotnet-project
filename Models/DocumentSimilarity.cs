namespace projet_net.Models;

/// <summary>
/// Représente une arête dans le graphe de similarité entre deux documents.
/// Le score de similarité est compris entre 0 et 1.
/// </summary>
public class DocumentSimilarity
{
  public int Id { get; set; }

  // Document source
  public int SourceDocumentId { get; set; }
  public Document SourceDocument { get; set; } = null!;

  // Document cible
  public int TargetDocumentId { get; set; }
  public Document TargetDocument { get; set; } = null!;

  /// <summary>
  /// Score de similarité entre 0 et 1
  /// 0 = pas de similarité, 1 = identiques
  /// </summary>
  public double SimilarityScore { get; set; }

  public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;
}
