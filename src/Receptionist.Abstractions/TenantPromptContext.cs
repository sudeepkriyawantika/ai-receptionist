namespace Receptionist.Abstractions
{
    public class TenantPromptContext
    {
        public TenantPromptContext(string TenantId, string BusinessName, string AgentName, string Location, string TimeZoneId, BusinessHours BusinessHours, string ToneInstructions, 
            string ServiceArea, IReadOnlyList<TenantServiceInfo> Services, string OffTopicReply, string? PromptAdditions = null, string? ForbiddenTopics = null)
        {
            this.TenantId = TenantId;
            this.BusinessName = BusinessName;
            this.AgentName = AgentName;
            this.Location = Location;
            this.TimeZoneId = TimeZoneId;
            this.BusinessHours = BusinessHours;
            this.ToneInstructions = ToneInstructions;
            this.ServiceArea = ServiceArea;
            this.Services = Services;
            this.OffTopicReply = OffTopicReply;
            this.PromptAdditions = PromptAdditions;
            this.ForbiddenTopics = ForbiddenTopics;
        }
        public string TenantId { get; }
        public string BusinessName { get; }
        public string AgentName { get; }
        public string Location { get; }
        public string TimeZoneId { get; }
        public BusinessHours BusinessHours { get; }
        public string ToneInstructions { get; }
        public string ServiceArea { get; }
        public IReadOnlyList<TenantServiceInfo> Services { get; }
        public string OffTopicReply { get; }
        public string? PromptAdditions { get; }
        public string? ForbiddenTopics { get; }
    }
}
