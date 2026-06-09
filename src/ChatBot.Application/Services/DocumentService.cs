using ChatBot.Application.DTOs;
using ChatBot.Application.Interfaces;
using ChatBot.Domain.Entities;
using ChatBot.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ChatBot.Application.Services;

public class DocumentService : IDocumentService
{
    private readonly IDocumentRepository _repo;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DocumentService> _logger;

    public DocumentService(
        IDocumentRepository repo,
        IServiceScopeFactory scopeFactory,
        ILogger<DocumentService> logger)
    {
        _repo = repo;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<DocumentUploadResponse> UploadAsync(UploadFileRequest file, string userId, CancellationToken ct = default)
    {
        var allowed = new[] { "application/pdf", "text/plain" };
        if (!allowed.Contains(file.ContentType.ToLower()))
            throw new InvalidOperationException("Only PDF and TXT files are supported.");

        if (file.SizeBytes > 50 * 1024 * 1024)
            throw new InvalidOperationException("File size must not exceed 50 MB.");

        var document = new Document
        {
            FileName = file.FileName,
            ContentType = file.ContentType,
            FileSizeBytes = file.SizeBytes,
            UploadedByUserId = userId,
            Status = DocumentStatus.Processing
        };

        await _repo.AddAsync(document, ct);

        // Fire-and-forget background indexing. It runs in its OWN DI scope (not the
        // request's, which is disposed once we return the 202) and must NOT use the
        // request's cancellation token.
        var documentId = document.Id;
        var content = file.Content;
        _ = Task.Run(() => ProcessDocumentAsync(documentId, content), CancellationToken.None);

        return new DocumentUploadResponse(document.Id, document.Status.ToString(), "Document uploaded and queued for indexing.");
    }

    private async Task ProcessDocumentAsync(Guid documentId, Stream content)
    {
        // Create a fresh scope so we get our own DbContext + Azure clients that
        // outlive the originating HTTP request.
        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var blob = sp.GetRequiredService<IBlobStorageService>();
        var search = sp.GetRequiredService<ISearchService>();
        var ai = sp.GetRequiredService<IAIService>();
        var repo = sp.GetRequiredService<IDocumentRepository>();
        var processor = sp.GetRequiredService<IDocumentProcessor>();

        var document = await repo.GetByIdAsync(documentId, CancellationToken.None);
        if (document is null)
        {
            _logger.LogWarning("Document {DocumentId} not found for processing", documentId);
            await content.DisposeAsync();
            return;
        }

        try
        {
            var blobName = $"{document.Id}/{document.FileName}";
            var blobUri = await blob.UploadAsync(content, blobName, document.ContentType, CancellationToken.None);
            document.BlobUri = blobUri;

            var downloaded = await blob.DownloadAsync(blobName, CancellationToken.None);
            var rawChunks = processor.ExtractChunks(downloaded, document.ContentType);

            var indexChunks = new List<DocumentChunk>();
            foreach (var (text, idx) in rawChunks.Select((t, i) => (t, i)))
            {
                var embedding = await ai.GetEmbeddingAsync(text, CancellationToken.None);
                indexChunks.Add(new DocumentChunk(
                    $"{document.Id}-{idx}",
                    document.Id.ToString(),
                    document.FileName,
                    text,
                    embedding));
            }

            await search.IndexChunksAsync(indexChunks, CancellationToken.None);
            document.ChunkCount = indexChunks.Count;
            document.Status = DocumentStatus.Indexed;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process document {DocumentId}", document.Id);
            document.Status = DocumentStatus.Failed;
            document.ErrorMessage = ex.Message;
        }
        finally
        {
            document.UpdatedAt = DateTime.UtcNow;
            await repo.UpdateAsync(document, CancellationToken.None);
            await content.DisposeAsync();
        }
    }

    public async Task<IReadOnlyList<DocumentDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        var docs = await _repo.GetByUserAsync(userId, ct);
        return docs.Select(MapToDto).ToList().AsReadOnly();
    }

    public async Task<DocumentDto?> GetAsync(Guid documentId, string userId, CancellationToken ct = default)
    {
        var doc = await _repo.GetByIdAsync(documentId, ct);
        if (doc == null || doc.UploadedByUserId != userId) return null;
        return MapToDto(doc);
    }

    private static DocumentDto MapToDto(Document d) =>
        new(d.Id, d.FileName, d.ContentType, d.FileSizeBytes, d.Status.ToString(), d.ChunkCount, d.CreatedAt);
}
