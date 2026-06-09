namespace ChatBot.Domain.Interfaces;

public record SearchChunk(string Id, string DocumentId, string Content, double Score);

public interface ISearchService
{
    Task IndexChunksAsync(IEnumerable<DocumentChunk> chunks, CancellationToken ct = default);
    Task<IReadOnlyList<SearchChunk>> SearchAsync(float[] queryEmbedding, int topK = 5, CancellationToken ct = default);
    Task DeleteDocumentChunksAsync(string documentId, CancellationToken ct = default);
}

public record DocumentChunk(string Id, string DocumentId, string DocumentName, string Content, float[] Embedding);
