namespace ChatBot.Domain.Interfaces;

public interface IBlobStorageService
{
    Task<string> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default);
    Task<Stream> DownloadAsync(string blobName, CancellationToken ct = default);
    Task DeleteAsync(string blobName, CancellationToken ct = default);
}
