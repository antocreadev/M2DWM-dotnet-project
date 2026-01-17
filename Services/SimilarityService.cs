using Microsoft.EntityFrameworkCore;
using Microsoft.KernelMemory;
using System.Text.Json;
using OpenAI;
using OpenAI.Embeddings;
using projet_net.Data;
using projet_net.Models;
using projet_net.DTOs;
using UserDocument = projet_net.Models.Document;

namespace projet_net.Services;

public interface ISimilarityService
{
  Task CalculateSimilaritiesForNewDocumentAsync(UserDocument newDocument);
  Task RecalculateSimilaritiesForDocumentAsync(int userId, int documentId);
  Task RecalculateAllSimilaritiesAsync(int userId);
  Task<SimilarityGraphResponse> GetSimilarityGraphAsync(int userId);
}

public class SimilarityService : ISimilarityService
{
  private readonly AppDbContext _dbContext;
  private readonly IKernelMemory _memory;
  private readonly ILogger<SimilarityService> _logger;
  private readonly IConfiguration _configuration;
  private readonly EmbeddingClient _embeddingClient;

  // Seuil minimum de similarité pour créer une arête dans le graphe
  private const double MinimumSimilarityThreshold = 0.1;

  public SimilarityService(
      AppDbContext dbContext,
      IKernelMemory memory,
      ILogger<SimilarityService> logger,
      IConfiguration configuration)
  {
    _dbContext = dbContext;
    _memory = memory;
    _logger = logger;
    _configuration = configuration;

    var apiKey = _configuration["OpenAI:ApiKey"] ?? throw new InvalidOperationException("OpenAI API key not configured");
    _embeddingClient = new EmbeddingClient("text-embedding-3-small", apiKey);
  }

  public async Task CalculateSimilaritiesForNewDocumentAsync(UserDocument newDocument)
  {
    if (string.IsNullOrEmpty(newDocument.MemoryDocumentId))
    {
      _logger.LogWarning("Document {DocumentId} has no MemoryDocumentId, skipping similarity calculation", newDocument.Id);
      return;
    }

    // S'assurer que le nouveau document a un embedding
    await EnsureDocumentHasEmbeddingAsync(newDocument);

    // Récupérer tous les autres documents de l'utilisateur
    var otherDocuments = await _dbContext.Documents
        .Where(d => d.UserId == newDocument.UserId && d.Id != newDocument.Id && d.MemoryDocumentId != null)
        .ToListAsync();

    _logger.LogInformation("Found {Count} other documents for user {UserId} to compare with document {DocId}",
        otherDocuments.Count, newDocument.UserId, newDocument.Id);

    if (!otherDocuments.Any())
    {
      _logger.LogInformation("No other documents found for user {UserId}", newDocument.UserId);
      return;
    }

    // S'assurer que tous les autres documents ont un embedding
    foreach (var doc in otherDocuments)
    {
      await EnsureDocumentHasEmbeddingAsync(doc);
    }

    var similaritiesCreated = 0;
    var newDocEmbedding = DeserializeEmbedding(newDocument.EmbeddingJson);

    if (newDocEmbedding == null)
    {
      _logger.LogWarning("Could not get embedding for document {DocId}", newDocument.Id);
      return;
    }

    foreach (var otherDoc in otherDocuments)
    {
      try
      {
        var otherEmbedding = DeserializeEmbedding(otherDoc.EmbeddingJson);

        if (otherEmbedding == null)
        {
          _logger.LogWarning("Could not get embedding for document {DocId}", otherDoc.Id);
          continue;
        }

        var similarity = CalculateCosineSimilarity(newDocEmbedding, otherEmbedding);

        _logger.LogInformation("Similarity between {SourceId} ({SourceName}) and {TargetId} ({TargetName}): {Score:F3}",
            newDocument.Id, newDocument.OriginalFileName, otherDoc.Id, otherDoc.OriginalFileName, similarity);

        if (similarity >= MinimumSimilarityThreshold)
        {
          var docSimilarity = new DocumentSimilarity
          {
            SourceDocumentId = newDocument.Id,
            TargetDocumentId = otherDoc.Id,
            SimilarityScore = similarity,
            CalculatedAt = DateTime.UtcNow
          };

          _dbContext.DocumentSimilarities.Add(docSimilarity);
          similaritiesCreated++;
          _logger.LogInformation(
              "Created similarity edge between documents {SourceId} and {TargetId} with score {Score:F3}",
              newDocument.Id, otherDoc.Id, similarity);
        }
      }
      catch (Exception ex)
      {
        _logger.LogError(ex, "Failed to calculate similarity between documents {SourceId} and {TargetId}",
            newDocument.Id, otherDoc.Id);
      }
    }

    await _dbContext.SaveChangesAsync();
    _logger.LogInformation("Created {Count} similarity edges for document {DocId}", similaritiesCreated, newDocument.Id);
  }

