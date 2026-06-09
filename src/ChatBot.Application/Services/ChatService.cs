using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ChatBot.Application.DTOs;
using ChatBot.Application.Interfaces;
using ChatBot.Domain.Entities;
using ChatBot.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace ChatBot.Application.Services;

public class ChatService : IChatService
{
    private readonly IAIService _ai;
    private readonly ISearchService _search;
    private readonly IConversationRepository _conversations;
    private readonly ILogger<ChatService> _logger;

    public ChatService(
        IAIService ai,
        ISearchService search,
        IConversationRepository conversations,
        ILogger<ChatService> logger)
    {
        _ai = ai;
        _search = search;
        _conversations = conversations;
        _logger = logger;
    }

    public async IAsyncEnumerable<string> StreamAnswerAsync(
        ChatRequest request,
        string userId,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var conversation = await GetOrCreateConversationAsync(request.ConversationId, userId, request.Question, ct);
        var history = BuildHistory(conversation);

        var queryEmbedding = await _ai.GetEmbeddingAsync(request.Question, ct);
        var chunks = await _search.SearchAsync(queryEmbedding, topK: 5, ct);

        var context = string.Join("\n\n---\n\n", chunks.Select(c => c.Content));
        var sources = chunks.Select(c => c.DocumentId).Distinct().ToList();

        var messages = BuildMessages(history, context, request.Question);

        await _conversations.AddMessageAsync(new Message
        {
            ConversationId = conversation.Id,
            Role = MessageRole.User,
            Content = request.Question,
            CreatedAt = DateTime.UtcNow
        }, ct);

        var answerBuilder = new StringBuilder();

        await foreach (var token in _ai.StreamChatAsync(messages, ct))
        {
            answerBuilder.Append(token);
            yield return token;
        }

        await _conversations.AddMessageAsync(new Message
        {
            ConversationId = conversation.Id,
            Role = MessageRole.Assistant,
            Content = answerBuilder.ToString(),
            SourceChunks = JsonSerializer.Serialize(sources),
            CreatedAt = DateTime.UtcNow
        }, ct);

        if (conversation.Messages.Count == 0)
            await _conversations.UpdateConversationTitleAsync(
                conversation.Id,
                TruncateTitle(request.Question),
                ct);
    }

    public async Task<ChatResponse> GetAnswerAsync(ChatRequest request, string userId, CancellationToken ct = default)
    {
        var conversation = await GetOrCreateConversationAsync(request.ConversationId, userId, request.Question, ct);
        var history = BuildHistory(conversation);

        var queryEmbedding = await _ai.GetEmbeddingAsync(request.Question, ct);
        var chunks = await _search.SearchAsync(queryEmbedding, topK: 5, ct);

        var context = string.Join("\n\n---\n\n", chunks.Select(c => c.Content));
        var sources = chunks.Select(c => c.DocumentId).Distinct().ToList();

        var messages = BuildMessages(history, context, request.Question);

        await _conversations.AddMessageAsync(new Message
        {
            ConversationId = conversation.Id,
            Role = MessageRole.User,
            Content = request.Question
        }, ct);

        var answerBuilder = new StringBuilder();
        await foreach (var token in _ai.StreamChatAsync(messages, ct))
            answerBuilder.Append(token);

        var answer = answerBuilder.ToString();

        var assistantMsg = new Message
        {
            ConversationId = conversation.Id,
            Role = MessageRole.Assistant,
            Content = answer,
            SourceChunks = JsonSerializer.Serialize(sources)
        };
        await _conversations.AddMessageAsync(assistantMsg, ct);

        return new ChatResponse(conversation.Id, assistantMsg.Id, answer, sources.AsReadOnly());
    }

    public async Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(string userId, CancellationToken ct = default)
    {
        var convs = await _conversations.GetByUserAsync(userId, ct);
        return convs.Select(MapConversation).ToList().AsReadOnly();
    }

    public async Task<ConversationDto?> GetConversationAsync(Guid conversationId, string userId, CancellationToken ct = default)
    {
        var conv = await _conversations.GetByIdAsync(conversationId, userId, ct);
        return conv == null ? null : MapConversation(conv);
    }

    private async Task<Conversation> GetOrCreateConversationAsync(Guid? conversationId, string userId, string firstQuestion, CancellationToken ct)
    {
        if (conversationId.HasValue)
        {
            var existing = await _conversations.GetByIdAsync(conversationId.Value, userId, ct);
            if (existing != null) return existing;
        }

        return await _conversations.CreateAsync(new Conversation
        {
            UserId = userId,
            Title = TruncateTitle(firstQuestion)
        }, ct);
    }

    private static IEnumerable<ChatMessage> BuildHistory(Conversation conversation) =>
        conversation.Messages
            .OrderBy(m => m.CreatedAt)
            .TakeLast(10)
            .Select(m => new ChatMessage(m.Role == MessageRole.User ? "user" : "assistant", m.Content));

    private static IEnumerable<ChatMessage> BuildMessages(IEnumerable<ChatMessage> history, string context, string question)
    {
        var systemPrompt = $"""
            You are a helpful assistant that answers questions based strictly on the provided document context.
            If the answer is not in the context, say "I don't have enough information in the uploaded documents to answer that."
            Do not make up information.

            DOCUMENT CONTEXT:
            {context}
            """;

        var messages = new List<ChatMessage> { new("system", systemPrompt) };
        messages.AddRange(history);
        messages.Add(new("user", question));
        return messages;
    }

    private static string TruncateTitle(string text) =>
        text.Length <= 60 ? text : text[..57] + "...";

    private static ConversationDto MapConversation(Conversation c) =>
        new(c.Id, c.Title, c.CreatedAt, c.UpdatedAt,
            c.Messages.OrderBy(m => m.CreatedAt)
                .Select(m => new MessageDto(m.Id, m.Role.ToString().ToLower(), m.Content, m.CreatedAt))
                .ToList().AsReadOnly());
}
