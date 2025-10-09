using AutoMapper;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OtcLite.Infrastructure;

namespace OtcLite.Application.Customers;

public interface ICustomerService
{
    Task<CustomerCreatedDto> CreateAsync(CreateCustomerDto dto);
    Task<CustomerDto> GetByIdAsync(Guid id);
}

public class CustomerService : ICustomerService
{
    private readonly AppDbContext _db;
    private readonly IValidator<CreateCustomerDto> _validator;
    private readonly IMapper _mapper;

    public CustomerService(AppDbContext db, IValidator<CreateCustomerDto> validator, IMapper mapper)
    {
        _db = db;
        _validator = validator;
        _mapper = mapper;
    }

    public async Task<CustomerCreatedDto> CreateAsync(CreateCustomerDto dto)
    {
        await _validator.ValidateAndThrowAsync(dto);

        // Unik Code
        var exists = await _db.Customers.AnyAsync(c => c.Code == dto.Code);
        if (exists) throw new InvalidOperationException("Customer code already exists.");

        var entity = _mapper.Map<OtcLite.Domain.Customer>(dto);
        _db.Customers.Add(entity);
        await _db.SaveChangesAsync();

        return new CustomerCreatedDto
        {
            Id = entity.Id,
            Code = entity.Code
        };
    }

    public async Task<CustomerDto> GetByIdAsync(Guid id)
    {
        var e = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new KeyNotFoundException("Customer not found.");
        return _mapper.Map<CustomerDto>(e);
    }
}
