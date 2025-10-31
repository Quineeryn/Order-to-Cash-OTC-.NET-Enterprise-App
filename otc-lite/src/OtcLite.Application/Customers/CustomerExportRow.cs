namespace OtcLite.Application.Customers;

public sealed class CustomerExportRow
{
    public string Code { get; init; } = default!;
    public string Name { get; init; } = default!;
    public decimal CreditLimit { get; init; }
    public bool IsActive { get; init; }
}
