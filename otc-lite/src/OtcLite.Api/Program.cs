
using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using AutoMapper;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OtcLite.Application;
using OtcLite.Application.Customers;
using OtcLite.Infrastructure;
using Asp.Versioning.Builder;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using OtcLite.Api.Middleware;
using OtcLite.Api.Errors;
using Microsoft.AspNetCore.Http;

Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .WriteTo.File("logs/api-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.Host.UseSerilog((ctx, lc) => lc.ReadFrom.Configuration(ctx.Configuration));
// Add services to the container.
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services
    .AddControllers()
    .AddXmlSerializerFormatters()
    .AddXmlDataContractSerializerFormatters();

builder.Services.AddValidatorsFromAssemblyContaining<CreateCustomerValidator>();
// Jika file validator Update terpisah di assembly sama, baris di atas sudah meng-cover.
// (Tidak perlu baris ekstra.)

// builder.Services.AddDbContext<AppDbContext>(opt =>
//     opt.UseInMemoryDatabase("otc-dev"));

builder.Services
    .AddApiVersioning(o =>
    {
        o.DefaultApiVersion = new ApiVersion(1, 0);
        o.AssumeDefaultVersionWhenUnspecified = true;
        o.ReportApiVersions = true;
    })
    .AddApiExplorer(o =>
    {
        o.GroupNameFormat = "'v'VVV";
        o.SubstituteApiVersionInUrl = true;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var conn = builder.Configuration.GetConnectionString("SqlServer");
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlServer(conn, sql => sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)));

builder.Services.AddRateLimiter(options =>
{
    // ProblemDetails untuk 429
    options.OnRejected = async (ctx, token) =>
{
    var http = ctx.HttpContext;

    // Ambil policy name dari endpoint attribute
    var endpoint = http.GetEndpoint();
    var policyName = endpoint?
        .Metadata.GetMetadata<EnableRateLimitingAttribute>()?
        .PolicyName ?? "unknown";

    http.Response.StatusCode = StatusCodes.Status429TooManyRequests;

    int? retryAfterSec = null;
    if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
    {
        retryAfterSec = (int)Math.Ceiling(retry.TotalSeconds);
        http.Response.Headers.RetryAfter = retryAfterSec.ToString();
    }

    // identitas klien (sesuai partitioner-mu)
    var clientId = http.Request.Headers.TryGetValue("X-Client-Id", out var h) && !string.IsNullOrWhiteSpace(h)
        ? h.ToString()
        : (http.Connection.RemoteIpAddress?.ToString() ?? "anon");

    // log
    var logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("RateLimiter");
    logger.LogWarning("429 Too Many Requests. Policy={Policy}, Client={ClientId}, Path={Path}, RetryAfter={RetryAfter}",
        policyName, clientId, http.Request.Path, retryAfterSec);

    var pd = new Microsoft.AspNetCore.Mvc.ProblemDetails
    {
        Status = StatusCodes.Status429TooManyRequests,
        Title = "Too Many Requests",
        Type = "https://httpstatuses.com/429",
        Detail = "Rate limit exceeded. Please retry later.",
        Instance = http.Request.Path
    };
    pd.Extensions["policy"] = policyName;
    if (retryAfterSec.HasValue) pd.Extensions["retryAfterSeconds"] = retryAfterSec.Value;
    pd.Extensions["clientId"] = clientId;

    http.Response.ContentType = "application/problem+json";
    await http.Response.WriteAsJsonAsync(pd, token);
    };


    // Helper: identitas klien (X-Client-Id → IP → "anon")
    static string GetClientId(HttpContext ctx)
    {
        if (ctx.Request.Headers.TryGetValue("X-Client-Id", out var h) && !string.IsNullOrWhiteSpace(h))
            return h.ToString();
        var ip = ctx.Connection.RemoteIpAddress?.ToString();
        return string.IsNullOrWhiteSpace(ip) ? "anon" : ip!;
    }

    // Policy: READ — lebih longgar (contoh: 100 req/1 menit per client, burst 20)
    options.AddPolicy("read", httpContext =>
        RateLimitPartition.GetTokenBucketLimiter(
            partitionKey: GetClientId(httpContext),
            factory: _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = 100,                 // kapasitas bucket
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,                   // tolak langsung kalau habis
                ReplenishmentPeriod = TimeSpan.FromSeconds(60),
                TokensPerPeriod = 100,            // isi ulang 100/menit
                AutoReplenishment = true
            }));

    // Policy: WRITE — lebih ketat (contoh: 10 req/1 menit per client, burst 5)
    options.AddPolicy("write", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: GetClientId(httpContext),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,                 // maksimal 10 request
                Window = TimeSpan.FromMinutes(1), // per 1 menit
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            }));

    // (opsional) Global limiter ringan (concurrency) — contoh 200 concurrent requests total
    // options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    //     RateLimitPartition.GetConcurrencyLimiter("global", _ => new ConcurrencyLimiterOptions
    //     {
    //         PermitLimit = 200,
    //         QueueLimit = 0,
    //         QueueProcessingOrder = QueueProcessingOrder.OldestFirst
    //     }));
});



