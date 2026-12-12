namespace Receptionist.Ai.Voice;

public enum TurnEvent { None, SpeechStarted, SpeechEnded }

// Turns a stream of per-frame speech/silence bools into TURN boundaries, with hysteresis
// so a single flickering frame never starts or ends a turn. The _endSilenceFrames count
// IS the endpointing that Azure's Speech_SegmentationSilenceTimeoutMs did for us — ours now.
public sealed class TurnTaker
{
    private readonly int _startFrames;       // consecutive speech frames to DECLARE a start
    private readonly int _endSilenceFrames;  // consecutive silence frames to DECLARE an end (the endpoint)

    private bool _inSpeech;
    private int _speechRun;
    private int _silenceRun;

    // At 20 ms/frame: 3 start frames = 60 ms onset; 35 end frames = 700 ms trailing silence
    // (== the old Azure value — intentionally, so behaviour is comparable when we switch over).
    public TurnTaker(int startFrames = 3, int endSilenceFrames = 35)
    {
        _startFrames = startFrames;
        _endSilenceFrames = endSilenceFrames;
    }

    // Feed one VAD decision per frame; get back the boundary event (usually None).
    public TurnEvent Observe(bool isSpeech)
    {
        if (!_inSpeech)
        {
            if (isSpeech)
            {
                _speechRun++;
                _silenceRun = 0;
                if (_speechRun >= _startFrames)
                {
                    _inSpeech = true;
                    _speechRun = 0;
                    return TurnEvent.SpeechStarted;
                }
            }
            else
            {
                _speechRun = 0;
            }
            return TurnEvent.None;
        }

        if (_inSpeech)
        {
            if (!isSpeech)
            {
                _silenceRun++;
                _speechRun = 0;
                if (_silenceRun >= _endSilenceFrames)
                {
                    _inSpeech = false;
                    _silenceRun = 0;
                    return TurnEvent.SpeechEnded;
                }
            }
            else
            {
                _silenceRun = 0;
            }
            return TurnEvent.None;
        }

        return TurnEvent.None;
    }

    // Call between calls/turns so stale runs don't leak across a hang-up.
    public void Reset() { _inSpeech = false; _speechRun = 0; _silenceRun = 0; }
}