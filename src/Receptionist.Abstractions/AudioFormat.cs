namespace Receptionist.Abstractions;

// The ONE format that flows through the pipeline internally. Locked to the phone line.
// Why 8 kHz? The PSTN carries 8 kHz — upsampling internally invents no information and
// just costs CPU. Transports that aren't natively 8 kHz (a laptop mic) resample at THEIR
// OWN edge, so everything downstream always sees exactly what a phone would send.
public sealed record AudioFormat(int SampleRate, int BitsPerSample, int Channels, int FrameMs)
{
    public static readonly AudioFormat Telephony = new(8_000, 16, 1, 20);

    public int SamplesPerFrame => SampleRate * FrameMs / 1000;           // 160
    public int BytesPerFrame => SamplesPerFrame * (BitsPerSample / 8); // 320
}