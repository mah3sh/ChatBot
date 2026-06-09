using ChatBot.Domain.Entities;

namespace ChatBot.Domain.Interfaces;

public interface IConversationRepository
{
    Task<Conversation> CreateAsync(Conversation conversation, CancellationToken ct = default);
    Task<Conversation?> GetByIdAsync(Guid id, string userId, CancellationToken ct = default);
    Task<IReadOnlyList<Conversation>> GetByUserAsync(string userId, CancellationToken ct = default);
    Task AddMessageAsync(Message message, CancellationToken ct = default);
    Task UpdateConversationTitleAsync(Guid id, string title, CancellationToken ct = default);
}
