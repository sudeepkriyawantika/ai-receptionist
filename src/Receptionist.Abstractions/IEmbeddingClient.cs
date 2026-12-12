namespace Receptionist.Abstractions;

public interface IEmbeddingClient
{
    string ModelId { get; }
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct = default);
}