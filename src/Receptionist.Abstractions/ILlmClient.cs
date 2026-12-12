namespace Receptionist.Abstractions
{
    public interface ILlmClient
    {
        IAsyncEnumerable<Utils.LlmStreamChunk> StreamChatAsync(
            IReadOnlyList<Utils.LlmMessage> messages,
            Utils.LlmRequestOptions? options = null,
            CancellationToken ct = default);

        Task<Utils.LlmToolCompletion> CompleteChatAsync(
            IReadOnlyList<Utils.LlmMessage> messages,
            Utils.LlmRequestOptions? options = null,
            CancellationToken ct = default);
    }
}