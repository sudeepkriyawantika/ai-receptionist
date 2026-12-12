namespace Receptionist.Telephony;

// G.711 µ-law (PCMU) codec. WHY it exists: a phone line budgets 8 bits/sample. Linear 16-bit in
// 8 bits would be unusably coarse, so µ-law COMPANDS — fine steps for quiet sounds, coarse for loud,
// matching how we hear, so 8 bits sound like ~13. Twilio's wire = µ-law 8k; our pipeline = PCM16 8k;
// SAME rate, so this is a pure per-sample transform — no resampling.
public static class MuLawCodec
{
    private const int Bias = 0x84;      // 132
    private const int Clip = 32635;

    // 8-bit µ-law -> 16-bit linear PCM (little-endian bytes out). 160 µ-law in -> 320 PCM out.
    public static byte[] Decode(ReadOnlySpan<byte> mulaw)
    {
        var pcm = new byte[mulaw.Length * 2];
        for (int i = 0; i < mulaw.Length; i++)
        {
            int u = ~mulaw[i] & 0xFF;
            int t = ((u & 0x0F) << 3) + Bias;
            t <<= (u & 0x70) >> 4;
            t -= Bias;
            short s = (short)((u & 0x80) != 0 ? (Bias - t) : (t - Bias));
            pcm[2 * i] = (byte)(s & 0xFF);
            pcm[2 * i + 1] = (byte)((s >> 8) & 0xFF);
        }
        return pcm;
    }

    // 16-bit linear PCM (little-endian in) -> 8-bit µ-law. 320 PCM in -> 160 µ-law out.
    public static byte[] Encode(ReadOnlySpan<byte> pcm)
    {
        var mulaw = new byte[pcm.Length / 2];
        for (int i = 0; i < mulaw.Length; i++)
        {
            int sample = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8));   // sign-extend to int
            int sign = (sample >> 8) & 0x80;
            if (sign != 0) sample = -sample;
            if (sample > Clip) sample = Clip;
            sample += Bias;
            int exponent = Exponent(sample);
            int mantissa = (sample >> (exponent + 3)) & 0x0F;
            mulaw[i] = (byte)~(sign | (exponent << 4) | mantissa);
        }
        return mulaw;
    }

    private static int Exponent(int sample)
    {
        int exp = 7;
        for (int mask = 0x4000; (sample & mask) == 0 && exp > 0; mask >>= 1) exp--;
        return exp;
    }
}