using AutoMapper;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OtcLite.Infrastructure;
using OtcLite.Application.Common;
using AutoMapper.QueryableExtensions; 
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OtcLite.Application.Customers;

public interface ICustomerService
{
    Task<CustomerCreatedDto> CreateAsync(CreateCustomerDto dto);
    Task<CustomerDto> GetByIdAsync(Guid id);
    Task UpdateAsync(Guid id, UpdateCustomerDto dto, string ifMatchBase64);
    Task DeleteAsync(Guid id);
    Task<PagedResult<CustomerDto>> ListAsync(int page, int pageSize, string? search, string? sort, string? dir);
     IAsyncEnumerable<CustomerExportRow> StreamExportAsync(string? search, string? sort, string? dir);
    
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

        return new CustomerCreatedDto { Id = entity.Id, Code = entity.Code };
    }

    public async Task<CustomerDto> GetByIdAsync(Guid id)
    {
        var e = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new KeyNotFoundException("Customer not found.");
        return _mapper.Map<CustomerDto>(e);
    }

    // ⬇️ Implementasi ListAsync
    public async Task<(IReadOnlyList<CustomerDto> Items, int Total)> ListAsync(int page, int pageSize, string? search)
    {
        if (page <= 0) page = 1;
        if (pageSize <= 0 || pageSize > 100) pageSize = 20;

        var q = _db.Customers.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            q = q.Where(x => x.Code.Contains(search) || x.Name.Contains(search));
        }

        var total = await q.CountAsync();

        var entities = await q.OrderBy(x => x.Code)
                              .Skip((page - 1) * pageSize)
                              .Take(pageSize)
                              .ToListAsync();

        var items = entities.Select(e => _mapper.Map<CustomerDto>(e)).ToList();

        return (items, total);
    }

    public async Task UpdateAsync(Guid id, UpdateCustomerDto dto, string ifMatchBase64)
    {
        // Ambil entity
        var customer = await _db.Customers
            .SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new KeyNotFoundException("Customer not found.");

        // Decode ETag (base64 → byte[])
        var expected = Convert.FromBase64String(ifMatchBase64 ?? string.Empty);

        // Cek RowVersion (optimistic concurrency)
        if (customer.Rowversion is null || !customer.Rowversion.SequenceEqual(expected))
            throw new DbUpdateConcurrencyException("ETag does not match current version.");

        // Map field yang boleh diubah
        customer.Name = dto.Name;
        customer.TaxId = dto.TaxId;
        customer.BillingAddress = dto.BillingAddress;
        customer.ShippingAddress = dto.ShippingAddress;
        customer.CreditLimit = dto.CreditLimit;
        customer.IsActive = dto.IsActive;

        await _db.SaveChangesAsync();
    }

    public async Task DeleteAsync(Guid id)
    {
        var customer = await _db.Customers
            .SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new KeyNotFoundException("Customer not found.");

        _db.Customers.Remove(customer);
        await _db.SaveChangesAsync();
    }


    public async Task<PagedResult<CustomerDto>> ListAsync(
    int page, int pageSize, string? search, string? sort, string? dir)
    {
        var q = _db.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(c => EF.Functions.Like(c.Code, $"%{term}%")
                          || EF.Functions.Like(c.Name, $"%{term}%"));
        }

        var isDesc = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
        switch ((sort ?? "code").ToLowerInvariant())
        {
            case "name": q = isDesc ? q.OrderByDescending(c => c.Name) : q.OrderBy(c => c.Name); break;
            case "creditlimit": q = isDesc ? q.OrderByDescending(c => c.CreditLimit) : q.OrderBy(c => c.CreditLimit); break;
            case "isactive": q = isDesc ? q.OrderByDescending(c => c.IsActive) : q.OrderBy(c => c.IsActive); break;
            case "code":
            default: q = isDesc ? q.OrderByDescending(c => c.Code) : q.OrderBy(c => c.Code); break;
        }

        var total = await q.CountAsync();

        var items = await q
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ProjectTo<CustomerDto>(_mapper.ConfigurationProvider)
            .ToListAsync();

        return new PagedResult<CustomerDto>(items, total, page, pageSize, search);
    }

    public IAsyncEnumerable<CustomerExportRow> StreamExportAsync(string? search, string? sort, string? dir)
    {
        var q = BuildQuery(search, sort, dir)
            .Select(c => new CustomerExportRow
            {
                Code = c.Code,
                Name = c.Name,
                CreditLimit = c.CreditLimit,
                IsActive = c.IsActive
            });

        return q.AsAsyncEnumerable();
    }
    
     private IQueryable<Domain.Customer> BuildQuery(string? search, string? sort, string? dir)
    {
        var q = _db.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(c => EF.Functions.Like(c.Code, $"%{term}%")
                          || EF.Functions.Like(c.Name, $"%{term}%"));
        }

        var isDesc = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
        switch ((sort ?? "code").ToLowerInvariant())
        {
            case "name":        q = isDesc ? q.OrderByDescending(c => c.Name)        : q.OrderBy(c => c.Name);        break;
            case "creditlimit": q = isDesc ? q.OrderByDescending(c => c.CreditLimit) : q.OrderBy(c => c.CreditLimit); break;
            case "isactive":    q = isDesc ? q.OrderByDescending(c => c.IsActive)    : q.OrderBy(c => c.IsActive);    break;
            case "code":
            default:            q = isDesc ? q.OrderByDescending(c => c.Code)        : q.OrderBy(c => c.Code);        break;
        }

        return q;
    }

}