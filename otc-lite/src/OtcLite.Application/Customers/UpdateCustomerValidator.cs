using FluentValidation;

namespace OtcLite.Application.Customers;

public class UpdateCustomerValidator : AbstractValidator<UpdateCustomerDto>
{
    public UpdateCustomerValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
    }
}