  public async Task RecalculateSimilaritiesForDocumentAsync(int userId, int documentId)
  {
    var document = await _dbContext.Documents
        .FirstOrDefaultAsync(d => d.Id == documentId && d.UserId == userId);

    if (document == null || string.IsNullOrEmpty(document.MemoryDocumentId))
    {
      _logger.LogWarning("Document {DocumentId} not found or has no MemoryDocumentId", documentId);
      return;
    }

    // Supprimer les anciennes similarités pour ce document
    var oldSimilarities = await _dbContext.DocumentSimilarities
        .Where(ds => ds.SourceDocumentId == documentId || ds.TargetDocumentId == documentId)
        .ToListAsync();
    _dbContext.DocumentSimilarities.RemoveRange(oldSimilarities);
    await _dbContext.SaveChangesAsync();

    // Recalculer avec tous les autres documents
    await CalculateSimilaritiesForNewDocumentAsync(document);
    _logger.LogInformation("Recalculated similarities for document {DocumentId}", documentId);
  }

  public async Task RecalculateAllSimilaritiesAsync(int userId)
  {
    _logger.LogInformation("Starting recalculation of all similarities for user {UserId}", userId);

    // Supprimer toutes les similarités existantes pour cet utilisateur
    var userDocumentIds = await _dbContext.Documents
        .Where(d => d.UserId == userId)
        .Select(d => d.Id)
        .ToListAsync();

    var oldSimilarities = await _dbContext.DocumentSimilarities
        .Where(ds => userDocumentIds.Contains(ds.SourceDocumentId) || userDocumentIds.Contains(ds.TargetDocumentId))
        .ToListAsync();
    _dbContext.DocumentSimilarities.RemoveRange(oldSimilarities);
    await _dbContext.SaveChangesAsync();

    _logger.LogInformation("Removed {Count} old similarity edges", oldSimilarities.Count);

    // Récupérer tous les documents avec leurs embeddings
    var documents = await _dbContext.Documents
        .Where(d => d.UserId == userId && d.MemoryDocumentId != null)
        .OrderBy(d => d.Id)
        .ToListAsync();

    _logger.LogInformation("Found {Count} documents to process for user {UserId}", documents.Count, userId);

    // S'assurer que tous les documents ont un embedding
    foreach (var doc in documents)
    {
      await EnsureDocumentHasEmbeddingAsync(doc);
    }

    // Calculer les similarités entre toutes les paires de documents
    var similaritiesCreated = 0;
    for (int i = 0; i < documents.Count; i++)
    {
      var doc1 = documents[i];
      var embedding1 = DeserializeEmbedding(doc1.EmbeddingJson);

      if (embedding1 == null)
      {
        _logger.LogWarning("No embedding for document {DocId}, skipping", doc1.Id);
        continue;
      }

      for (int j = i + 1; j < documents.Count; j++)
      {
        var doc2 = documents[j];
        var embedding2 = DeserializeEmbedding(doc2.EmbeddingJson);

        if (embedding2 == null)
        {
          _logger.LogWarning("No embedding for document {DocId}, skipping", doc2.Id);
          continue;
        }

        var similarity = CalculateCosineSimilarity(embedding1, embedding2);

        _logger.LogInformation("Similarity between {Doc1} and {Doc2}: {Score:F3}",
            doc1.OriginalFileName, doc2.OriginalFileName, similarity);

        if (similarity >= MinimumSimilarityThreshold)
        {
          _dbContext.DocumentSimilarities.Add(new DocumentSimilarity
          {
            SourceDocumentId = doc1.Id,
            TargetDocumentId = doc2.Id,
            SimilarityScore = similarity,
            CalculatedAt = DateTime.UtcNow
          });
          similaritiesCreated++;
        }
      }
    }

    await _dbContext.SaveChangesAsync();
    _logger.LogInformation("Created {Count} similarity edges for user {UserId}", similaritiesCreated, userId);
  }

