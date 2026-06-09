using ChatBot.Domain.Entities;
using ChatBot.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChatBot.Infrastructure.Data;

public class ConversationRepository : IConversationRepository
{
    private readonly AppDbContext _db;

    public ConversationRepository(AppDbContext db) => _db = db;

    public async Task<Conversation> CreateAsync(Conversation conversation, CancellationToken ct = default)
    {
        _db.Conversations.Add(conversation);
        await _db.SaveChangesAsync(ct);
        return conversation;
    }

    public Task<Conversation?> GetByIdAsync(Guid id, string userId, CancellationToken ct = default) =>
        _db.Conversations
            .Include(c => c.Messages)
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);

    public async Task<IReadOnlyList<Conversation>> GetByUserAsync(string userId, CancellationToken ct = default) =>
        await _db.Conversations
            .Include(c => c.Messages)
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync(ct);

    public async Task AddMessageAsync(Message message, CancellationToken ct = default)
    {
        _db.Messages.Add(message);
        await _db.SaveChangesAsync(ct);

        var conv = await _db.Conversations.FindAsync(new object[] { message.ConversationId }, ct);
        if (conv != null)
        {
            conv.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task UpdateConversationTitleAsync(Guid id, string title, CancellationToken ct = default)
    {
        var conv = await _db.Conversations.FindAsync(new object[] { id }, ct);
        if (conv != null)
        {
            conv.Title = title;
            await _db.SaveChangesAsync(ct);
        }
    }
}
