using Azure;
using Azure.AI.OpenAI;
using Microsoft.Extensions.Options;
using OpenAI.Embeddings;
using Receptionist.Abstractions;

namespace Receptionist.Ai;

public sealed class AzureOpenAiEmbeddingClient : IEmbeddingClient
{
    private readonly EmbeddingClient _embeddingClient;
    private readonly string _modelId;

    public AzureOpenAiEmbeddingClient(IOptions<AzureOpenAiOptions> options)
    {
        var cfg = options.Value;
        _modelId = cfg.EmbeddingDeploymentName;

        string endpoint = string.IsNullOrWhiteSpace(cfg.EmbeddingEndpoint) ? cfg.Endpoint : cfg.EmbeddingEndpoint;

        string apiKey = string.IsNullOrWhiteSpace(cfg.EmbeddingApiKey) ? cfg.ApiKey : cfg.EmbeddingApiKey;

        var azureClient = new AzureOpenAIClient(
            new Uri(endpoint),
            new AzureKeyCredential(apiKey));
        _embeddingClient = azureClient.GetEmbeddingClient(cfg.EmbeddingDeploymentName);
    }

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct = default)
    {
        var result = await _embeddingClient.GenerateEmbeddingsAsync(inputs, cancellationToken: ct);
        
        var embeddings = result.Value.Select(e => e.ToFloats().ToArray()).ToList();
        return embeddings;
    }

    public string ModelId => _modelId;
}