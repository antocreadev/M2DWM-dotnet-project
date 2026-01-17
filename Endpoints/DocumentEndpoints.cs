using Microsoft.AspNetCore.Mvc;
using projet_net.DTOs;
using projet_net.Services;

namespace projet_net.Endpoints;

public static class DocumentEndpoints
{
  public static void MapDocumentEndpoints(this WebApplication app)
  {
    var documents = app.MapGroup("/api/documents")
        .WithTags("Documents")
        .RequireAuthorization();

    documents.MapPost("/upload", async (
        HttpContext context,
        IFormFile file,
        IDocumentService documentService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      if (file == null || file.Length == 0)
        return Results.BadRequest(new { error = "No file provided" });

      // Vérifier le type de fichier (PDF, Word, Excel, PowerPoint, TXT, etc.)
      var allowedTypes = new[] {
                "application/pdf",
                "text/plain",
                "application/msword",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                "application/vnd.ms-excel",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "application/vnd.ms-powerpoint",
                "application/vnd.openxmlformats-officedocument.presentationml.presentation",
                "text/markdown",
                "text/html"
        };

      if (!allowedTypes.Contains(file.ContentType))
      {
        return Results.BadRequest(new { error = $"File type not allowed. Allowed types: PDF, TXT, DOC, DOCX, XLS, XLSX, PPT, PPTX, MD, HTML" });
      }

      var document = await documentService.UploadDocumentAsync(userId.Value, file);

      return Results.Created($"/api/documents/{document.Id}", new DocumentResponse(
              document.Id,
              document.FileName,
              document.OriginalFileName,
              document.ContentType,
              document.FileSize,
              document.UploadedAt
          ));
    })
    .DisableAntiforgery()
    .WithName("UploadDocument");

    documents.MapGet("/", async (
        HttpContext context,
        IDocumentService documentService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      var docs = await documentService.GetUserDocumentsAsync(userId.Value);

      return Results.Ok(docs.Select(d => new DocumentResponse(
              d.Id,
              d.FileName,
              d.OriginalFileName,
              d.ContentType,
              d.FileSize,
              d.UploadedAt
          )));
    })
    .WithName("GetDocuments");

    documents.MapDelete("/{id:int}", async (
        int id,
        HttpContext context,
        IDocumentService documentService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      var success = await documentService.DeleteDocumentAsync(userId.Value, id);

      return success ? Results.NoContent() : Results.NotFound();
    })
    .WithName("DeleteDocument");

    documents.MapGet("/{id:int}/download", async (
        int id,
        HttpContext context,
        IDocumentService documentService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      var document = await documentService.GetDocumentByIdAsync(userId.Value, id);
      if (document == null)
        return Results.NotFound();

      var uploadsPath = Path.Combine(Directory.GetCurrentDirectory(), "Uploads");
      var filePath = Path.Combine(uploadsPath, document.FileName);

      if (!File.Exists(filePath))
        return Results.NotFound(new { error = "File not found on server" });

      var fileBytes = await File.ReadAllBytesAsync(filePath);
      return Results.File(fileBytes, document.ContentType, document.OriginalFileName);
    })
    .WithName("DownloadDocument");
  }

  private static int? GetUserId(HttpContext context)
  {
    var userIdClaim = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
    if (userIdClaim != null && int.TryParse(userIdClaim.Value, out var userId))
    {
      return userId;
    }
    return null;
  }
}
