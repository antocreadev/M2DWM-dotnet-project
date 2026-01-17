# RAG Document API

API ASP.NET Core pour la gestion de documents avec RAG (Retrieval Augmented Generation) et graphe de similarité.

## Fonctionnalités

- 🔐 **Authentification JWT** - Inscription et connexion sécurisées
- 📄 **Upload de documents** - Support PDF, Word, TXT, Markdown, HTML
- 🤖 **Chatbot RAG** - Posez des questions sur vos documents avec Kernel Memory
- 📊 **Graphe de similarité** - Visualisez les relations entre vos documents

## Configuration

### 1. Clé API OpenAI

Pour utiliser les fonctionnalités RAG, vous devez configurer votre clé API OpenAI.

**Option 1 : Dans `appsettings.json`**

```json
{
  "OpenAI": {
    "ApiKey": "sk-your-openai-api-key"
  }
}
```

**Option 2 : Variable d'environnement**

```bash
export OpenAI__ApiKey="sk-your-openai-api-key"
```

### 2. Lancement

```bash
dotnet run
```

L'API sera disponible sur http://localhost:5172

## Endpoints API

### 🔐 Authentification (`/api/auth`)

| Méthode | Endpoint             | Description                                  |
| ------- | -------------------- | -------------------------------------------- |
| POST    | `/api/auth/register` | Créer un compte                              |
| POST    | `/api/auth/login`    | Se connecter                                 |
| GET     | `/api/auth/me`       | Obtenir l'utilisateur courant (auth requise) |

**Exemple d'inscription :**

```bash
curl -X POST http://localhost:5172/api/auth/register \
  -H "Content-Type: application/json" \
  -d '{"email": "user@example.com", "password": "password123", "name": "John Doe"}'
```

**Réponse :**

```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "email": "user@example.com",
  "name": "John Doe"
}
```

### 📄 Documents (`/api/documents`) - Auth requise

| Méthode | Endpoint                | Description            |
| ------- | ----------------------- | ---------------------- |
| POST    | `/api/documents/upload` | Téléverser un document |
| GET     | `/api/documents`        | Lister ses documents   |
| DELETE  | `/api/documents/{id}`   | Supprimer un document  |

**Exemple d'upload :**

```bash
curl -X POST http://localhost:5172/api/documents/upload \
  -H "Authorization: Bearer YOUR_JWT_TOKEN" \
  -F "file=@/path/to/document.pdf"
```

### 🤖 Chat RAG (`/api/chat`) - Auth requise

| Méthode | Endpoint        | Description                          |
| ------- | --------------- | ------------------------------------ |
| POST    | `/api/chat/ask` | Poser une question sur vos documents |

**Exemple de question :**

```bash
curl -X POST http://localhost:5172/api/chat/ask \
  -H "Authorization: Bearer YOUR_JWT_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"question": "Quel est le résumé du document ?"}'
```

**Réponse :**

```json
{
  "answer": "Le document traite de...",
  "sources": [
    {
      "documentName": "document.pdf",
      "text": "Extrait pertinent...",
      "relevance": 0.85
    }
  ]
}
```

### 📊 Graphe de similarité (`/api/graph`) - Auth requise

| Méthode | Endpoint                | Description                     |
| ------- | ----------------------- | ------------------------------- |
| GET     | `/api/graph/similarity` | Obtenir le graphe de similarité |

**Exemple :**

```bash
curl http://localhost:5172/api/graph/similarity \
  -H "Authorization: Bearer YOUR_JWT_TOKEN"
```

**Réponse :**

```json
{
  "nodes": [
    {
      "id": 1,
      "fileName": "document1.pdf",
      "uploadedAt": "2024-01-01T00:00:00Z"
    },
    {
      "id": 2,
      "fileName": "document2.pdf",
      "uploadedAt": "2024-01-02T00:00:00Z"
    }
  ],
  "edges": [{ "sourceId": 1, "targetId": 2, "similarityScore": 0.75 }]
}
```

## Swagger UI

Accédez à la documentation interactive : http://localhost:5172/swagger

## Architecture

```
projet-net/
├── Data/
│   └── AppDbContext.cs          # Contexte Entity Framework
├── DTOs/
│   ├── AuthDTOs.cs              # DTOs pour l'authentification
│   ├── DocumentDTOs.cs          # DTOs pour les documents
│   └── GraphDTOs.cs             # DTOs pour le graphe
├── Endpoints/
│   ├── AuthEndpoints.cs         # Routes d'authentification
│   ├── ChatEndpoints.cs         # Routes du chatbot
│   ├── DocumentEndpoints.cs     # Routes des documents
│   └── GraphEndpoints.cs        # Routes du graphe
├── Models/
│   ├── User.cs                  # Modèle utilisateur
│   ├── Document.cs              # Modèle document
│   └── DocumentSimilarity.cs    # Modèle arête du graphe
├── Services/
│   ├── AuthService.cs           # Service JWT
│   ├── DocumentService.cs       # Service documents + RAG
│   └── SimilarityService.cs     # Service graphe de similarité
├── Program.cs                   # Point d'entrée
└── appsettings.json             # Configuration
```

## Technologies utilisées

- **ASP.NET Core 10** - Framework web
- **Entity Framework Core** - ORM (In-Memory DB pour le développement)
- **Microsoft Kernel Memory** - RAG et indexation de documents
- **OpenAI** - Embeddings et génération de réponses
- **JWT** - Authentification
- **NSwag** - Documentation OpenAPI/Swagger

## Graphe de similarité

Lorsqu'un document est uploadé, le système :

1. Indexe le document dans Kernel Memory
2. Calcule la similarité sémantique avec tous les autres documents de l'utilisateur
3. Crée des arêtes dans le graphe pour les paires ayant un score de similarité > 0.1

Le score de similarité est compris entre 0 (aucune similarité) et 1 (documents identiques).
# M2DWM-dotnet-project
