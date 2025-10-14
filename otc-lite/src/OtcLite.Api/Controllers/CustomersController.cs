using Microsoft.AspNetCore.Mvc;
using OtcLite.Application.Customers;
using Asp.Versioning;
using System.Xml.Serialization;

namespace OtcLite.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/customers")]
[Produces("application/xml", "application/json")]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _svc;
    public CustomersController(ICustomerService svc) => _svc = svc;

    // POST: create (XML/JSON)
    [HttpPost]
    [Consumes("application/xml", "application/json")]
    public async Task<ActionResult<CustomerCreatedDto>> Create([FromBody] CreateCustomerDto dto)
    {
        var result = await _svc.CreateAsync(dto);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    // GET by id
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CustomerDto>> GetById(Guid id)
    {
        var dto = await _svc.GetByIdAsync(id); // lempar KeyNotFoundException kalau tidak ada → ditangani global handler (disarankan)
        return Ok(dto);
    }

    // GET list (paging + search), returns XML/JSON
    [HttpGet]
    public async Task<ActionResult<CustomersPageDto>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null)
    {
        if (page <= 0) page = 1;
        if (pageSize <= 0 || pageSize > 100) pageSize = 20;

        var result = await _svc.ListAsync(page, pageSize, search);
        var items = result.Items;
        var total = result.Total;

        // header total untuk klien yang butuh
        Response.Headers["X-Total-Count"] = total.ToString();

        // bentuk respons yang enak untuk XML & JSON
        var payload = new CustomersPageDto
        {
            Items = items.ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize,
            Search = string.IsNullOrWhiteSpace(search) ? null : search
        };

        return Ok(payload);
    }

    // PUT: update by id
[HttpPut("{id:guid}")]
[Consumes("application/json", "application/xml")]
public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCustomerDto dto)
{
    await _svc.UpdateAsync(id, dto);
    return NoContent();
}

    // DELETE by id
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        await _svc.DeleteAsync(id);
        return NoContent();
    }
}

// Wrapper untuk respons list agar XML rapi (bukan anonymous object)
[XmlRoot("CustomersPage")]
public class CustomersPageDto
{
    [XmlArray("Items")]
    [XmlArrayItem("Customer")]
    public List<CustomerDto> Items { get; set; } = new();

    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }

    [XmlElement(IsNullable = true)]
    public string? Search { get; set; }
}