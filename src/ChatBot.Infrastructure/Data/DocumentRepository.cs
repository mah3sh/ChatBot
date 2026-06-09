using ChatBot.Domain.Entities;
using ChatBot.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChatBot.Infrastructure.Data;

public class DocumentRepository : IDocumentRepository
{
    private readonly AppDbContext _db;

    public DocumentRepository(AppDbContext db) => _db = db;

    public async Task AddAsync(Document document, CancellationToken ct = default)
    {
        _db.Documents.Add(document);
        await _db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Document document, CancellationToken ct = default)
    {
        _db.Documents.Update(document);
        await _db.SaveChangesAsync(ct);
    }

    public Task<Document?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _db.Documents.FirstOrDefaultAsync(d => d.Id == id, ct);

    public async Task<IReadOnlyList<Document>> GetByUserAsync(string userId, CancellationToken ct = default) =>
        await _db.Documents
            .Where(d => d.UploadedByUserId == userId)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);
}
