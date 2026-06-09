using ChatBot.Application.DTOs;
using ChatBot.Application.Services;
using ChatBot.Domain.Entities;
using ChatBot.Domain.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace ChatBot.UnitTests;

public class ChatServiceTests
{
    private readonly Mock<IAIService> _aiMock = new();
    private readonly Mock<ISearchService> _searchMock = new();
    private readonly Mock<IConversationRepository> _convRepoMock = new();
    private readonly Mock<ILogger<ChatService>> _loggerMock = new();

    private ChatService CreateSut() =>
        new(_aiMock.Object, _searchMock.Object, _convRepoMock.Object, _loggerMock.Object);

    [Fact]
    public async Task GetAnswerAsync_CreatesNewConversation_WhenNoIdProvided()
    {
        var convId = Guid.NewGuid();
        var conversation = new Conversation { Id = convId, UserId = "user1", Messages = new List<Message>() };

        _convRepoMock.Setup(r => r.CreateAsync(It.IsAny<Conversation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);

        _aiMock.Setup(a => a.GetEmbeddingAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new float[1536]);

        _searchMock.Setup(s => s.SearchAsync(It.IsAny<float[]>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SearchChunk> { new("chunk-1", "doc-1", "Relevant content here.", 0.9) }.AsReadOnly());

        _aiMock.Setup(a => a.StreamChatAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<CancellationToken>()))
            .Returns(AsyncTokens("The answer is 42."));

        _convRepoMock.Setup(r => r.AddMessageAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var sut = CreateSut();
        var result = await sut.GetAnswerAsync(new ChatRequest("What is the answer?", null), "user1");

        result.ConversationId.Should().Be(convId);
        result.Answer.Trim().Should().Be("The answer is 42.");
        result.Sources.Should().Contain("doc-1");
    }

    [Fact]
    public async Task GetAnswerAsync_UsesExistingConversation_WhenIdProvided()
    {
        var convId = Guid.NewGuid();
        var existingMsg = new Message { Id = Guid.NewGuid(), Role = MessageRole.User, Content = "previous question", CreatedAt = DateTime.UtcNow.AddMinutes(-1) };
        var conversation = new Conversation { Id = convId, UserId = "user1", Messages = new List<Message> { existingMsg } };

        _convRepoMock.Setup(r => r.GetByIdAsync(convId, "user1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);

        _aiMock.Setup(a => a.GetEmbeddingAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new float[1536]);

        _searchMock.Setup(s => s.SearchAsync(It.IsAny<float[]>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SearchChunk>().AsReadOnly());

        _aiMock.Setup(a => a.StreamChatAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<CancellationToken>()))
            .Returns(AsyncTokens("Follow-up answer."));

        _convRepoMock.Setup(r => r.AddMessageAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var sut = CreateSut();
        var result = await sut.GetAnswerAsync(new ChatRequest("Follow-up?", convId), "user1");

        result.ConversationId.Should().Be(convId);
        _convRepoMock.Verify(r => r.GetByIdAsync(convId, "user1", It.IsAny<CancellationToken>()), Times.Once);
        _convRepoMock.Verify(r => r.CreateAsync(It.IsAny<Conversation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetConversationsAsync_ReturnsUserConversations()
    {
        var convs = new List<Conversation>
        {
            new() { Id = Guid.NewGuid(), UserId = "user1", Title = "Conv A", Messages = new List<Message>() },
            new() { Id = Guid.NewGuid(), UserId = "user1", Title = "Conv B", Messages = new List<Message>() }
        };

        _convRepoMock.Setup(r => r.GetByUserAsync("user1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(convs.AsReadOnly());

        var sut = CreateSut();
        var result = await sut.GetConversationsAsync("user1");

        result.Should().HaveCount(2);
        result.Select(c => c.Title).Should().Contain(["Conv A", "Conv B"]);
    }

    private static async IAsyncEnumerable<string> AsyncTokens(string text)
    {
        foreach (var token in text.Split(' '))
        {
            yield return token + " ";
            await Task.Yield();
        }
    }
}
