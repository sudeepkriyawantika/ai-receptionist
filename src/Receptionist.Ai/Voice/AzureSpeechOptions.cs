namespace Receptionist.Ai.Voice;

public class AzureSpeechOptions
{
    public string Key { get; set; } = "";
    public string Region { get; set; } = "";
    public string VoiceName { get; set; } = "en-US-LunaNeural"; // any Azure neural voice
}