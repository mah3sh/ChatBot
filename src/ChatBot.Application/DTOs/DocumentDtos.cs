namespace ChatBot.Application.DTOs;

public record DocumentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long FileSizeBytes,
    string Status,
    int ChunkCount,
    DateTime CreatedAt);

public record DocumentUploadResponse(Guid DocumentId, string Status, string Message);
