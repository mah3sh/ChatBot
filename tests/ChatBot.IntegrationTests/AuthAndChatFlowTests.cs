using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ChatBot.Application.DTOs;
using ChatBot.Domain.Interfaces;
using ChatBot.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ChatBot.IntegrationTests;

public class AppFactory : WebApplicationFactory<Program>
{
    private readonly Mock<IAIService> _aiMock = new();
    private readonly Mock<ISearchService> _searchMock = new();
    private readonly Mock<IBlobStorageService> _blobMock = new();

    public AppFactory()
    {
        _aiMock.Setup(a => a.GetEmbeddingAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new float[1536]);
        _aiMock.Setup(a => a.StreamChatAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<CancellationToken>()))
            .Returns(TestTokens("This is a test answer."));
        _searchMock.Setup(s => s.SearchAsync(It.IsAny<float[]>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SearchChunk>().AsReadOnly());
        _blobMock.Setup(b => b.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://blob/test");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // Remove all DbContext-related registrations so InMemory replaces SQL Server
            var toRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>)
                         || d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(DbContextOptions<>))
                .ToList();
            foreach (var d in toRemove) services.Remove(d);

            var dbName = "TestDb_" + Guid.NewGuid();
            services.AddDbContext<AppDbContext>(opts => opts.UseInMemoryDatabase(dbName));

            // Replace Azure services with mocks
            services.AddScoped(_ => _aiMock.Object);
            services.AddScoped(_ => _searchMock.Object);
            services.AddScoped(_ => _blobMock.Object);
        });

        builder.UseSetting("Jwt:Key", "integration-test-key-min-32-chars-here!");
        builder.UseSetting("Jwt:Issuer", "chatbot-api");
        builder.UseSetting("Jwt:Audience", "chatbot-client");
        builder.UseSetting("AzureOpenAI:Endpoint", "https://fake.openai.azure.com/");
        builder.UseSetting("AzureOpenAI:ApiKey", "fake-key");
        builder.UseSetting("AzureSearch:Endpoint", "https://fake.search.windows.net");
        builder.UseSetting("AzureSearch:ApiKey", "fake-key");
        builder.UseSetting("AzureStorage:ConnectionString", "UseDevelopmentStorage=true");
    }

    private static async IAsyncEnumerable<string> TestTokens(string text)
    {
        foreach (var word in text.Split(' '))
        {
            yield return word + " ";
            await Task.Yield();
        }
    }
}

public class AuthAndChatFlowTests : IClassFixture<AppFactory>
{
    private readonly HttpClient _client;

    public AuthAndChatFlowTests(AppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task HealthEndpoint_Returns200()
    {
        var response = await _client.GetAsync("/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Register_ThenLogin_ReturnsJwtToken()
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";

        var registerResp = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = "Test1234!",
            displayName = "Test User"
        });
        registerResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var loginResp = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "Test1234!" });
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await loginResp.Content.ReadFromJsonAsync<AuthResponse>();
        body!.AccessToken.Should().NotBeNullOrEmpty();
        body.Email.Should().Be(email);
    }

    [Fact]
    public async Task ChatEndpoint_RequiresAuth_Returns401_WhenNoToken()
    {
        var response = await _client.PostAsJsonAsync("/api/chat", new { question = "hello", conversationId = (string?)null });
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FullFlow_Register_Login_Chat_ReturnsAnswer()
    {
        var email = $"flow_{Guid.NewGuid():N}@example.com";

        // Register
        var regResp = await _client.PostAsJsonAsync("/api/auth/register",
            new { email, password = "Test1234!", displayName = "Flow User" });
        var auth = await regResp.Content.ReadFromJsonAsync<AuthResponse>();

        _client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // Chat
        var chatResp = await _client.PostAsJsonAsync("/api/chat",
            new { question = "What is this about?", conversationId = (string?)null });
        chatResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var chatBody = await chatResp.Content.ReadFromJsonAsync<ChatResponse>();
        chatBody!.Answer.Should().NotBeNullOrEmpty();
        chatBody.ConversationId.Should().NotBeEmpty();

        // Verify conversation was persisted
        var convsResp = await _client.GetAsync("/api/chat/conversations");
        convsResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var convs = await convsResp.Content.ReadFromJsonAsync<List<ConversationDto>>();
        convs!.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ChatEndpoint_RejectsEmptyQuestion()
    {
        var email = $"val_{Guid.NewGuid():N}@example.com";
        var regResp = await _client.PostAsJsonAsync("/api/auth/register",
            new { email, password = "Test1234!", displayName = "Val User" });
        var authData = await regResp.Content.ReadFromJsonAsync<AuthResponse>();

        _client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authData!.AccessToken);

        var chatResp = await _client.PostAsJsonAsync("/api/chat", new { question = "", conversationId = (string?)null });
        chatResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
