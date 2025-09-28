namespace OtcLite.Domain;

public class Customer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string name { get; set; } = string.Empty;
}
