using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.KernelMemory;
using projet_net.Data;
using projet_net.Endpoints;
using projet_net.Services;

var builder = WebApplication.CreateBuilder(args);

// Configuration pour les gros fichiers (jusqu'à 100 MB)
builder.Services.Configure<FormOptions>(options =>
{
  options.MultipartBodyLengthLimit = 104857600; // 100 MB
});

builder.WebHost.ConfigureKestrel(options =>
{
  options.Limits.MaxRequestBodySize = 104857600; // 100 MB
});

// Configuration de la base de données SQLite
var dbPath = Path.Combine(Directory.GetCurrentDirectory(), "ragdocument.db");
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlite($"Data Source={dbPath}"));

// Configuration JWT
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var secretKey = jwtSettings["SecretKey"] ?? throw new InvalidOperationException("JWT SecretKey not configured");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
      options.TokenValidationParameters = new TokenValidationParameters
      {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
        ValidateIssuer = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidateAudience = true,
        ValidAudience = jwtSettings["Audience"],
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
      };
    });

builder.Services.AddAuthorization();

// Configuration de Kernel Memory
var openAiApiKey = builder.Configuration["OpenAI:ApiKey"];
if (string.IsNullOrEmpty(openAiApiKey))
{
  Console.WriteLine("⚠️  Warning: OpenAI:ApiKey not configured. Kernel Memory RAG features will not work.");
  Console.WriteLine("   Set it in appsettings.json or via environment variable OpenAI__ApiKey");

  // Utiliser une configuration volatile/simple pour le développement sans OpenAI
  builder.Services.AddSingleton<IKernelMemory>(sp =>
  {
    return new KernelMemoryBuilder()
          .WithSimpleVectorDb()
          .WithSimpleFileStorage()
          .Build<MemoryServerless>();
  });
}
else
{
  builder.Services.AddSingleton<IKernelMemory>(sp =>
  {
    return new KernelMemoryBuilder()
          .WithOpenAIDefaults(openAiApiKey)
          .WithSimpleVectorDb()
          .WithSimpleFileStorage()
          .Build<MemoryServerless>();
  });
}

// Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IOcrService, OcrService>();
builder.Services.AddScoped<ISimilarityService, SimilarityService>();
builder.Services.AddScoped<IDocumentService, DocumentService>();

// OpenAPI / Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApiDocument(config =>
{
  config.DocumentName = "RAG Document API";
  config.Title = "RAG Document API v1";
  config.Version = "v1";
  config.Description = "API for document upload, RAG-based chat, and similarity graph";
});

// Configuration CORS pour le frontend
builder.Services.AddCors(options =>
{
  options.AddDefaultPolicy(policy =>
  {
    policy.AllowAnyOrigin()
          .AllowAnyMethod()
          .AllowAnyHeader();
  });
});

var app = builder.Build();

// S'assurer que le dossier Uploads existe
Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "Uploads"));

// Appliquer les migrations automatiquement et créer la base de données
using (var scope = app.Services.CreateScope())
{
  var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
  db.Database.EnsureCreated();
}

if (app.Environment.IsDevelopment())
{
  app.UseOpenApi();
  app.UseSwaggerUi(config =>
  {
    config.DocumentTitle = "RAG Document API";
    config.Path = "/swagger";
    config.DocumentPath = "/swagger/{documentName}/swagger.json";
    config.DocExpansion = "list";
  });
}

// Activer CORS
app.UseCors();

// Servir les fichiers statiques (wwwroot)
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

// Mapper les endpoints
app.MapAuthEndpoints();
app.MapDocumentEndpoints();
app.MapChatEndpoints();
app.MapGraphEndpoints();

// Endpoint racine
app.MapGet("/", () => Results.Ok(new
{
  message = "RAG Document API",
  version = "1.0",
  endpoints = new
  {
    swagger = "/swagger",
    auth = "/api/auth",
    documents = "/api/documents",
    chat = "/api/chat",
    graph = "/api/graph"
  }
}));

app.Run();
