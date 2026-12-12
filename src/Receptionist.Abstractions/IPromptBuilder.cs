namespace Receptionist.Abstractions
{
    public interface IPromptBuilder
    {
        string BuildSystemPrompt(TenantPromptContext tenant);
    }
}
