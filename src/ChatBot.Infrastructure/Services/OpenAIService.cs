using Azure;
using Azure.AI.OpenAI;
using ChatBot.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using OpenAI.Embeddings;
using System.Runtime.CompilerServices;
using DomainChatMessage = ChatBot.Domain.Interfaces.ChatMessage;
using OaiSystemMessage = OpenAI.Chat.SystemChatMessage;
using OaiUserMessage = OpenAI.Chat.UserChatMessage;
using OaiAssistantMessage = OpenAI.Chat.AssistantChatMessage;
using OaiChatMessage = OpenAI.Chat.ChatMessage;

namespace ChatBot.Infrastructure.Services;

public class OpenAIService : IAIService
{
    private readonly AzureOpenAIClient _client;
    private readonly string _chatDeployment;
    private readonly string _embeddingDeployment;

    public OpenAIService(IConfiguration config)
    {
        var endpoint = config["AzureOpenAI:Endpoint"]
            ?? throw new InvalidOperationException("AzureOpenAI:Endpoint is required");
        var apiKey = config["AzureOpenAI:ApiKey"]
            ?? throw new InvalidOperationException("AzureOpenAI:ApiKey is required");
        _chatDeployment = config["AzureOpenAI:ChatDeployment"] ?? "gpt-4o-mini";
        _embeddingDeployment = config["AzureOpenAI:EmbeddingDeployment"] ?? "text-embedding-ada-002";

        _client = new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
    }

    public async Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct = default)
    {
        var embeddingClient = _client.GetEmbeddingClient(_embeddingDeployment);
        var result = await embeddingClient.GenerateEmbeddingAsync(text, cancellationToken: ct);
        return result.Value.ToFloats().ToArray();
    }

    public async IAsyncEnumerable<string> StreamChatAsync(
        IEnumerable<DomainChatMessage> messages,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var chatClient = _client.GetChatClient(_chatDeployment);

        var oaiMessages = messages.Select<DomainChatMessage, OaiChatMessage>(m => m.Role switch
        {
            "system" => new OaiSystemMessage(m.Content),
            "user" => new OaiUserMessage(m.Content),
            "assistant" => new OaiAssistantMessage(m.Content),
            _ => new OaiUserMessage(m.Content)
        }).ToList();

        await foreach (var chunk in chatClient.CompleteChatStreamingAsync(oaiMessages, cancellationToken: ct))
        {
            foreach (var part in chunk.ContentUpdate)
            {
                if (!string.IsNullOrEmpty(part.Text))
                    yield return part.Text;
            }
        }
    }
}
