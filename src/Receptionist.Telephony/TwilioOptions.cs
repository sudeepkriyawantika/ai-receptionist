namespace Receptionist.Telephony;

public sealed class TwilioOptions
{
    public string AccountSid { get; set; } = "";   // ACxxxx… — also the REST path segment
    public string AuthToken { get; set; } = "";    // the REST Basic-auth password (SECRET)
    public string? FromNumber { get; set; }        // optional default Twilio SMS sender number
}