builder.Services.AddAutoMapper(typeof(AppMappingProfile));
builder.Services.AddValidatorsFromAssemblyContaining<CreateCustomerValidator>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddHealthChecks();
builder.Services.AddMemoryCache();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

var app = builder.Build();

app.UseExceptionHandler();

const string CorrelationHeader = "X-Correlation-Id";
app.Use(async (ctx, next) =>
{
    // ambil dari header kalau ada, kalau tidak generate
    var cid = ctx.Request.Headers.TryGetValue(CorrelationHeader, out var v) && !string.IsNullOrWhiteSpace(v)
                ? v.ToString()
                : Guid.NewGuid().ToString("n");

    ctx.Items[CorrelationHeader] = cid;
    ctx.Response.Headers[CorrelationHeader] = cid;

    // kalau pakai Serilog, enrich scope
    using (Serilog.Context.LogContext.PushProperty("CorrelationId", cid))
        await next();
});

app.UseSerilogRequestLogging();
//app.UseHttpsRedirection();

app.UseExceptionHandler(errApp =>
{
    errApp.Run(async context =>
    {
        var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
        var ex = feature?.Error;

        var pd = new ProblemDetails
        {
            Title = "Error",
            Detail = ex?.Message,
            Instance = context.Request.Path,
            Status = StatusCodes.Status500InternalServerError,
            Type = "https://otc-lite/errors/server-error",
        };

        switch (ex)
        {
            case KeyNotFoundException:
                pd.Status = StatusCodes.Status404NotFound;
                pd.Title = "Not Found";
                pd.Type = "https://otc-lite/errors/not-found";
                break;

            case ValidationException vex:
                pd.Status = StatusCodes.Status400BadRequest;
                pd.Title = "Validation failed";
                pd.Type = "https://otc-lite/errors/validation";
                pd.Extensions["errors"] = vex.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
                break;

            case InvalidOperationException:
                pd.Status = StatusCodes.Status409Conflict;
                pd.Title = "Conflict";
                pd.Type = "https://otc-lite/errors/conflict";
                break;
        }

        context.Response.ContentType = "application/problem+json";
        context.Response.StatusCode = pd.Status ?? StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsync(JsonSerializer.Serialize(pd));
    });
});

app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (DbUpdateConcurrencyException)
    {
        ctx.Response.StatusCode = StatusCodes.Status409Conflict;
        await ctx.Response.WriteAsJsonAsync(new
        {
            title = "Concurrency conflict",
            detail = "The resource was modified by another process. Refresh and retry with the latest ETag.",
            status = 409
        });
    }
});

app.UseRateLimiter();
app.UseMiddleware<IdempotencyMiddleware>();

app.MapControllers();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}


var summaries = new[]
{
    "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
};

app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast")
.WithOpenApi();

app.MapHealthChecks("/health");        // liveness
app.MapHealthChecks("/health/ready");  // readiness (sementara sama; nanti kita tambahkan DB check)


app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
