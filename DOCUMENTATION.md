# 📚 Documentation Complète - RAG Document App

## Table des Matières

1. [Vue d'ensemble](#vue-densemble)
2. [Architecture de l'Application](#architecture-de-lapplication)
3. [Schéma de la Base de Données](#schéma-de-la-base-de-données)
4. [Audit des Fichiers](#audit-des-fichiers)
5. [Flux d'Utilisation](#flux-dutilisation)
6. [Architecture IA / RAG](#architecture-ia--rag)
7. [Schéma des API](#schéma-des-api)
8. [Diagramme de Séquence](#diagrammes-de-séquence)

---

## Vue d'ensemble

Cette application est un **système RAG (Retrieval-Augmented Generation)** qui permet de :

- 📄 **Uploader des documents** (PDF, Word, Excel, PowerPoint, TXT, MD, HTML)
- 💬 **Poser des questions** sur ces documents via un chat IA
- 🔗 **Visualiser les similarités** entre documents sous forme de graphe interactif
- 🔐 **Authentification sécurisée** via JWT

### Technologies Utilisées

| Composant       | Technologie                          |
| --------------- | ------------------------------------ |
| Backend         | ASP.NET Core (.NET 10)               |
| Base de données | SQLite avec Entity Framework Core    |
| IA / RAG        | Microsoft Kernel Memory + OpenAI     |
| Embeddings      | OpenAI `text-embedding-3-small`      |
| Chat IA         | OpenAI GPT-4o                        |
| OCR             | OpenAI Vision (GPT-4o) + PDFtoImage  |
| Frontend        | HTML/CSS/JavaScript vanilla + vis.js |
| Auth            | JWT (JSON Web Tokens) + BCrypt       |

---

## Architecture de l'Application

```mermaid
graph TB
    subgraph "Frontend (wwwroot/index.html)"
        UI[Interface Utilisateur]
        AUTH_UI[Formulaires Auth]
        DOCS_UI[Gestion Documents]
        CHAT_UI[Chat RAG]
        GRAPH_UI[Graphe Similarité]
    end

    subgraph "API Layer (Endpoints/)"
        AUTH_EP[AuthEndpoints]
        DOC_EP[DocumentEndpoints]
        CHAT_EP[ChatEndpoints]
        GRAPH_EP[GraphEndpoints]
    end

    subgraph "Services Layer (Services/)"
        AUTH_SVC[AuthService]
        DOC_SVC[DocumentService]
        SIM_SVC[SimilarityService]
        OCR_SVC[OcrService]
    end

    subgraph "Data Layer"
        DB[(SQLite Database)]
        CTX[AppDbContext]
        FILES[/Uploads/ Files/]
    end

    subgraph "AI Layer"
        KM[Kernel Memory]
        OAI[OpenAI API]
        EMB[Embeddings API]
        VIS[Vision API]
    end

    UI --> AUTH_EP
    UI --> DOC_EP
    UI --> CHAT_EP
    UI --> GRAPH_EP

    AUTH_EP --> AUTH_SVC
    DOC_EP --> DOC_SVC
    CHAT_EP --> DOC_SVC
    GRAPH_EP --> SIM_SVC

    DOC_SVC --> SIM_SVC
    DOC_SVC --> OCR_SVC
    DOC_SVC --> KM
    SIM_SVC --> EMB
    OCR_SVC --> VIS

    AUTH_SVC --> CTX
    DOC_SVC --> CTX
    SIM_SVC --> CTX

    CTX --> DB
    DOC_SVC --> FILES

    KM --> OAI
    EMB --> OAI
    VIS --> OAI

    style UI fill:#00d2ff,color:#000
    style KM fill:#ff6b6b,color:#fff
    style DB fill:#2ed573,color:#000
```

---

## Schéma de la Base de Données

```mermaid
erDiagram
    Users ||--o{ Documents : "possède"
    Documents ||--o{ DocumentSimilarities : "source"
    Documents ||--o{ DocumentSimilarities : "cible"

    Users {
        int Id PK
        string Email UK "256 chars max"
        string PasswordHash "BCrypt hash"
        string Name "100 chars max"
        datetime CreatedAt
    }

    Documents {
        int Id PK
        string FileName "Nom unique UUID"
        string OriginalFileName "Nom original"
        string ContentType "MIME type"
        long FileSize "Taille en bytes"
        string MemoryDocumentId "ID Kernel Memory"
        string EmbeddingJson "Vecteur embedding JSON"
        datetime UploadedAt
        int UserId FK
    }

    DocumentSimilarities {
        int Id PK
        int SourceDocumentId FK
        int TargetDocumentId FK
        double SimilarityScore "0.0 à 1.0"
        datetime CalculatedAt
    }
```

### Relations

| Relation                         | Type | Description                                          |
| -------------------------------- | ---- | ---------------------------------------------------- |
| Users → Documents                | 1:N  | Un utilisateur peut avoir plusieurs documents        |
| Documents → DocumentSimilarities | N:M  | Les documents sont liés par des arêtes de similarité |

---

## Audit des Fichiers

### 📁 Structure du Projet

```
projet-net/
├── Program.cs                    # Point d'entrée, configuration DI
├── appsettings.json             # Configuration (JWT, OpenAI)
├── Data/
│   └── AppDbContext.cs          # Contexte EF Core
├── Models/
│   ├── User.cs                  # Modèle utilisateur
│   ├── Document.cs              # Modèle document
│   └── DocumentSimilarity.cs    # Modèle arête de similarité
├── DTOs/
│   ├── AuthDTOs.cs              # DTOs authentification
│   ├── DocumentDTOs.cs          # DTOs documents/chat
│   └── GraphDTOs.cs             # DTOs graphe
├── Endpoints/
│   ├── AuthEndpoints.cs         # Routes /api/auth
│   ├── DocumentEndpoints.cs     # Routes /api/documents
│   ├── ChatEndpoints.cs         # Routes /api/chat
│   └── GraphEndpoints.cs        # Routes /api/graph
├── Services/
│   ├── AuthService.cs           # Logique JWT
│   ├── DocumentService.cs       # Logique documents + RAG
│   ├── SimilarityService.cs     # Calcul similarités
│   └── OcrService.cs            # OCR via Vision
├── Uploads/                     # Fichiers uploadés
└── wwwroot/
    └── index.html               # Frontend SPA
```

---

### 📄 Program.cs - Point d'Entrée

**Rôle** : Configure l'application, l'injection de dépendances, le middleware et démarre le serveur.

```csharp
// SECTION 1: Configuration des limites de fichiers (100 MB max)
builder.Services.Configure<FormOptions>(options => {
    options.MultipartBodyLengthLimit = 104857600;
});
builder.WebHost.ConfigureKestrel(options => {
    options.Limits.MaxRequestBodySize = 104857600;
});

// SECTION 2: Configuration SQLite
var dbPath = Path.Combine(Directory.GetCurrentDirectory(), "ragdocument.db");
builder.Services.AddDbContext<AppDbContext>(opt => opt.UseSqlite($"Data Source={dbPath}"));

// SECTION 3: Configuration JWT pour l'authentification
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options => {
        options.TokenValidationParameters = new TokenValidationParameters {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
            // ... autres validations
        };
    });

// SECTION 4: Configuration Kernel Memory (RAG)
builder.Services.AddSingleton<IKernelMemory>(sp => {
    return new KernelMemoryBuilder()
        .WithOpenAIDefaults(openAiApiKey)  // Utilise GPT pour embeddings + génération
        .WithSimpleVectorDb()               // Base vectorielle en mémoire
        .WithSimpleFileStorage()            // Stockage fichiers en mémoire
        .Build<MemoryServerless>();
});

// SECTION 5: Injection des services métier
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IOcrService, OcrService>();
builder.Services.AddScoped<ISimilarityService, SimilarityService>();
builder.Services.AddScoped<IDocumentService, DocumentService>();

// SECTION 6: Mapping des endpoints
app.MapAuthEndpoints();      // /api/auth/*
app.MapDocumentEndpoints();  // /api/documents/*
app.MapChatEndpoints();      // /api/chat/*
app.MapGraphEndpoints();     // /api/graph/*
```

---

### 📄 Models/User.cs - Modèle Utilisateur

**Rôle** : Représente un utilisateur inscrit dans le système.

```csharp
public class User
{
    public int Id { get; set; }                  // Clé primaire auto-incrémentée
    public string Email { get; set; }            // Email unique (login)
    public string PasswordHash { get; set; }     // Hash BCrypt du mot de passe
    public string Name { get; set; }             // Nom d'affichage
    public DateTime CreatedAt { get; set; }      // Date d'inscription

    // Navigation: liste des documents appartenant à l'utilisateur
    public ICollection<Document> Documents { get; set; } = new List<Document>();
}
```

---

### 📄 Models/Document.cs - Modèle Document

**Rôle** : Représente un document uploadé avec ses métadonnées et son embedding.

```csharp
public class Document
{
    public int Id { get; set; }                  // Clé primaire
    public string FileName { get; set; }         // Nom UUID sur le disque (ex: a1b2c3.pdf)
    public string OriginalFileName { get; set; } // Nom original (ex: rapport.pdf)
    public string ContentType { get; set; }      // MIME type (ex: application/pdf)
    public long FileSize { get; set; }           // Taille en bytes
    public string? MemoryDocumentId { get; set; }// ID dans Kernel Memory pour recherche RAG
    public string? EmbeddingJson { get; set; }   // Vecteur 1536 dimensions stocké en JSON
    public DateTime UploadedAt { get; set; }     // Date d'upload

    public int UserId { get; set; }              // Clé étrangère vers User
    public User User { get; set; }               // Navigation vers le propriétaire

    // Relations pour le graphe de similarité
    public ICollection<DocumentSimilarity> SimilaritiesAsSource { get; set; }
    public ICollection<DocumentSimilarity> SimilaritiesAsTarget { get; set; }
}
```

---

### 📄 Models/DocumentSimilarity.cs - Arête de Similarité

**Rôle** : Représente une arête dans le graphe de similarité entre deux documents.

```csharp
public class DocumentSimilarity
{
    public int Id { get; set; }                  // Clé primaire
    public int SourceDocumentId { get; set; }    // Document source (nœud A)
    public Document SourceDocument { get; set; } // Navigation
    public int TargetDocumentId { get; set; }    // Document cible (nœud B)
    public Document TargetDocument { get; set; } // Navigation

    /// Score entre 0 (aucune similarité) et 1 (identiques)
    public double SimilarityScore { get; set; }

    public DateTime CalculatedAt { get; set; }   // Quand le calcul a été fait
}
```

---

### 📄 Data/AppDbContext.cs - Contexte EF Core

**Rôle** : Configure Entity Framework Core, les tables et leurs relations.

```csharp
public class AppDbContext : DbContext
{
    // Déclaration des tables
    public DbSet<User> Users => Set<User>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentSimilarity> DocumentSimilarities => Set<DocumentSimilarity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Configuration User: Email unique, champs requis
        modelBuilder.Entity<User>(entity => {
            entity.HasKey(u => u.Id);
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.Email).IsRequired().HasMaxLength(256);
        });

        // Configuration Document: relation cascade avec User
        modelBuilder.Entity<Document>(entity => {
            entity.HasOne(d => d.User)
                .WithMany(u => u.Documents)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Cascade);  // Supprime docs si user supprimé
        });

        // Configuration DocumentSimilarity: index unique source+target
        modelBuilder.Entity<DocumentSimilarity>(entity => {
            entity.HasIndex(ds => new { ds.SourceDocumentId, ds.TargetDocumentId }).IsUnique();
            entity.HasOne(ds => ds.SourceDocument)
                .WithMany(d => d.SimilaritiesAsSource)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(ds => ds.TargetDocument)
                .WithMany(d => d.SimilaritiesAsTarget)
                .OnDelete(DeleteBehavior.Restrict);  // Évite cascade multiple
        });
    }
}
```

---

### 📄 DTOs/AuthDTOs.cs - Objets de Transfert Auth

**Rôle** : Records C# pour les requêtes/réponses d'authentification.

```csharp
// Requête d'inscription
public record RegisterRequest(string Email, string Password, string Name);

// Requête de connexion
public record LoginRequest(string Email, string Password);

// Réponse avec token JWT
public record AuthResponse(string Token, string Email, string Name);

// Infos utilisateur
public record UserResponse(int Id, string Email, string Name, DateTime CreatedAt);
```

---

### 📄 DTOs/DocumentDTOs.cs - Objets de Transfert Documents

**Rôle** : Records pour les documents et le chat.

```csharp
// Réponse document (sans données sensibles)
public record DocumentResponse(
    int Id,
    string FileName,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    DateTime UploadedAt
);

// Requête de question chat
public record ChatRequest(string Question);

// Réponse chat avec sources
public record ChatResponse(string Answer, IEnumerable<SourceReference> Sources);

// Source utilisée pour la réponse
public record SourceReference(string DocumentName, string Text, double Relevance);
```

---

### 📄 DTOs/GraphDTOs.cs - Objets de Transfert Graphe

**Rôle** : Records pour le graphe de similarité.

```csharp
// Nœud du graphe (un document)
public record DocumentNode(int Id, string FileName, DateTime UploadedAt);

// Arête du graphe (similarité entre 2 docs)
public record SimilarityEdge(int SourceId, int TargetId, double SimilarityScore);

// Réponse complète du graphe
public record SimilarityGraphResponse(
    IEnumerable<DocumentNode> Nodes,
    IEnumerable<SimilarityEdge> Edges
);
```

---

### 📄 Services/AuthService.cs - Service d'Authentification

**Rôle** : Génère et valide les tokens JWT.

```csharp
public interface IAuthService
{
    string GenerateToken(User user);   // Crée un JWT pour l'utilisateur
    int? ValidateToken(string token);  // Valide et extrait l'userId du token
}

public class AuthService : IAuthService
{
    /// Génère un token JWT signé avec les claims de l'utilisateur
    public string GenerateToken(User user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[] {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),  // ID utilisateur
            new Claim(ClaimTypes.Email, user.Email),                   // Email
            new Claim(ClaimTypes.Name, user.Name),                     // Nom
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())  // ID unique
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expirationMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// Valide le token et retourne l'userId, ou null si invalide
    public int? ValidateToken(string token)
    {
        try {
            tokenHandler.ValidateToken(token, validationParameters, out SecurityToken validatedToken);
            var jwtToken = (JwtSecurityToken)validatedToken;
            return int.Parse(jwtToken.Claims.First(x => x.Type == ClaimTypes.NameIdentifier).Value);
        } catch {
            return null;  // Token invalide ou expiré
        }
    }
}
```

---

### 📄 Services/DocumentService.cs - Service Documents

**Rôle** : Gère l'upload, l'indexation RAG, la recherche et la suppression des documents.

```csharp
public interface IDocumentService
{
    Task<UserDocument> UploadDocumentAsync(int userId, IFormFile file);
    Task<IEnumerable<UserDocument>> GetUserDocumentsAsync(int userId);
    Task<UserDocument?> GetDocumentByIdAsync(int userId, int documentId);
    Task<bool> DeleteDocumentAsync(int userId, int documentId);
    Task<(string Answer, IEnumerable<...> Sources)> AskQuestionAsync(int userId, string question);
}

public class DocumentService : IDocumentService
{
    /// Upload et indexe un document
    public async Task<UserDocument> UploadDocumentAsync(int userId, IFormFile file)
    {
        // 1. Générer nom unique et sauvegarder fichier
        var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
        await file.CopyToAsync(new FileStream(filePath, FileMode.Create));

        // 2. Créer entrée en base
        var document = new UserDocument { FileName = fileName, ... };

        // 3. Indexer dans Kernel Memory
        if (file.ContentType == "application/pdf") {
            // Essayer parsing standard
            await _memory.ImportDocumentAsync(filePath, documentId, tags);

            // Si échec (PDF scanné), utiliser OCR Vision
            if (!indexed) {
                var ocrText = await _ocrService.ExtractTextFromPdfAsync(filePath);
                // Indexer le texte OCR
            }
        }

        // 4. Calculer similarités avec autres documents
        await _similarityService.CalculateSimilaritiesForNewDocumentAsync(document);

        return document;
    }

    /// Pose une question et utilise RAG pour répondre
    public async Task<...> AskQuestionAsync(int userId, string question)
    {
        var filter = new MemoryFilter().ByTag("userId", userId.ToString());

        // Kernel Memory recherche dans les documents indexés et génère une réponse
        var answer = await _memory.AskAsync(question, filter: filter);

        // Extraire les sources utilisées
        var sources = answer.RelevantSources
            .SelectMany(s => s.Partitions.Select(p => (DocName, Text, Relevance)));

        return (answer.Result, sources);
    }
}
```

---

### 📄 Services/OcrService.cs - Service OCR

**Rôle** : Extrait le texte des PDFs scannés via GPT-4 Vision.

```csharp
public interface IOcrService
{
    Task<string> ExtractTextFromPdfAsync(string filePath);
}

public class OcrService : IOcrService
{
    /// Extrait le texte d'un PDF, avec fallback OCR si parsing échoue
    public async Task<string> ExtractTextFromPdfAsync(string filePath)
    {
        // 1. Essayer extraction texte standard
        var text = await TryExtractTextWithParsingAsync(filePath);
        if (text.Length >= 50) return text;

        // 2. Fallback: convertir pages en images et envoyer à GPT-4 Vision
        return await ExtractTextWithVisionAsync(filePath);
    }

    /// Utilise GPT-4 Vision pour OCR
    private async Task<string> ExtractTextWithVisionAsync(string filePath)
    {
        var pageCount = PDFtoImage.Conversion.GetPageCount(filePath);
        var maxPages = Math.Min(pageCount, 10);  // Limite à 10 pages

        for (int i = 0; i < maxPages; i++) {
            // Convertir page en PNG
            PDFtoImage.Conversion.SavePng(imageStream, filePath, page: i);
            var base64Image = Convert.ToBase64String(imageStream.ToArray());

            // Envoyer à GPT-4 Vision
            var messages = new List<ChatMessage> {
                new SystemChatMessage("Tu es un assistant OCR. Extrais tout le texte visible."),
                new UserChatMessage(
                    ChatMessageContentPart.CreateTextPart("Extrais le texte:"),
                    ChatMessageContentPart.CreateImagePart(imageBytes, "image/png")
                )
            };

            var response = await chatClient.CompleteChatAsync(messages);
            extractedTexts.Add(response.Value.Content[0].Text);
        }

        return string.Join("\n\n", extractedTexts);
    }
}
```

---

### 📄 Services/SimilarityService.cs - Service Similarité

**Rôle** : Calcule les similarités entre documents via embeddings et cosine similarity.

```csharp
public interface ISimilarityService
{
    Task CalculateSimilaritiesForNewDocumentAsync(UserDocument newDocument);
    Task RecalculateSimilaritiesForDocumentAsync(int userId, int documentId);
    Task RecalculateAllSimilaritiesAsync(int userId);
    Task<SimilarityGraphResponse> GetSimilarityGraphAsync(int userId);
}

public class SimilarityService : ISimilarityService
{
    private readonly EmbeddingClient _embeddingClient;  // OpenAI text-embedding-3-small
    private const double MinimumSimilarityThreshold = 0.1;

    /// Calcule les similarités entre un nouveau document et tous les autres
    public async Task CalculateSimilaritiesForNewDocumentAsync(UserDocument newDocument)
    {
        // 1. S'assurer que le document a un embedding
        await EnsureDocumentHasEmbeddingAsync(newDocument);

        // 2. Comparer avec chaque autre document
        foreach (var otherDoc in otherDocuments) {
            var similarity = CalculateCosineSimilarity(newDocEmbedding, otherEmbedding);

            if (similarity >= MinimumSimilarityThreshold) {
                _dbContext.DocumentSimilarities.Add(new DocumentSimilarity {
                    SourceDocumentId = newDocument.Id,
                    TargetDocumentId = otherDoc.Id,
                    SimilarityScore = similarity
                });
            }
        }
    }

    /// Génère l'embedding pour un document s'il n'existe pas
    private async Task EnsureDocumentHasEmbeddingAsync(UserDocument document)
    {
        if (!string.IsNullOrEmpty(document.EmbeddingJson)) return;

        // Récupérer le texte depuis Kernel Memory
        var searchResults = await _memory.SearchAsync("Summarize the content", filter);
        var textContent = string.Join("\n", searchResults.Results.SelectMany(...));

        // Générer l'embedding via OpenAI
        var response = await _embeddingClient.GenerateEmbeddingAsync(textContent);
        var embedding = response.Value.ToFloats().ToArray();  // 1536 dimensions

        // Stocker en JSON en base
        document.EmbeddingJson = JsonSerializer.Serialize(embedding);
        await _dbContext.SaveChangesAsync();
    }

    /// Calcule la similarité cosinus entre deux vecteurs
    private static double CalculateCosineSimilarity(float[] a, float[] b)
    {
        double dotProduct = 0, normA = 0, normB = 0;
        for (int i = 0; i < a.Length; i++) {
            dotProduct += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }
        // Normalise entre 0 et 1
        var similarity = dotProduct / (Math.Sqrt(normA) * Math.Sqrt(normB));
        return (similarity + 1) / 2;
    }
}
```

---

### 📄 Endpoints/AuthEndpoints.cs - Routes Auth

**Rôle** : Définit les routes d'authentification.

```csharp
public static void MapAuthEndpoints(this WebApplication app)
{
    var auth = app.MapGroup("/api/auth").WithTags("Authentication");

    // POST /api/auth/register - Inscription
    auth.MapPost("/register", async (RegisterRequest request, AppDbContext db, IAuthService authService) => {
        // Vérifier email unique
        if (await db.Users.AnyAsync(u => u.Email == request.Email))
            return Results.BadRequest(new { error = "Email already registered" });

        // Hasher le mot de passe avec BCrypt
        var user = new User {
            Email = request.Email.ToLowerInvariant(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Name = request.Name
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = authService.GenerateToken(user);
        return Results.Created($"/api/users/{user.Id}", new AuthResponse(token, user.Email, user.Name));
    });

    // POST /api/auth/login - Connexion
    auth.MapPost("/login", async (LoginRequest request, AppDbContext db, IAuthService authService) => {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == request.Email.ToLowerInvariant());

        // Vérifier mot de passe
        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return Results.Unauthorized();

        var token = authService.GenerateToken(user);
        return Results.Ok(new AuthResponse(token, user.Email, user.Name));
    });

    // GET /api/auth/me - Utilisateur actuel (protégé)
    auth.MapGet("/me", async (HttpContext context, AppDbContext db) => {
        var userId = GetUserIdFromClaims(context);
        var user = await db.Users.FindAsync(userId);
        return Results.Ok(new UserResponse(user.Id, user.Email, user.Name, user.CreatedAt));
    }).RequireAuthorization();
}
```

---

### 📄 Endpoints/DocumentEndpoints.cs - Routes Documents

**Rôle** : Upload, liste, télécharge et supprime les documents.

```csharp
public static void MapDocumentEndpoints(this WebApplication app)
{
    var documents = app.MapGroup("/api/documents").RequireAuthorization();

    // POST /api/documents/upload - Upload fichier
    documents.MapPost("/upload", async (HttpContext context, IFormFile file, IDocumentService docService) => {
        // Vérifier type MIME autorisé
        var allowedTypes = new[] { "application/pdf", "text/plain", "application/msword", ... };
        if (!allowedTypes.Contains(file.ContentType))
            return Results.BadRequest(new { error = "File type not allowed" });

        var document = await docService.UploadDocumentAsync(userId, file);
        return Results.Created($"/api/documents/{document.Id}", new DocumentResponse(...));
    });

    // GET /api/documents - Liste des documents
    documents.MapGet("/", async (HttpContext context, IDocumentService docService) => {
        var docs = await docService.GetUserDocumentsAsync(userId);
        return Results.Ok(docs.Select(d => new DocumentResponse(...)));
    });

    // GET /api/documents/{id}/download - Télécharger fichier
    documents.MapGet("/{id:int}/download", async (int id, HttpContext context, IDocumentService docService) => {
        var document = await docService.GetDocumentByIdAsync(userId, id);
        var fileBytes = await File.ReadAllBytesAsync(filePath);
        return Results.File(fileBytes, document.ContentType, document.OriginalFileName);
    });

    // DELETE /api/documents/{id} - Supprimer
    documents.MapDelete("/{id:int}", async (int id, HttpContext context, IDocumentService docService) => {
        var success = await docService.DeleteDocumentAsync(userId, id);
        return success ? Results.NoContent() : Results.NotFound();
    });
}
```

---

### 📄 Endpoints/ChatEndpoints.cs - Routes Chat

**Rôle** : Permet de poser des questions sur les documents.

```csharp
public static void MapChatEndpoints(this WebApplication app)
{
    var chat = app.MapGroup("/api/chat").RequireAuthorization();

    // POST /api/chat/ask - Poser une question
    chat.MapPost("/ask", async (ChatRequest request, HttpContext context, IDocumentService docService) => {
        if (string.IsNullOrWhiteSpace(request.Question))
            return Results.BadRequest(new { error = "Question is required" });

        // Utilise RAG pour générer une réponse basée sur les documents
        var (answer, sources) = await docService.AskQuestionAsync(userId, request.Question);

        return Results.Ok(new ChatResponse(
            answer,
            sources.Select(s => new SourceReference(s.DocName, s.Text, s.Relevance))
        ));
    });
}
```

---

### 📄 Endpoints/GraphEndpoints.cs - Routes Graphe

**Rôle** : Récupère et recalcule le graphe de similarité.

```csharp
public static void MapGraphEndpoints(this WebApplication app)
{
    var graph = app.MapGroup("/api/graph").RequireAuthorization();

    // GET /api/graph/similarity - Récupérer le graphe
    graph.MapGet("/similarity", async (HttpContext context, ISimilarityService simService) => {
        var graphData = await simService.GetSimilarityGraphAsync(userId);
        return Results.Ok(graphData);  // { nodes: [...], edges: [...] }
    });

    // POST /api/graph/recalculate/{documentId} - Recalculer pour un document
    graph.MapPost("/recalculate/{documentId:int}", async (int documentId, HttpContext context, ISimilarityService simService) => {
        await simService.RecalculateSimilaritiesForDocumentAsync(userId, documentId);
        return Results.Ok(new { message = "Similarités recalculées" });
    });

    // POST /api/graph/recalculate-all - Recalculer tout
    graph.MapPost("/recalculate-all", async (HttpContext context, ISimilarityService simService) => {
        await simService.RecalculateAllSimilaritiesAsync(userId);
        return Results.Ok(new { message = "Toutes les similarités recalculées" });
    });
}
```

---

## Flux d'Utilisation

### Flux: Upload de Document

```mermaid
sequenceDiagram
    actor User
    participant Frontend
    participant API as DocumentEndpoints
    participant DocSvc as DocumentService
    participant OCR as OcrService
    participant KM as Kernel Memory
    participant Sim as SimilarityService
    participant DB as SQLite
    participant OpenAI

    User->>Frontend: Sélectionne fichier
    Frontend->>API: POST /api/documents/upload
    API->>DocSvc: UploadDocumentAsync(userId, file)

    DocSvc->>DocSvc: Sauvegarde fichier sur disque
    DocSvc->>DB: INSERT Document

    alt PDF Standard
        DocSvc->>KM: ImportDocumentAsync()
        KM->>OpenAI: Crée embeddings
        KM-->>DocSvc: documentId
    else PDF Scanné (OCR nécessaire)
        DocSvc->>OCR: ExtractTextFromPdfAsync()
        OCR->>OCR: Convertit pages en images
        OCR->>OpenAI: GPT-4 Vision OCR
        OpenAI-->>OCR: Texte extrait
        OCR-->>DocSvc: texte OCR
        DocSvc->>KM: ImportDocumentAsync(texte)
    end

    DocSvc->>Sim: CalculateSimilaritiesForNewDocumentAsync()
    Sim->>OpenAI: GenerateEmbeddingAsync()
    OpenAI-->>Sim: Vecteur 1536D
    Sim->>DB: UPDATE Document.EmbeddingJson
    Sim->>Sim: CalculateCosineSimilarity()
    Sim->>DB: INSERT DocumentSimilarities

    DocSvc-->>API: Document créé
    API-->>Frontend: 201 Created
    Frontend-->>User: Affiche document
```

### Flux: Poser une Question (RAG)

```mermaid
sequenceDiagram
    actor User
    participant Frontend
    participant API as ChatEndpoints
    participant DocSvc as DocumentService
    participant KM as Kernel Memory
    participant OpenAI

    User->>Frontend: Tape question
    Frontend->>API: POST /api/chat/ask {question}
    API->>DocSvc: AskQuestionAsync(userId, question)

    DocSvc->>KM: AskAsync(question, filter=userId)

    Note over KM: 1. Recherche vectorielle
    KM->>OpenAI: Embedding de la question
    OpenAI-->>KM: Vecteur question
    KM->>KM: Recherche documents similaires

    Note over KM: 2. Génération réponse
    KM->>OpenAI: GPT-4 avec contexte docs
    OpenAI-->>KM: Réponse générée

    KM-->>DocSvc: {Result, RelevantSources}
    DocSvc-->>API: (answer, sources)
    API-->>Frontend: ChatResponse
    Frontend-->>User: Affiche réponse + sources
```

---

## Architecture IA / RAG

```mermaid
flowchart TB
    subgraph "1. INGESTION"
        UPLOAD[📄 Upload Document]
        PARSE[📝 Parsing/OCR]
        CHUNK[✂️ Chunking]
        EMB1[🔢 Embeddings]
        STORE[💾 Stockage]
    end

    subgraph "2. RETRIEVAL"
        QUERY[❓ Question User]
        EMB2[🔢 Embedding Question]
        SEARCH[🔍 Recherche Vectorielle]
        RANK[📊 Ranking]
    end

    subgraph "3. GENERATION"
        CONTEXT[📋 Contexte]
        PROMPT[📝 Prompt Engineering]
        LLM[🤖 GPT-4]
        ANSWER[💬 Réponse]
    end

    UPLOAD --> PARSE
    PARSE --> CHUNK
    CHUNK --> EMB1
    EMB1 --> STORE

    QUERY --> EMB2
    EMB2 --> SEARCH
    SEARCH --> RANK
    RANK --> CONTEXT

    CONTEXT --> PROMPT
    PROMPT --> LLM
    LLM --> ANSWER

    subgraph "OpenAI APIs"
        EMB_API[text-embedding-3-small]
        GPT_API[gpt-4o]
        VIS_API[gpt-4o Vision]
    end

    EMB1 -.-> EMB_API
    EMB2 -.-> EMB_API
    LLM -.-> GPT_API
    PARSE -.-> VIS_API

    style UPLOAD fill:#00d2ff
    style ANSWER fill:#2ed573
    style LLM fill:#ff6b6b
```

### Détail du Processus RAG

```mermaid
graph LR
    subgraph "Kernel Memory"
        A[Document PDF] --> B[Parser]
        B --> C[Chunks 500 tokens]
        C --> D[OpenAI Embeddings]
        D --> E[Vector DB]
    end

    subgraph "Question Answering"
        F[Question] --> G[Embedding Question]
        G --> H[Cosine Similarity]
        E --> H
        H --> I[Top K Chunks]
        I --> J[Prompt + Contexte]
        J --> K[GPT-4]
        K --> L[Réponse]
    end

    style E fill:#ff6b6b
    style K fill:#00d2ff
```

### Calcul de Similarité entre Documents

```mermaid
flowchart LR
    subgraph "Document A"
        A1[Texte A] --> A2[Embedding A<br/>1536 dimensions]
    end

    subgraph "Document B"
        B1[Texte B] --> B2[Embedding B<br/>1536 dimensions]
    end

    subgraph "Cosine Similarity"
        A2 --> COS[cos θ = A·B / ||A||×||B||]
        B2 --> COS
        COS --> SCORE[Score 0.0 - 1.0]
    end

    SCORE --> |>0.8| HIGH[🟢 Très similaire]
    SCORE --> |0.5-0.8| MED[🟡 Moyennement similaire]
    SCORE --> |<0.5| LOW[🔴 Peu similaire]

    style COS fill:#ff6b6b
    style HIGH fill:#2ed573
```

---

## Schéma des API

```mermaid
graph TB
    subgraph "API REST"
        subgraph "Auth /api/auth"
            POST_REG[POST /register]
            POST_LOG[POST /login]
            GET_ME[GET /me 🔒]
        end

        subgraph "Documents /api/documents 🔒"
            POST_UP[POST /upload]
            GET_LIST[GET /]
            GET_DL[GET /{id}/download]
            DEL_DOC[DELETE /{id}]
        end

        subgraph "Chat /api/chat 🔒"
            POST_ASK[POST /ask]
        end

        subgraph "Graph /api/graph 🔒"
            GET_SIM[GET /similarity]
            POST_REC[POST /recalculate/{id}]
            POST_ALL[POST /recalculate-all]
        end
    end

    style POST_REG fill:#2ed573
    style POST_LOG fill:#2ed573
    style POST_UP fill:#00d2ff
    style POST_ASK fill:#ff6b6b
```

### Tableau des Endpoints

| Méthode | Route                          | Auth | Description       |
| ------- | ------------------------------ | ---- | ----------------- |
| POST    | `/api/auth/register`           | ❌   | Inscription       |
| POST    | `/api/auth/login`              | ❌   | Connexion         |
| GET     | `/api/auth/me`                 | ✅   | Infos utilisateur |
| POST    | `/api/documents/upload`        | ✅   | Upload document   |
| GET     | `/api/documents`               | ✅   | Liste documents   |
| GET     | `/api/documents/{id}/download` | ✅   | Télécharger       |
| DELETE  | `/api/documents/{id}`          | ✅   | Supprimer         |
| POST    | `/api/chat/ask`                | ✅   | Poser question    |
| GET     | `/api/graph/similarity`        | ✅   | Graphe similarité |
| POST    | `/api/graph/recalculate-all`   | ✅   | Recalculer tout   |

---

## Diagrammes de Séquence

### Authentification Complète

```mermaid
sequenceDiagram
    actor User
    participant Frontend
    participant API as AuthEndpoints
    participant DB as SQLite
    participant JWT as AuthService

    Note over User,JWT: 📝 INSCRIPTION
    User->>Frontend: Remplit formulaire
    Frontend->>API: POST /register {email, password, name}
    API->>DB: SELECT WHERE email = ?
    alt Email existe
        API-->>Frontend: 400 Email already registered
    else Email disponible
        API->>API: BCrypt.HashPassword(password)
        API->>DB: INSERT User
        API->>JWT: GenerateToken(user)
        JWT-->>API: eyJhbGc...
        API-->>Frontend: 201 {token, email, name}
        Frontend->>Frontend: localStorage.setItem('token', token)
    end

    Note over User,JWT: 🔐 CONNEXION
    User->>Frontend: Email + Mot de passe
    Frontend->>API: POST /login {email, password}
    API->>DB: SELECT WHERE email = ?
    alt User non trouvé
        API-->>Frontend: 401 Unauthorized
    else User trouvé
        API->>API: BCrypt.Verify(password, hash)
        alt Mot de passe incorrect
            API-->>Frontend: 401 Unauthorized
        else Mot de passe correct
            API->>JWT: GenerateToken(user)
            JWT-->>API: eyJhbGc...
            API-->>Frontend: 200 {token, email, name}
        end
    end
```

---

## Diagramme de Composants

```mermaid
C4Component
    title Diagramme de Composants - RAG Document App

    Container_Boundary(frontend, "Frontend") {
        Component(ui, "SPA", "HTML/JS/CSS", "Interface utilisateur")
        Component(visjs, "vis.js", "Lib", "Visualisation graphe")
    }

    Container_Boundary(backend, "Backend ASP.NET Core") {
        Component(auth_ep, "AuthEndpoints", "Minimal API", "Routes auth")
        Component(doc_ep, "DocumentEndpoints", "Minimal API", "Routes docs")
        Component(chat_ep, "ChatEndpoints", "Minimal API", "Routes chat")
        Component(graph_ep, "GraphEndpoints", "Minimal API", "Routes graphe")

        Component(auth_svc, "AuthService", "Service", "JWT")
        Component(doc_svc, "DocumentService", "Service", "Docs + RAG")
        Component(sim_svc, "SimilarityService", "Service", "Similarités")
        Component(ocr_svc, "OcrService", "Service", "OCR Vision")

        Component(km, "Kernel Memory", "Lib", "RAG Engine")
        Component(ef, "EF Core", "ORM", "Data access")
    }

    Container_Boundary(storage, "Stockage") {
        ComponentDb(sqlite, "SQLite", "DB", "ragdocument.db")
        Component(files, "Uploads/", "FS", "Fichiers")
    }

    Container_Boundary(external, "Services Externes") {
        Component(openai, "OpenAI API", "API", "GPT-4, Embeddings, Vision")
    }

    Rel(ui, auth_ep, "HTTP")
    Rel(ui, doc_ep, "HTTP")
    Rel(ui, chat_ep, "HTTP")
    Rel(ui, graph_ep, "HTTP")
    Rel(visjs, graph_ep, "HTTP")

    Rel(auth_ep, auth_svc, "")
    Rel(doc_ep, doc_svc, "")
    Rel(chat_ep, doc_svc, "")
    Rel(graph_ep, sim_svc, "")

    Rel(doc_svc, sim_svc, "")
    Rel(doc_svc, ocr_svc, "")
    Rel(doc_svc, km, "")
    Rel(sim_svc, km, "")

    Rel(auth_svc, ef, "")
    Rel(doc_svc, ef, "")
    Rel(sim_svc, ef, "")

    Rel(ef, sqlite, "")
    Rel(doc_svc, files, "")

    Rel(km, openai, "")
    Rel(sim_svc, openai, "")
    Rel(ocr_svc, openai, "")
```

---

## Diagramme de Déploiement

```mermaid
graph TB
    subgraph "Client"
        BROWSER[🌐 Navigateur Web]
    end

    subgraph "Serveur"
        subgraph "Kestrel Server"
            ASPNET[ASP.NET Core<br/>:5172]
            STATIC[Static Files<br/>wwwroot/]
        end

        subgraph "Stockage Local"
            SQLITE[(SQLite<br/>ragdocument.db)]
            UPLOADS[📁 Uploads/]
        end
    end

    subgraph "Cloud - OpenAI"
        GPT4[GPT-4o]
        EMB[text-embedding-3-small]
        VISION[GPT-4o Vision]
    end

    BROWSER <-->|HTTP/HTTPS| ASPNET
    BROWSER <-->|HTTP| STATIC
    ASPNET <--> SQLITE
    ASPNET <--> UPLOADS
    ASPNET <-->|HTTPS API| GPT4
    ASPNET <-->|HTTPS API| EMB
    ASPNET <-->|HTTPS API| VISION

    style BROWSER fill:#00d2ff
    style ASPNET fill:#512bd4
    style GPT4 fill:#74aa9c
```

---

## Résumé

Cette application est un **système RAG complet** qui permet de :

1. **Gérer des utilisateurs** avec authentification JWT sécurisée (BCrypt)
2. **Uploader des documents** de différents formats avec OCR automatique pour les PDFs scannés
3. **Indexer le contenu** dans Kernel Memory pour recherche sémantique
4. **Poser des questions** en langage naturel avec génération de réponses contextuelles
5. **Visualiser les similarités** entre documents sous forme de graphe interactif
6. **Calculer des embeddings** et les stocker pour persistance

### Points Clés Techniques

| Aspect         | Implémentation                        |
| -------------- | ------------------------------------- |
| **Auth**       | JWT HS256 + BCrypt                    |
| **ORM**        | Entity Framework Core + SQLite        |
| **RAG**        | Microsoft Kernel Memory               |
| **Embeddings** | OpenAI text-embedding-3-small (1536D) |
| **Chat**       | OpenAI GPT-4o                         |
| **OCR**        | GPT-4o Vision + PDFtoImage            |
| **Similarité** | Cosine Similarity                     |
| **Graphe**     | vis.js Network                        |
