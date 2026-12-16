using Receptionist.Ai.CallControl;

namespace Receptionist.Playground;

// Playground stand-in: no live phone call at a console prompt, so just announce the handoff and
// report success. Proves the BRAIN side (model -> tool -> port) before the Twilio redirect exists
// — the ConsoleCallTransfer analogue of FakeCalendarProvider.
public sealed class ConsoleCallTransfer : ICallTransfer
{
    private readonly string _targetNumber;
    public ConsoleCallTransfer(string targetNumber) => _targetNumber = targetNumber;

    public Task<TransferResult> TransferAsync(CancellationToken ct)
    {
        Console.WriteLine($"[transfer] handing the call to {_targetNumber}");
        return Task.FromResult(new TransferResult(true, null));
    }
}