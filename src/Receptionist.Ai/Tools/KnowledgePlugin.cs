using System.ComponentModel;
using System.Text.Json;
using Microsoft.SemanticKernel;
using Receptionist.Abstractions;
using Receptionist.Ai.Knowledge;

namespace Receptionist.Ai.Tools;

// Agentic RAG as a single SK tool. Closes over the embedding client (to vectorize the
// caller's question at call time) and the pre-built vector store (the tenant's knowledge,
// embedded once at startup). The model decides WHEN to call this — see the [Description].
public sealed class KnowledgePlugin
{
    // How many passages to hand back as grounding context. Small on purpose: enough to
    // answer, few enough to keep the model focused and the context lean.
    private const int TopK = 3;

    private readonly IEmbeddingClient _embeddings;
    private readonly InMemoryVectorStore _store;

    public KnowledgePlugin(IEmbeddingClient embeddings, InMemoryVectorStore store)
    {
        _embeddings = embeddings;
        _store = store;
    }

    [KernelFunction("search_knowledge")]
    [Description(
        "Look up factual information about the business to answer a caller's question: " +
        "hours, pricing, insurance and payment, cancellation and rescheduling policy, " +
        "what to bring or prepare, eligibility, and training-course details. " +
        "Call this for any informational question NOT handled by the booking tools. " +
        "Returns relevant passages; use them to ground your answer and do not invent facts beyond them.")]
    public async Task<string> SearchKnowledgeAsync(
        [Description("The caller's question, in natural language.")] string query,
        CancellationToken ct = default)
    {
        // embed the query. 
        float[] queryVector = await _embeddings.EmbedAsync(new[] { query }, ct).ContinueWith(t => t.Result[0], ct);

        // retrieve the top-K most similar passages from the store.
        var hits = _store.Search(queryVector, TopK);

        // return the passages as text the model can read and ground its answer in.
        if (hits.Count == 0)
            return JsonSerializer.Serialize(new { passages = Array.Empty<string>(), note = "no_matching_information" });
        return JsonSerializer.Serialize(new { passages = hits.Select(h => h.Text) });
    }
}