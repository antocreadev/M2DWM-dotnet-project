using projet_net.Services;

namespace projet_net.Endpoints;

public static class GraphEndpoints
{
  public static void MapGraphEndpoints(this WebApplication app)
  {
    var graph = app.MapGroup("/api/graph")
        .WithTags("Similarity Graph")
        .RequireAuthorization();

    graph.MapGet("/similarity", async (
        HttpContext context,
        ISimilarityService similarityService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      var graphData = await similarityService.GetSimilarityGraphAsync(userId.Value);

      return Results.Ok(graphData);
    })
    .WithName("GetSimilarityGraph");

    graph.MapPost("/recalculate/{documentId:int}", async (
        int documentId,
        HttpContext context,
        ISimilarityService similarityService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      await similarityService.RecalculateSimilaritiesForDocumentAsync(userId.Value, documentId);

      return Results.Ok(new { message = "Similarités recalculées avec succès" });
    })
    .WithName("RecalculateSimilaritiesForDocument");

    graph.MapPost("/recalculate-all", async (
        HttpContext context,
        ISimilarityService similarityService) =>
    {
      var userId = GetUserId(context);
      if (userId == null)
        return Results.Unauthorized();

      await similarityService.RecalculateAllSimilaritiesAsync(userId.Value);

      return Results.Ok(new { message = "Toutes les similarités ont été recalculées" });
    })
    .WithName("RecalculateAllSimilarities");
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
