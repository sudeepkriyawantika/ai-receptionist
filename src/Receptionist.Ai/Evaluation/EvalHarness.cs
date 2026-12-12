namespace Receptionist.Ai.Evaluation;

// One graded outcome.
public sealed record EvalResult(bool Passed, string Detail);

// One named test case. RunAsync does whatever the case needs (call a guardrail, run a
// turn, hit the retriever...) and returns pass/fail + a human-readable detail.
public sealed record EvalCase(string Name, Func<CancellationToken, Task<EvalResult>> RunAsync);

public sealed class EvalHarness
{
    private readonly List<EvalCase> _cases = new();

    public void Add(string name, Func<CancellationToken, Task<EvalResult>> run)
        => _cases.Add(new EvalCase(name, run));

    public async Task<int> RunAllAsync(CancellationToken ct = default)
    {
        int passed = 0;

        // 1. Foreach case: await its RunAsync (wrap in try/catch so one throwing case
        //    doesn't abort the suite — a thrown exception = a FAIL with the message as detail).
        //    Print one line per case: $"[{(r.Passed ? "PASS" : "FAIL")}] {case.Name}  {r.Detail}".
        //    Count the passes.
        foreach(var testCase in _cases)
        {
            try
            {
                var result = await testCase.RunAsync(ct);
                if (result.Passed)
                {
                    passed++;
                }
                var detail = result.Passed ? "" : "  " + result.Detail;
                Console.WriteLine($"[{(result.Passed ? "PASS" : "FAIL")}] {testCase.Name}{detail}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FAIL] {testCase.Name}  Exception: {ex.Message}");
            }
        }

        // 2. Print a summary line: $"\n{passed}/{_cases.Count} passed".
        Console.WriteLine($"\n{passed}/{_cases.Count} passed");

        // 3. Return the number of FAILURES (_cases.Count - passed) — so a CI runner can
        //    use the process exit code (0 = all green) later in Module 7.
        return _cases.Count - passed;
    }
}

public static class Expect
{
    public static EvalResult True(bool condition, string detail)
        => new(condition, detail);
}