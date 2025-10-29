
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
using OtcLite.Api.Middleware;
using OtcLite.Api.Errors;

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


builder.Services.AddAutoMapper(typeof(AppMappingProfile));
builder.Services.AddValidatorsFromAssemblyContaining<CreateCustomerValidator>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddHealthChecks();
builder.Services.AddMemoryCache();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();    

var app = builder.Build();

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
app.UseExceptionHandler();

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
