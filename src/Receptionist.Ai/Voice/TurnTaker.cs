namespace Receptionist.Ai.Voice;

public enum TurnEvent { None, SpeechStarted, SpeechEnded }

// Turns per-frame speech/silence bools into TURN boundaries. The endpoint (SpeechEnded) now
// tolerates VAD FLICKER: on a real phone line the "silence" between phrases isn't clean, so
// WebRTC occasionally mislabels a noise frame as speech. The old code reset the whole silence
// tally on a SINGLE such frame, so the 700 ms endpoint never completed on telephony. We now
// only cancel a pending endpoint when speech is SUSTAINED, not on an isolated flicker.
public sealed class TurnTaker
{
    private readonly int _startFrames;       // consecutive speech frames to DECLARE a start
    private readonly int _endSilenceFrames;  // consecutive-ish silence frames to DECLARE the endpoint
    private readonly int _reTriggerFrames;   // NEW: sustained speech frames needed to CANCEL a pending endpoint

    private bool _inSpeech;
    private int _speechRun;
    private int _silenceRun;
    private int _reSpeechRun;                 // NEW: consecutive speech frames seen DURING the trailing silence

    // reTriggerFrames = 1 reproduces the OLD behaviour (any speech frame resets silence -> breaks on noise).
    // 3 (~60 ms) swallows isolated flicker frames while still reacting fast when the caller truly resumes.
    public TurnTaker(int startFrames = 3, int endSilenceFrames = 35, int reTriggerFrames = 3)
    {
        _startFrames = startFrames;
        _endSilenceFrames = endSilenceFrames;
        _reTriggerFrames = reTriggerFrames;
    }

    public TurnEvent Observe(bool isSpeech)
    {
        if (!_inSpeech)
        {
            // UNCHANGED: start-side hysteresis.
            if (isSpeech)
            {
                _speechRun++;
                _silenceRun = 0;
                if (_speechRun >= _startFrames)
                {
                    _inSpeech = true;
                    _speechRun = 0;
                    _reSpeechRun = 0;        // NEW: enter the turn with a clean flicker counter
                    return TurnEvent.SpeechStarted;
                }
            }
            else
            {
                _speechRun = 0;
            }
            return TurnEvent.None;
        }

        // ---- in-speech: THE FIX. Replace the old in-speech body with the debounce below. ----

        // TODO 1: SILENCE frame  (!isSpeech)
        //   • a silence frame breaks any run of consecutive speech  -> _reSpeechRun = 0
        //   • _silenceRun++
        //   • if _silenceRun >= _endSilenceFrames:
        //         _inSpeech = false; _silenceRun = 0; return TurnEvent.SpeechEnded;   // the endpoint
        //   • else return TurnEvent.None;
        if (!isSpeech)
        {
            _reSpeechRun = 0;        // silence breaks the run; only CONSECUTIVE speech may re-trigger
            _silenceRun++;
            if (_silenceRun >= _endSilenceFrames)
            {
                _inSpeech = false;
                _silenceRun = 0;
                return TurnEvent.SpeechEnded;
            }
            return TurnEvent.None;
        }


        // TODO 2: SPEECH frame  (isSpeech) while a trailing-silence run is pending
        //   • _reSpeechRun++
        //   • if _reSpeechRun >= _reTriggerFrames:    // SUSTAINED speech -> caller really is still talking
        //         _silenceRun = 0; _reSpeechRun = 0;  // cancel the pending endpoint, back to "talking"
        //   • else:                                   // isolated flicker (1.._reTriggerFrames-1 frames)
        //         // do NOT touch _silenceRun — let the silence tally keep climbing through the noise
        //   • return TurnEvent.None;
        if (isSpeech) {
            _reSpeechRun++;
            if (_reSpeechRun >= _reTriggerFrames)
            {
                _silenceRun = 0;
                _reSpeechRun = 0;
            }
            else {
                return TurnEvent.None;
            }
        }

        return TurnEvent.None;   // unreachable once TODO 1 & 2 each return; keeps the compiler happy
    }

    // Call between turns/calls so stale runs don't leak across a hang-up.
    public void Reset() { _inSpeech = false; _speechRun = 0; _silenceRun = 0; _reSpeechRun = 0; }
}