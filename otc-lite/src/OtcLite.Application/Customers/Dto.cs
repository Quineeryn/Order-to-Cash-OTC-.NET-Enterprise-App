namespace OtcLite.Application.Customers;

public record CreateCustomerDto(
    string Code,
    string Name,
    string? TaxId,
    string? BillingAddress,
    string? ShippingAddress,
    decimal CreditLimit,
    bool IsActive
);

public record CustomerDto(Guid Id, string Code, string Name, bool IsActive);
public record CustomerCreatedDto(Guid Id, string Code);
