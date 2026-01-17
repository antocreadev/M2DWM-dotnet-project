using Microsoft.AspNetCore.Mvc;
using projet_net.DTOs;
using projet_net.Services;

namespace projet_net.Endpoints;

public static class ChatEndpoints
{
  public static void MapChatEndpoints(this WebApplication app)
  {
    var chat = app.MapGroup("/api/chat")
        .WithTags("Chat RAG")
        .RequireAuthorization();

    chat.MapPost("/ask", async (
        [FromBody] ChatRequest request,
        HttpContext context,
        IDocumentService documentService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      if (string.IsNullOrWhiteSpace(request.Question))
      {
        return Results.BadRequest(new { error = "Question is required" });
      }

      var (answer, sources) = await documentService.AskQuestionAsync(userId.Value, request.Question);

      return Results.Ok(new ChatResponse(
              answer,
              sources.Select(s => new SourceReference(s.DocName, s.Text, s.Relevance))
          ));
    })
    .WithName("AskQuestion");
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
