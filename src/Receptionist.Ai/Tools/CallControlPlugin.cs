using System.ComponentModel;
using System.Text.Json;
using Microsoft.SemanticKernel;
using Receptionist.Ai.CallControl;

namespace Receptionist.Ai.Tools;

// Call-control tools, separate from BookingPlugin (single responsibility, like KnowledgePlugin).
// Closes over THIS tenant's ICallTransfer — the same closure-scoping trick as the other plugins.
public sealed class CallControlPlugin
{
    private readonly ICallTransfer _transfer;

    public CallControlPlugin(ICallTransfer transfer) => _transfer = transfer;

    [KernelFunction("transfer_to_human")]
    [Description("Hand the caller to a human. Call when the caller explicitly asks for a person, or " +
                 "when the request is outside what you can do (complaint, billing dispute, anything " +
                 "urgent). Say a brief hand-off line to the caller FIRST, then call this.")]
    public async Task<string> TransferToHuman()
    {
        var result = await _transfer.TransferAsync(CancellationToken.None);
        if (result.Initiated)
            return JsonSerializer.Serialize(new { transferred = true });
        else
            return JsonSerializer.Serialize(new
            {
                transferred = false,
                reason = result.Reason,
                message = "Transfer isn't available — offer to take a message instead."
            });
    }
}