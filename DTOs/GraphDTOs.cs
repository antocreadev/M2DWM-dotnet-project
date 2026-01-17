namespace projet_net.DTOs;

public record DocumentNode(
    int Id,
    string FileName,
    DateTime UploadedAt
);

public record SimilarityEdge(
    int SourceId,
    int TargetId,
    double SimilarityScore
);

public record SimilarityGraphResponse(
    IEnumerable<DocumentNode> Nodes,
    IEnumerable<SimilarityEdge> Edges
);
