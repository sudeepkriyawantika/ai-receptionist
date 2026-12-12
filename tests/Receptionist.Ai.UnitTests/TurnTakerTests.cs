using Receptionist.Ai.Voice;

namespace Receptionist.Ai.UnitTests;

public class TurnTakerTests
{
    // Feed a sequence of per-frame speech(true)/silence(false) decisions, collect the events.
    private static List<TurnEvent> Drive(TurnTaker t, params bool[] frames)
    {
        var events = new List<TurnEvent>();
        foreach (bool isSpeech in frames)
            events.Add(t.Observe(isSpeech));
        return events;
    }

    // Small, readable thresholds: start after 2 speech frames, end after 3 silence frames.
    // The logic is identical at 3/35 — the numbers are just a dial, so we keep the sequences short.
    private static TurnTaker New() => new(startFrames: 2, endSilenceFrames: 3);

    [Fact]  // T1: a flicker (fewer than startFrames in a row) must NOT start a turn.
    public void BelowStartFrames_DoesNotStart()
    {
        var events = Drive(New(), true);   // only 1 speech frame, need 2
        Assert.DoesNotContain(TurnEvent.SpeechStarted, events);
    }

    [Fact]  // T1b: silence resets the speech run — speech must be CONSECUTIVE, not merely frequent.
    public void NonConsecutiveSpeech_DoesNotStart()
    {
        var events = Drive(New(), true, false, true);  // speech, gap, speech -> run never reaches 2
        Assert.DoesNotContain(TurnEvent.SpeechStarted, events);
    }

    [Fact]  // T2: exactly startFrames consecutive speech -> exactly one SpeechStarted, then quiet.
    public void StartFramesConsecutive_StartsOnce()
    {
        var events = Drive(New(), true, true, true, true);  // 2nd frame starts; 3rd/4th are already in-speech
        Assert.Equal(TurnEvent.None, events[0]);
        Assert.Equal(TurnEvent.SpeechStarted, events[1]);
        Assert.Equal(1, events.Count(e => e == TurnEvent.SpeechStarted));
    }

    [Fact]  // T3: after a start, endSilenceFrames of silence -> exactly one SpeechEnded, on the Nth.
    public void EndSilenceFrames_EndsOnce()
    {
        var t = New();
        Drive(t, true, true);                              // in speech now
        var events = Drive(t, false, false, false);        // 3 silence frames
        Assert.Equal(TurnEvent.None, events[0]);
        Assert.Equal(TurnEvent.None, events[1]);
        Assert.Equal(TurnEvent.SpeechEnded, events[2]);    // fires on the 3rd
    }

    [Fact]  // T4: THE HANGOVER. A pause shorter than endSilenceFrames must NOT end the turn —
            // one speech frame resets the silence run, so a natural mid-sentence breath survives.
    public void ShortSilenceGap_DoesNotEndTurn()
    {
        var t = New();
        Drive(t, true, true);                              // in speech
        // 2 silence (run=2, not yet 3), then 1 speech (run resets to 0), then 2 silence (run=2 again):
        var events = Drive(t, false, false, true, false, false);
        Assert.DoesNotContain(TurnEvent.SpeechEnded, events);
    }

    [Fact]  // Full cycle: the machine self-resets, so a second turn starts cleanly after the first ends.
    public void TwoTurns_InOneConversation()
    {
        var t = New();
        var events = Drive(t,
            true, true,            // start #1
            false, false, false,   // end   #1
            true, true,            // start #2
            false, false, false);  // end   #2
        Assert.Equal(2, events.Count(e => e == TurnEvent.SpeechStarted));
        Assert.Equal(2, events.Count(e => e == TurnEvent.SpeechEnded));
    }
}