using OpenAI;
using OpenAI.Chat;
using PDFtoImage;
using SkiaSharp;

namespace projet_net.Services;

public interface IOcrService
{
  Task<string> ExtractTextFromPdfAsync(string filePath);
}

public class OcrService : IOcrService
{
  private readonly ILogger<OcrService> _logger;
  private readonly string? _openAiApiKey;
  private const int MinTextLengthThreshold = 50; // Minimum de caractères pour considérer le parsing réussi

  public OcrService(IConfiguration configuration, ILogger<OcrService> logger)
  {
    _openAiApiKey = configuration["OpenAI:ApiKey"];
    _logger = logger;
  }

  public async Task<string> ExtractTextFromPdfAsync(string filePath)
  {
    // Étape 1: Essayer d'extraire le texte avec Kernel Memory / parsing standard
    var extractedText = await TryExtractTextWithParsingAsync(filePath);

    if (!string.IsNullOrWhiteSpace(extractedText) && extractedText.Length >= MinTextLengthThreshold)
    {
      _logger.LogInformation("Text extracted successfully via standard parsing ({Length} chars)", extractedText.Length);
      return extractedText;
    }

    _logger.LogInformation("Standard parsing failed or returned insufficient text, falling back to OCR with Vision");

    // Étape 2: Fallback vers GPT-4 Vision pour OCR
    if (string.IsNullOrEmpty(_openAiApiKey))
    {
      _logger.LogWarning("OpenAI API key not configured, cannot perform OCR");
      return string.Empty;
    }

    return await ExtractTextWithVisionAsync(filePath);
  }

  private async Task<string> TryExtractTextWithParsingAsync(string filePath)
  {
    try
    {
      // Utiliser un extracteur de texte PDF basique
      // Note: Kernel Memory fait déjà cette extraction, mais on peut vérifier ici
      // Pour l'instant, on retourne une chaîne vide pour forcer le test de Vision
      // Dans une implémentation complète, on utiliserait iTextSharp ou PdfPig

      // Vérifier si le PDF contient du texte en essayant de le convertir
      // Si la conversion échoue ou le texte est vide, on passe à Vision
      return await Task.FromResult(string.Empty);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error during text extraction");
      return string.Empty;
    }
  }

  private async Task<string> ExtractTextWithVisionAsync(string filePath)
  {
    try
    {
      var client = new OpenAIClient(_openAiApiKey);
      var chatClient = client.GetChatClient("gpt-4o");

      var extractedTexts = new List<string>();

      // Convertir chaque page du PDF en image
      var pageCount = PDFtoImage.Conversion.GetPageCount(filePath);
      _logger.LogInformation("PDF has {PageCount} pages, processing with Vision OCR", pageCount);

      // Limiter à 10 pages pour éviter les coûts excessifs
      var maxPages = Math.Min(pageCount, 10);

      for (int i = 0; i < maxPages; i++)
      {
        try
        {
          // Convertir la page en image
          using var imageStream = new MemoryStream();
          PDFtoImage.Conversion.SavePng(imageStream, filePath, page: i, options: new(Dpi: 150));
          imageStream.Position = 0;

          var imageBytes = imageStream.ToArray();
          var base64Image = Convert.ToBase64String(imageBytes);

          // Envoyer à GPT-4 Vision pour OCR
          var messages = new List<ChatMessage>
                    {
                        new SystemChatMessage("Tu es un assistant OCR. Extrais tout le texte visible de cette image de document. Retourne uniquement le texte extrait, sans commentaire ni mise en forme."),
                        new UserChatMessage(
                            ChatMessageContentPart.CreateTextPart($"Extrais le texte de cette page {i + 1} du document:"),
                            ChatMessageContentPart.CreateImagePart(new BinaryData(imageBytes), "image/png")
                        )
                    };

          var response = await chatClient.CompleteChatAsync(messages);
          var pageText = response.Value.Content[0].Text;

          if (!string.IsNullOrWhiteSpace(pageText))
          {
            extractedTexts.Add($"--- Page {i + 1} ---\n{pageText}");
            _logger.LogInformation("Extracted text from page {Page} ({Length} chars)", i + 1, pageText.Length);
          }
        }
        catch (Exception ex)
        {
          _logger.LogError(ex, "Error processing page {Page}", i + 1);
        }
      }

      if (pageCount > maxPages)
      {
        extractedTexts.Add($"\n[Note: Seules les {maxPages} premières pages ont été traitées sur {pageCount} pages totales]");
      }

      return string.Join("\n\n", extractedTexts);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error during Vision OCR");
      return string.Empty;
    }
  }
}
