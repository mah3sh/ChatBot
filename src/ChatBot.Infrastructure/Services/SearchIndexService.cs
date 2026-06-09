using Azure;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.Models;
using ChatBot.Domain.Interfaces;
using Microsoft.Extensions.Configuration;

namespace ChatBot.Infrastructure.Services;

public class SearchIndexService : ISearchService
{
    private readonly SearchClient _searchClient;
    private readonly SearchIndexClient _indexClient;
    private readonly string _indexName;

    public SearchIndexService(IConfiguration config)
    {
        var endpoint = config["AzureSearch:Endpoint"]
            ?? throw new InvalidOperationException("AzureSearch:Endpoint is required");
        var apiKey = config["AzureSearch:ApiKey"]
            ?? throw new InvalidOperationException("AzureSearch:ApiKey is required");
        _indexName = config["AzureSearch:IndexName"] ?? "documents";

        var credential = new AzureKeyCredential(apiKey);
        _indexClient = new SearchIndexClient(new Uri(endpoint), credential);
        _searchClient = new SearchClient(new Uri(endpoint), _indexName, credential);
    }

    public async Task IndexChunksAsync(IEnumerable<DocumentChunk> chunks, CancellationToken ct = default)
    {
        await EnsureIndexExistsAsync(ct);

        var docs = chunks.Select(c => new SearchDocument
        {
            ["id"] = c.Id,
            ["documentId"] = c.DocumentId,
            ["documentName"] = c.DocumentName,
            ["content"] = c.Content,
            ["contentVector"] = c.Embedding
        }).ToList();

        await _searchClient.MergeOrUploadDocumentsAsync(docs, cancellationToken: ct);
    }

    public async Task<IReadOnlyList<SearchChunk>> SearchAsync(float[] queryEmbedding, int topK = 5, CancellationToken ct = default)
    {
        var options = new SearchOptions
        {
            VectorSearch = new VectorSearchOptions
            {
                Queries =
                {
                    new VectorizedQuery(queryEmbedding)
                    {
                        Fields = { "contentVector" },
                        KNearestNeighborsCount = topK
                    }
                }
            },
            Select = { "id", "documentId", "content" },
            Size = topK
        };

        var results = await _searchClient.SearchAsync<SearchDocument>(searchText: null, options, ct);
        var chunks = new List<SearchChunk>();

        await foreach (var r in results.Value.GetResultsAsync())
        {
            chunks.Add(new SearchChunk(
                r.Document["id"]?.ToString() ?? "",
                r.Document["documentId"]?.ToString() ?? "",
                r.Document["content"]?.ToString() ?? "",
                r.Score ?? 0));
        }

        return chunks.AsReadOnly();
    }

    public async Task DeleteDocumentChunksAsync(string documentId, CancellationToken ct = default)
    {
        var options = new SearchOptions
        {
            Filter = $"documentId eq '{documentId}'",
            Select = { "id" }
        };

        var results = await _searchClient.SearchAsync<SearchDocument>(searchText: "*", options, ct);
        var ids = new List<string>();

        await foreach (var r in results.Value.GetResultsAsync())
            ids.Add(r.Document["id"]?.ToString() ?? "");

        if (ids.Count > 0)
        {
            var toDelete = ids.Select(id => new SearchDocument { ["id"] = id }).ToList();
            await _searchClient.DeleteDocumentsAsync(toDelete, cancellationToken: ct);
        }
    }

    private async Task EnsureIndexExistsAsync(CancellationToken ct)
    {
        try { await _indexClient.GetIndexAsync(_indexName, ct); return; }
        catch (RequestFailedException ex) when (ex.Status == 404) { }

        var index = new SearchIndex(_indexName)
        {
            Fields =
            {
                new SimpleField("id", SearchFieldDataType.String) { IsKey = true, IsFilterable = true },
                new SimpleField("documentId", SearchFieldDataType.String) { IsFilterable = true },
                new SimpleField("documentName", SearchFieldDataType.String),
                new SearchableField("content"),
                new VectorSearchField("contentVector", 1536, "hnsw-config")
            },
            VectorSearch = new VectorSearch
            {
                Profiles = { new VectorSearchProfile("hnsw-config", "hnsw-algo") },
                Algorithms = { new HnswAlgorithmConfiguration("hnsw-algo") }
            }
        };

        await _indexClient.CreateOrUpdateIndexAsync(index, cancellationToken: ct);
    }
}
