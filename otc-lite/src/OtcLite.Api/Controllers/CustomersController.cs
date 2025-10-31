using Microsoft.AspNetCore.Mvc;
using OtcLite.Application.Customers;
using Asp.Versioning;
using Microsoft.AspNetCore.RateLimiting;
using System.Xml.Serialization;
using System.Globalization;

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
    [EnableRateLimiting("write")]
    [HttpPost]
    [Consumes("application/xml", "application/json")]
    [ProducesResponseType(typeof(CustomerCreatedDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CustomerCreatedDto>> Create([FromBody] CreateCustomerDto dto)
    {
        var result = await _svc.CreateAsync(dto);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    // GET by id
    [EnableRateLimiting("read")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(CustomerDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerDto>> GetById(Guid id)
    {
        var dto = await _svc.GetByIdAsync(id); // lempar KeyNotFoundException kalau tidak ada → ditangani global handler (disarankan)
        Response.Headers.ETag = $"W/\"{dto.ETag}\"";
        return Ok(dto);
    }

    // GET list (paging + search), returns XML/JSON
    [EnableRateLimiting("read")]
    [HttpGet]
    public async Task<ActionResult<CustomersPageDto>> List(
     [FromQuery] int page = 1,
     [FromQuery] int pageSize = 20,
     [FromQuery] string? search = null,
     [FromQuery] string? sort = "code",   // code|name|creditLimit|isActive
     [FromQuery] string? dir = "asc")    // asc|desc
    {
        if (page <= 0) page = 1;
        if (pageSize <= 0 || pageSize > 100) pageSize = 20;

        var res = await _svc.ListAsync(page, pageSize, search, sort, dir);

        Response.Headers["X-Total-Count"] = res.Total.ToString();

        var payload = new CustomersPageDto
        {
            Items = res.Items.ToList(),
            Total = res.Total,
            Page = res.Page,
            PageSize = res.PageSize,
            Search = res.Search
        };

        return Ok(payload);
    }


    // PUT: update by id
    [EnableRateLimiting("write")]
    [HttpPut("{id:guid}")]
    [Consumes("application/json", "application/xml")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCustomerDto dto, [FromHeader(Name = "If-Match")] string? ifMatch = null)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
        {
            // 428 Precondition Required lebih tepat untuk If-Match yang hilang
            return Problem(title: "Missing If-Match header", statusCode: 428);
        }

        var tag = NormalizeETag(ifMatch);

        await _svc.UpdateAsync(id, dto, tag);
        return NoContent();

    }

    [EnableRateLimiting("write")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        await _svc.DeleteAsync(id);
        return NoContent();
    }

    /// <summary>Export Customers sebagai CSV (ikut search & sort).</summary>
[ProducesResponseType(StatusCodes.Status200OK)]
[EnableRateLimiting("read")]
[HttpGet("export")]
[Produces("text/csv")]
public async Task Export(
    [FromQuery] string? search = null,
    [FromQuery] string? sort   = "code",   // code|name|creditLimit|isActive
    [FromQuery] string? dir    = "asc")    // asc|desc
{
    // Validasi ringan parameter (opsional — atau pakai ProblemDetails 400)
    var allowedSort = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "code","name","creditLimit","isActive" };
    var allowedDir  = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "asc","desc" };
    if (!allowedSort.Contains(sort ?? "code")) sort = "code";
    if (!allowedDir.Contains(dir ?? "asc")) dir = "asc";

    Response.ContentType = "text/csv; charset=utf-8";
    var fileName = $"customers_{DateTime.UtcNow:yyyyMMdd}.csv";
    Response.Headers.ContentDisposition = $@"attachment; filename=""{fileName}""";

    // Tulis CSV streaming
    await using var writer = new StreamWriter(Response.Body);

    // Header
    await writer.WriteLineAsync("Code,Name,CreditLimit,IsActive");

    // Escape helper
    static string Csv(string? s)
    {
        s ??= string.Empty;
        // escape double quote → ""
        if (s.Contains('"') || s.Contains(',') || s.Contains('\n') || s.Contains('\r'))
            return $"\"{s.Replace("\"", "\"\"")}\"";
        return s;
    }

    await foreach (var r in _svc.StreamExportAsync(search, sort, dir))
    {
        var code   = Csv(r.Code);
        var name   = Csv(r.Name);
        var credit = r.CreditLimit.ToString("0.##", CultureInfo.InvariantCulture);
        var active = r.IsActive ? "true" : "false";

        await writer.WriteLineAsync($"{code},{name},{credit},{active}");
        // (opsional) flush per batch besar; skip flush setiap row demi performa
    }

    await writer.FlushAsync();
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

    private static string NormalizeETag(string etag)
    {
        var t = etag.Trim();

        // Contoh header: W/"base64..." atau "base64..."
        if (t.StartsWith("W/")) t = t.Substring(2).Trim();
        if (t.StartsWith("\"") && t.EndsWith("\"") && t.Length >= 2)
            t = t.Substring(1, t.Length - 2);

        return t;
    }

}
