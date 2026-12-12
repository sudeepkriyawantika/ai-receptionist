public sealed class EmbeddingRow
{
    public string Key { get; set; } = "";              // PK: hash(modelId + text)
    public byte[] Vector { get; set; } = Array.Empty<byte>();   // the float[] as a BLOB
    public DateTime CreatedUtc { get; set; }
}