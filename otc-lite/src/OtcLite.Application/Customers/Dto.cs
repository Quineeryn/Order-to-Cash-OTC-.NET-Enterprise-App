using System.Xml.Serialization;

namespace OtcLite.Application.Customers;

[XmlRoot("Customer")]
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

public class UpdateCustomerDto
{
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    public string? BillingAddress { get; set; }
    public string? ShippingAddress { get; set; }
    public decimal CreditLimit { get; set; }
    public bool IsActive { get; set; }
}


[XmlRoot("Customer")]
public class CustomerDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
    public string ETag { get; set; } = "";

}

[XmlRoot("CustomerCreated")]
public class CustomerCreatedDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
}
