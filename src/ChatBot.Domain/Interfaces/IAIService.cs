namespace ChatBot.Domain.Interfaces;

public record ChatMessage(string Role, string Content);

public interface IAIService
{
    Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct = default);
    IAsyncEnumerable<string> StreamChatAsync(IEnumerable<ChatMessage> messages, CancellationToken ct = default);
}
