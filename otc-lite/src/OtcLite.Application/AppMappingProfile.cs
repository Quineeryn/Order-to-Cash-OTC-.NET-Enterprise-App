using AutoMapper;
using OtcLite.Domain;
using OtcLite.Application.Customers;

namespace OtcLite.Application;

public class AppMappingProfile : Profile
{
    public AppMappingProfile()
    {
        CreateMap<CreateCustomerDto, Customer>();
        CreateMap<Customer, CustomerDto>();

        CreateMap<OtcLite.Domain.Customer, CustomerDto>()
            .ForMember(d => d.ETag, o => o.MapFrom(s => Convert.ToBase64String(s.Rowversion)));
    }
}
