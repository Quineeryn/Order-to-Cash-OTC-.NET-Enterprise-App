namespace OtcLite.Tests;

using AutoMapper;
using FluentAssertions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OtcLite.Application;
using OtcLite.Application.Customers;
using OtcLite.Domain;
using OtcLite.Infrastructure;

public class CustomerServiceTests
{
    private static (CustomerService svc, AppDbContext db) MakeSvc()
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new AppDbContext(opt);
        db.Database.EnsureCreated();

        var mapper = new MapperConfiguration(cfg => cfg.AddProfile(new AppMappingProfile())).CreateMapper();
        IValidator<CreateCustomerDto> v = new CreateCustomerValidator();

        var svc = new CustomerService(db, v, mapper);
        return (svc, db);
    }

    [Fact]
    public async Task Create_Should_Create_And_Return_Id()
    {
        var (svc, _) = MakeSvc();
        var dto = new CreateCustomerDto { Code = "CUST-T1", Name = "Test", CreditLimit = 1000, IsActive = true };

        var created = await svc.CreateAsync(dto);

        created.Id.Should().NotBeEmpty();
        created.Code.Should().Be("CUST-T1");
    }

    [Fact]
    public async Task Create_Should_Throw_On_Duplicate_Code()
    {
        var (svc, _) = MakeSvc();
        await svc.CreateAsync(new CreateCustomerDto { Code = "DUP", Name = "A", CreditLimit = 0, IsActive = true });

        var act = async () => await svc.CreateAsync(new CreateCustomerDto { Code = "DUP", Name = "B", CreditLimit = 0, IsActive = true });

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*already exists*");
    }

    [Fact]
    public async Task GetById_Should_Throw_When_NotFound()
    {
        var (svc, _) = MakeSvc();
        var act = async () => await svc.GetByIdAsync(Guid.NewGuid());
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }
}
