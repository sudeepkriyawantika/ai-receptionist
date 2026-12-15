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

    // ── The flicker-debounce behaviour (step-4 telephony fix) ────────────────────

    [Fact]  // Was ShortSilenceGap_DoesNotEndTurn. After the fix, a SINGLE speech frame in the
            // trailing silence is NOISE, not a resumed turn — the endpoint must still fire.
    public void IsolatedFlicker_DoesNotSaveTheTurn()
    {
        // reTriggerFrames: 3 (the default) => one stray speech frame is "isolated".
        var t = new TurnTaker(startFrames: 2, endSilenceFrames: 3, reTriggerFrames: 3);
        Drive(t, true, true);                              // in speech

        // silence, silence, ONE flicker speech, silence:
        // silenceRun climbs 1,2 -> the flicker is swallowed (run stays 2) -> 3 ⇒ endpoint.
        var events = Drive(t, false, false, true, false);

        // This is the exact sequence the OLD test said must NOT end — the assertion flips.
        Assert.Contains(TurnEvent.SpeechEnded, events);
    }

    [Fact]  // Sustained speech (>= reTriggerFrames consecutive) = the caller really resumed:
            // the pending endpoint is cancelled and the turn stays alive.
    public void SustainedSpeech_CancelsPendingEndpoint()
    {
        // reTriggerFrames: 2 => two CONSECUTIVE speech frames re-trigger "talking".
        var t = new TurnTaker(startFrames: 2, endSilenceFrames: 4, reTriggerFrames: 2);
        Drive(t, true, true);                              // in speech

        // 3 silence (run=3, not yet 4), then speech, speech:
        // 1st speech is isolated (run stays 3); 2nd hits reTrigger ⇒ silenceRun -> 0.
        var sustained = Drive(t, false, false, false, true, true);
        Assert.DoesNotContain(TurnEvent.SpeechEnded, sustained);

        // Prove the turn is genuinely still live: a fresh full silence run NOW endpoints.
        var ending = Drive(t, false, false, false, false);
        Assert.Contains(TurnEvent.SpeechEnded, ending);
    }

    [Fact]  // A silence frame breaks the re-trigger run, so speech must be CONSECUTIVE to count.
            // Scattered speech never reaches reTrigger -> the turn still ends.
    public void FlickerMustBeConsecutive_SilenceBreaksTheReTriggerRun()
    {
        var t = new TurnTaker(startFrames: 2, endSilenceFrames: 3, reTriggerFrames: 2);
        Drive(t, true, true);                              // in speech

        // speech, silence, speech, silence, silence:
        // each lone speech sets _reSpeechRun=1, the next silence resets it to 0,
        // so reTrigger(2) is never reached and silenceRun reaches 3 on the last frame.
        var events = Drive(t, true, false, true, false, false);
        Assert.Contains(TurnEvent.SpeechEnded, events);
    }

    [Fact]  // Characterisation: reTriggerFrames:1 == the OLD hangover rule — ANY single speech
            // frame resets the silence run. Proves the new code is a GENERALISATION, with the
            // old behaviour as the special case reTrigger=1. (Identical to the deleted test.)
    public void ReTriggerOne_ReproducesOldHangover()
    {
        var t = new TurnTaker(startFrames: 2, endSilenceFrames: 3, reTriggerFrames: 1);
        Drive(t, true, true);                              // in speech

        // The OLD T4 sequence: silence, silence, speech, silence, silence.
        // With reTrigger=1 the lone speech immediately hits reTrigger ⇒ silenceRun -> 0,
        // so the run never reaches 3.
        var events = Drive(t, false, false, true, false, false);
        Assert.DoesNotContain(TurnEvent.SpeechEnded, events);
    }

    // ── End-to-end ───────────────────────────────────────────────────────────────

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