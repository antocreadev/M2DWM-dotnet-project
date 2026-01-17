using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BCrypt.Net;
using projet_net.Data;
using projet_net.DTOs;
using projet_net.Models;
using projet_net.Services;

namespace projet_net.Endpoints;

public static class AuthEndpoints
{
  public static void MapAuthEndpoints(this WebApplication app)
  {
    var auth = app.MapGroup("/api/auth").WithTags("Authentication");

    auth.MapPost("/register", async (
        [FromBody] RegisterRequest request,
        AppDbContext db,
        IAuthService authService) =>
    {
      // Vérifier si l'email existe déjà
      if (await db.Users.AnyAsync(u => u.Email == request.Email))
      {
        return Results.BadRequest(new { error = "Email already registered" });
      }

      // Valider les données
      if (string.IsNullOrWhiteSpace(request.Email) ||
              string.IsNullOrWhiteSpace(request.Password) ||
              string.IsNullOrWhiteSpace(request.Name))
      {
        return Results.BadRequest(new { error = "Email, password and name are required" });
      }

      if (request.Password.Length < 6)
      {
        return Results.BadRequest(new { error = "Password must be at least 6 characters" });
      }

      // Créer l'utilisateur
      var user = new User
      {
        Email = request.Email.ToLowerInvariant(),
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
        Name = request.Name,
        CreatedAt = DateTime.UtcNow
      };

      db.Users.Add(user);
      await db.SaveChangesAsync();

      // Générer le token
      var token = authService.GenerateToken(user);

      return Results.Created($"/api/users/{user.Id}", new AuthResponse(token, user.Email, user.Name));
    })
    .WithName("Register");

    auth.MapPost("/login", async (
        [FromBody] LoginRequest request,
        AppDbContext db,
        IAuthService authService) =>
    {
      var user = await db.Users.FirstOrDefaultAsync(u => u.Email == request.Email.ToLowerInvariant());

      if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
      {
        return Results.Unauthorized();
      }

      var token = authService.GenerateToken(user);

      return Results.Ok(new AuthResponse(token, user.Email, user.Name));
    })
    .WithName("Login");

    auth.MapGet("/me", async (
        HttpContext context,
        AppDbContext db) =>
    {
      var userIdClaim = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
      if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out var userId))
      {
        return Results.Unauthorized();
      }

      var user = await db.Users.FindAsync(userId);
      if (user == null)
      {
        return Results.NotFound();
      }

      return Results.Ok(new UserResponse(user.Id, user.Email, user.Name, user.CreatedAt));
    })
    .RequireAuthorization()
    .WithName("GetCurrentUser");
  }
}
