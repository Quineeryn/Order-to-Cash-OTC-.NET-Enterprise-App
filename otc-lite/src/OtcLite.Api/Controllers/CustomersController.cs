using Microsoft.AspNetCore.Mvc;
using OtcLite.Application.Customers;
using Asp.Versioning;

namespace OtcLite.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/customers")]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _svc;
    public CustomersController(ICustomerService svc) => _svc = svc;

    [HttpPost]
    [Produces("application/xml", "application/json")]
    [Consumes("application/xml", "application/json")]
    public async Task<ActionResult<CustomerCreatedDto>> Create([FromBody] CreateCustomerDto dto)
    {
        var result = await _svc.CreateAsync(dto);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet("{id:guid}")]
    [Produces("application/xml", "application/json")]
    public async Task<ActionResult<CustomerDto>> GetById(Guid id)
        => Ok(await _svc.GetByIdAsync(id));
}
