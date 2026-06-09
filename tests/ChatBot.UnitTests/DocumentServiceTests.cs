using ChatBot.Application.Interfaces;
using ChatBot.Application.Services;
using ChatBot.Domain.Entities;
using ChatBot.Domain.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace ChatBot.UnitTests;

public class DocumentServiceTests
{
    private readonly Mock<IBlobStorageService> _blobMock = new();
    private readonly Mock<ISearchService> _searchMock = new();
    private readonly Mock<IAIService> _aiMock = new();
    private readonly Mock<IDocumentRepository> _repoMock = new();
    private readonly Mock<IDocumentProcessor> _processorMock = new();
    private readonly Mock<ILogger<DocumentService>> _loggerMock = new();
    private readonly Mock<IServiceScopeFactory> _scopeFactoryMock = new();

    public DocumentServiceTests()
    {
        // The background indexing task resolves its dependencies from a fresh DI scope,
        // so wire a scope factory that returns our mocks.
        var sp = new Mock<IServiceProvider>();
        sp.Setup(x => x.GetService(typeof(IBlobStorageService))).Returns(_blobMock.Object);
        sp.Setup(x => x.GetService(typeof(ISearchService))).Returns(_searchMock.Object);
        sp.Setup(x => x.GetService(typeof(IAIService))).Returns(_aiMock.Object);
        sp.Setup(x => x.GetService(typeof(IDocumentRepository))).Returns(_repoMock.Object);
        sp.Setup(x => x.GetService(typeof(IDocumentProcessor))).Returns(_processorMock.Object);

        var scope = new Mock<IServiceScope>();
        scope.Setup(x => x.ServiceProvider).Returns(sp.Object);
        _scopeFactoryMock.Setup(x => x.CreateScope()).Returns(scope.Object);
    }

    private DocumentService CreateSut() =>
        new(_repoMock.Object, _scopeFactoryMock.Object, _loggerMock.Object);

    [Fact]
    public async Task UploadAsync_RejectsPdfOver50MB()
    {
        var sut = CreateSut();
        var request = new UploadFileRequest(Stream.Null, "big.pdf", "application/pdf", 51 * 1024 * 1024);

        var act = () => sut.UploadAsync(request, "user1");
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*50 MB*");
    }

    [Fact]
    public async Task UploadAsync_RejectsUnsupportedContentType()
    {
        var sut = CreateSut();
        var request = new UploadFileRequest(Stream.Null, "image.png", "image/png", 1000);

        var act = () => sut.UploadAsync(request, "user1");
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*PDF and TXT*");
    }

    [Fact]
    public async Task UploadAsync_AcceptsTxtFile_AndQueuesIndexing()
    {
        _repoMock.Setup(r => r.AddAsync(It.IsAny<Document>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        // Let the background task exit gracefully without touching the test's stream.
        _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Document?)null);

        var sut = CreateSut();
        using var content = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("hello world content"));
        var request = new UploadFileRequest(content, "notes.txt", "text/plain", content.Length);

        var result = await sut.UploadAsync(request, "user1");

        result.Status.Should().Be("Processing");
        _repoMock.Verify(r => r.AddAsync(It.Is<Document>(d => d.FileName == "notes.txt"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListAsync_ReturnsOnlyUserDocuments()
    {
        var docs = new List<Document>
        {
            new() { Id = Guid.NewGuid(), FileName = "doc1.pdf", Status = DocumentStatus.Indexed, UploadedByUserId = "user1" },
            new() { Id = Guid.NewGuid(), FileName = "doc2.txt", Status = DocumentStatus.Processing, UploadedByUserId = "user1" }
        };

        _repoMock.Setup(r => r.GetByUserAsync("user1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(docs.AsReadOnly());

        var sut = CreateSut();
        var result = await sut.ListAsync("user1");

        result.Should().HaveCount(2);
        result.All(d => d.FileName.Length > 0).Should().BeTrue();
    }

    [Fact]
    public async Task GetAsync_ReturnsNull_WhenDocumentBelongsToOtherUser()
    {
        var docId = Guid.NewGuid();
        _repoMock.Setup(r => r.GetByIdAsync(docId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Document { Id = docId, UploadedByUserId = "other-user" });

        var sut = CreateSut();
        var result = await sut.GetAsync(docId, "user1");

        result.Should().BeNull();
    }
}
