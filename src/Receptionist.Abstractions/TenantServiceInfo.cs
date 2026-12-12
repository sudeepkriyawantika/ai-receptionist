namespace Receptionist.Abstractions
{
    public class TenantServiceInfo
    {
        public TenantServiceInfo(string Id, string Name, string Description, int DurationMinutes, string? PriceInfo)
        {
            this.Id = Id;
            this.Name = Name;
            this.Description = Description;
            this.DurationMinutes = DurationMinutes;
            this.PriceInfo = PriceInfo;
        }

        public string Name { get; }
        public string Description { get; }
        public int DurationMinutes { get; }
        public string? PriceInfo { get; }
        public string Id { get; }   
    }
}