  private async Task EnsureDocumentHasEmbeddingAsync(UserDocument document)
  {
    if (!string.IsNullOrEmpty(document.EmbeddingJson))
    {
      _logger.LogDebug("Document {DocId} already has embedding", document.Id);
      return;
    }

    _logger.LogInformation("Generating embedding for document {DocId} ({Name})", document.Id, document.OriginalFileName);

    try
    {
      // Récupérer le contenu du document depuis Kernel Memory
      var searchResults = await _memory.SearchAsync(
          query: "Summarize the entire document content",
          filter: new MemoryFilter()
              .ByTag("userId", document.UserId.ToString())
              .ByDocument(document.MemoryDocumentId!),
          limit: 20
      );

      var textContent = string.Join("\n", searchResults.Results
          .SelectMany(r => r.Partitions)
          .Select(p => p.Text));

      if (string.IsNullOrWhiteSpace(textContent))
      {
        // Fallback: lire directement le fichier
        var filePath = Path.Combine("Uploads", document.UserId.ToString(), document.FileName);
        if (File.Exists(filePath))
        {
          var extension = Path.GetExtension(document.FileName).ToLowerInvariant();
          if (extension == ".txt" || extension == ".md")
          {
            textContent = await File.ReadAllTextAsync(filePath);
          }
          else
          {
            textContent = $"Document: {document.OriginalFileName}";
          }
        }
        else
        {
          textContent = $"Document: {document.OriginalFileName}";
        }
      }

      // Limiter la taille du texte pour l'embedding (8191 tokens max pour text-embedding-3-small)
      if (textContent.Length > 30000)
      {
        textContent = textContent[..30000];
      }

      _logger.LogDebug("Generating embedding for {Length} characters of text", textContent.Length);

      // Générer l'embedding via OpenAI
      var response = await _embeddingClient.GenerateEmbeddingAsync(textContent);
      var embedding = response.Value.ToFloats().ToArray();

      // Stocker l'embedding en JSON
      document.EmbeddingJson = JsonSerializer.Serialize(embedding);
      await _dbContext.SaveChangesAsync();

      _logger.LogInformation("Generated and saved embedding for document {DocId} ({Dimensions} dimensions)",
          document.Id, embedding.Length);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Failed to generate embedding for document {DocId}", document.Id);
    }
  }

  private static float[]? DeserializeEmbedding(string? json)
  {
    if (string.IsNullOrEmpty(json)) return null;
    try
    {
      return JsonSerializer.Deserialize<float[]>(json);
    }
    catch
    {
      return null;
    }
  }

  private static double CalculateCosineSimilarity(float[] a, float[] b)
  {
    if (a.Length != b.Length) return 0;

    double dotProduct = 0;
    double normA = 0;
    double normB = 0;

    for (int i = 0; i < a.Length; i++)
    {
      dotProduct += a[i] * b[i];
      normA += a[i] * a[i];
      normB += b[i] * b[i];
    }

    if (normA == 0 || normB == 0) return 0;

    // La similarité cosinus est entre -1 et 1, on la normalise entre 0 et 1
    var similarity = dotProduct / (Math.Sqrt(normA) * Math.Sqrt(normB));
    return (similarity + 1) / 2; // Normalisation entre 0 et 1
  }

  public async Task<SimilarityGraphResponse> GetSimilarityGraphAsync(int userId)
  {
    // Récupérer tous les documents de l'utilisateur
    var documents = await _dbContext.Documents
        .Where(d => d.UserId == userId)
        .Select(d => new DocumentNode(d.Id, d.OriginalFileName, d.UploadedAt))
        .ToListAsync();

    // Récupérer toutes les arêtes de similarité
    var documentIds = documents.Select(d => d.Id).ToList();
    var similarities = await _dbContext.DocumentSimilarities
        .Where(ds => documentIds.Contains(ds.SourceDocumentId) && documentIds.Contains(ds.TargetDocumentId))
        .Select(ds => new SimilarityEdge(ds.SourceDocumentId, ds.TargetDocumentId, ds.SimilarityScore))
        .ToListAsync();

    return new SimilarityGraphResponse(documents, similarities);
  }
}
