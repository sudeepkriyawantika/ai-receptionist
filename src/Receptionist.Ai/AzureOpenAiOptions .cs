namespace Receptionist.Ai;

public class AzureOpenAiOptions
{
    public string Endpoint { get; set; }
    public string ApiKey { get; set; }
    public string DeploymentName { get; set; }
    public string EmbeddingDeploymentName { get; set; }
    public string? EmbeddingEndpoint { get; set; }
    public string? EmbeddingApiKey { get; set; }
}
