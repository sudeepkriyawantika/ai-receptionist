using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace Receptionist.Ai;

// One tenant's fully-assembled receptionist. Everything inside is scoped to that tenant.
public sealed class ReceptionistAgent
{
    public required string TenantId { get; init; }
    public required string SystemPrompt { get; init; }
    public required SkConversationEngine Engine { get; init; }
    public required Kernel Kernel { get; init; }           // exposed for the eval harness
    public required RecordingFilter Recorder { get; init; } // exposed for the eval harness

    // A brand-new conversation for this tenant (fresh transcript, its own system prompt).
    public ChatHistory NewConversation() => new(SystemPrompt);
}