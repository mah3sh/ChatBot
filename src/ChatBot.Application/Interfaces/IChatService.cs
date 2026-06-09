using ChatBot.Application.DTOs;

namespace ChatBot.Application.Interfaces;

public interface IChatService
{
    IAsyncEnumerable<string> StreamAnswerAsync(ChatRequest request, string userId, CancellationToken ct = default);
    Task<ChatResponse> GetAnswerAsync(ChatRequest request, string userId, CancellationToken ct = default);
    Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(string userId, CancellationToken ct = default);
    Task<ConversationDto?> GetConversationAsync(Guid conversationId, string userId, CancellationToken ct = default);
}
