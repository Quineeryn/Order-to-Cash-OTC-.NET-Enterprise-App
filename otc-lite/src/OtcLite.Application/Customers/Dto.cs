using System.Xml.Serialization;

namespace OtcLite.Application.Customers;

[XmlRoot("Customer")] // bisa kirim <Customer> sebagai root
public class CreateCustomerDto
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    public string? BillingAddress { get; set; }
    public string? ShippingAddress { get; set; }
    public decimal CreditLimit { get; set; }
    public bool IsActive { get; set; }
}

public record CustomerDto(Guid Id, string Code, string Name, bool IsActive);
public record CustomerCreatedDto(Guid Id, string Code);
