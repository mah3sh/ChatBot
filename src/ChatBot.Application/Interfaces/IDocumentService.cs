using ChatBot.Application.DTOs;

namespace ChatBot.Application.Interfaces;

public record UploadFileRequest(Stream Content, string FileName, string ContentType, long SizeBytes);

public interface IDocumentService
{
    Task<DocumentUploadResponse> UploadAsync(UploadFileRequest file, string userId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<DocumentDto?> GetAsync(Guid documentId, string userId, CancellationToken ct = default);
}
