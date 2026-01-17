using Microsoft.KernelMemory;
using Microsoft.EntityFrameworkCore;
using projet_net.Data;
using projet_net.Models;
using UserDocument = projet_net.Models.Document;

namespace projet_net.Services;

public interface IDocumentService
{
  Task<UserDocument> UploadDocumentAsync(int userId, IFormFile file);
  Task<IEnumerable<UserDocument>> GetUserDocumentsAsync(int userId);
  Task<UserDocument?> GetDocumentByIdAsync(int userId, int documentId);
  Task<bool> DeleteDocumentAsync(int userId, int documentId);
  Task<(string Answer, IEnumerable<(string DocName, string Text, double Relevance)> Sources)> AskQuestionAsync(int userId, string question);
}

public class DocumentService : IDocumentService
{
  private readonly AppDbContext _dbContext;
  private readonly IKernelMemory _memory;
  private readonly ISimilarityService _similarityService;
  private readonly IOcrService _ocrService;
  private readonly ILogger<DocumentService> _logger;

  public DocumentService(
      AppDbContext dbContext,
      IKernelMemory memory,
      ISimilarityService similarityService,
      IOcrService ocrService,
      ILogger<DocumentService> logger)
  {
    _dbContext = dbContext;
    _memory = memory;
    _similarityService = similarityService;
    _ocrService = ocrService;
    _logger = logger;
  }

  public async Task<UserDocument> UploadDocumentAsync(int userId, IFormFile file)
  {
    // Générer un nom de fichier unique
    var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
    var uploadsPath = Path.Combine(Directory.GetCurrentDirectory(), "Uploads");
    Directory.CreateDirectory(uploadsPath);
    var filePath = Path.Combine(uploadsPath, fileName);

    // Sauvegarder le fichier
    using (var stream = new FileStream(filePath, FileMode.Create))
    {
      await file.CopyToAsync(stream);
    }

    // Créer l'entrée en base de données
    var document = new UserDocument
    {
      FileName = fileName,
      OriginalFileName = file.FileName,
      ContentType = file.ContentType,
      FileSize = file.Length,
      UserId = userId,
      UploadedAt = DateTime.UtcNow
    };

    // Indexer dans Kernel Memory avec le tag utilisateur pour isolation
    var documentId = $"user-{userId}-doc-{Guid.NewGuid()}";
    try
    {
      // Pour les PDFs, essayer d'abord l'indexation standard
      // Si ça échoue ou le texte est insuffisant, utiliser OCR
      var indexed = false;

      if (file.ContentType == "application/pdf")
      {
        // Essayer l'indexation standard d'abord
        try
        {
          await _memory.ImportDocumentAsync(
              filePath,
              documentId: documentId,
              tags: new TagCollection
              {
                  { "userId", userId.ToString() },
                  { "fileName", file.FileName }
              }
          );

          // Vérifier si le document a été correctement indexé en faisant une recherche simple
          var testSearch = await _memory.SearchAsync("test", filter: new MemoryFilter().ByDocument(documentId), limit: 1);
          if (testSearch.Results.Any() && testSearch.Results.First().Partitions.Any(p => p.Text.Length > 50))
          {
            indexed = true;
            _logger.LogInformation("Document {FileName} indexed successfully via standard parsing", file.FileName);
          }
        }
        catch (Exception ex)
        {
          _logger.LogWarning(ex, "Standard indexing failed for {FileName}, will try OCR", file.FileName);
        }

        // Si l'indexation standard n'a pas fonctionné, utiliser OCR
        if (!indexed)
        {
          _logger.LogInformation("Attempting OCR extraction for {FileName}", file.FileName);
          var ocrText = await _ocrService.ExtractTextFromPdfAsync(filePath);

          if (!string.IsNullOrWhiteSpace(ocrText))
          {
            // Supprimer l'ancien document de la mémoire si existant
            try { await _memory.DeleteDocumentAsync(documentId); } catch { }

            // Créer un fichier texte temporaire avec le contenu OCR
            var ocrFilePath = Path.Combine(uploadsPath, $"{Guid.NewGuid()}_ocr.txt");
            await File.WriteAllTextAsync(ocrFilePath, ocrText);

            // Indexer le texte OCR
            await _memory.ImportDocumentAsync(
                ocrFilePath,
                documentId: documentId,
                tags: new TagCollection
                {
                    { "userId", userId.ToString() },
                    { "fileName", file.FileName },
                    { "ocr", "true" }
                }
            );

            // Supprimer le fichier OCR temporaire
            File.Delete(ocrFilePath);

            indexed = true;
            _logger.LogInformation("Document {FileName} indexed via OCR ({Length} chars extracted)", file.FileName, ocrText.Length);
          }
        }
      }
      else
      {
        // Pour les autres types de fichiers, indexation standard
        await _memory.ImportDocumentAsync(
            filePath,
            documentId: documentId,
            tags: new TagCollection
            {
                { "userId", userId.ToString() },
                { "fileName", file.FileName }
            }
        );
        indexed = true;
      }

      if (indexed)
      {
        document.MemoryDocumentId = documentId;
        _logger.LogInformation("Document {FileName} indexed in Kernel Memory with ID {DocumentId}", file.FileName, documentId);
      }
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Failed to index document {FileName} in Kernel Memory", file.FileName);
      // Continuer même si l'indexation échoue
    }

    _dbContext.Documents.Add(document);
    await _dbContext.SaveChangesAsync();

    // Calculer les similarités avec les autres documents de l'utilisateur
    await _similarityService.CalculateSimilaritiesForNewDocumentAsync(document);

    return document;
  }

  public async Task<IEnumerable<UserDocument>> GetUserDocumentsAsync(int userId)
  {
    return await _dbContext.Documents
        .Where(d => d.UserId == userId)
        .OrderByDescending(d => d.UploadedAt)
        .ToListAsync();
  }

  public async Task<UserDocument?> GetDocumentByIdAsync(int userId, int documentId)
  {
    return await _dbContext.Documents
        .FirstOrDefaultAsync(d => d.Id == documentId && d.UserId == userId);
  }

  public async Task<bool> DeleteDocumentAsync(int userId, int documentId)
  {
    var document = await _dbContext.Documents
        .FirstOrDefaultAsync(d => d.Id == documentId && d.UserId == userId);

    if (document == null)
      return false;

    // Supprimer de Kernel Memory
    if (!string.IsNullOrEmpty(document.MemoryDocumentId))
    {
      try
      {
        await _memory.DeleteDocumentAsync(document.MemoryDocumentId);
      }
      catch (Exception ex)
      {
        _logger.LogError(ex, "Failed to delete document from Kernel Memory");
      }
    }

    // Supprimer le fichier physique
    var filePath = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", document.FileName);
    if (File.Exists(filePath))
    {
      File.Delete(filePath);
    }

    // Supprimer de la base de données (les similarités seront supprimées en cascade)
    _dbContext.Documents.Remove(document);
    await _dbContext.SaveChangesAsync();

    return true;
  }

  public async Task<(string Answer, IEnumerable<(string DocName, string Text, double Relevance)> Sources)> AskQuestionAsync(int userId, string question)
  {
    var filter = new MemoryFilter().ByTag("userId", userId.ToString());

    var answer = await _memory.AskAsync(question, filter: filter);

    var sources = answer.RelevantSources
        .SelectMany(s => s.Partitions.Select(p => (
            DocName: s.SourceName ?? "Unknown",
            Text: p.Text,
            Relevance: (double)p.Relevance
        )))
        .OrderByDescending(s => s.Relevance)
        .Take(5);

    return (answer.Result, sources);
  }
}
