namespace projet_net.DTOs;

public record DocumentResponse(
    int Id,
    string FileName,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    DateTime UploadedAt
);

public record ChatRequest(string Question);
public record ChatResponse(string Answer, IEnumerable<SourceReference> Sources);
public record SourceReference(string DocumentName, string Text, double Relevance);
