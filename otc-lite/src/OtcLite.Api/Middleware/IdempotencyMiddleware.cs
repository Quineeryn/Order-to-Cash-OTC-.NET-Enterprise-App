using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace OtcLite.Api.Middleware;

public class IdempotencyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<IdempotencyMiddleware> _log;
    private readonly IMemoryCache _cache;

    private static readonly TimeSpan TTL = TimeSpan.FromMinutes(5);

    public IdempotencyMiddleware(RequestDelegate next, ILogger<IdempotencyMiddleware> log, IMemoryCache cache)
    {
        _next = next;
        _log  = log;
        _cache = cache;
    }

    public async Task Invoke(HttpContext ctx)
    {
        // Hanya POST & ada header Idempotency-Key
        if (!HttpMethods.IsPost(ctx.Request.Method) ||
            !ctx.Request.Headers.TryGetValue("Idempotency-Key", out var keyVals))
        {
            await _next(ctx);
            return;
        }

        var idemKey = keyVals.ToString().Trim();
        if (string.IsNullOrEmpty(idemKey))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            await ctx.Response.WriteAsJsonAsync(new { title = "Invalid Idempotency-Key" });
            return;
        }

        // Hash: key + path + body
        ctx.Request.EnableBuffering();
        string body;
        using (var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            body = await reader.ReadToEndAsync();
            ctx.Request.Body.Position = 0;
        }

        string signature;
        using (var sha = SHA256.Create())
        {
            var data = Encoding.UTF8.GetBytes($"{idemKey}|{ctx.Request.Path}|{body}");
            signature = Convert.ToHexString(sha.ComputeHash(data));
        }
        var cacheKey = $"idem:{signature}";

        if (_cache.TryGetValue(cacheKey, out CachedResponse? hit) && hit is not null)
        {
            _log.LogInformation("Idempotency hit: {Key}", cacheKey);

            ctx.Response.StatusCode = hit.StatusCode;

            foreach (var (name, value) in hit.Headers)
            {
                if (!string.IsNullOrEmpty(value))
                    ctx.Response.Headers[name] = value!;
            }

            if (hit.Body is not null)
            {
                if (!string.IsNullOrEmpty(hit.ContentType))
                    ctx.Response.ContentType = hit.ContentType!;
                await ctx.Response.Body.WriteAsync(hit.Body, 0, hit.Body.Length);
            }
            return;
        }

        var originalBody = ctx.Response.Body;
        await using var buffer = new MemoryStream();
        ctx.Response.Body = buffer;

        try
        {
            await _next(ctx); // jalankan pipeline

            var statusCode = ctx.Response.StatusCode;
            var isSuccess = statusCode >= 200 && statusCode < 300;

            if (isSuccess)
            {
                buffer.Position = 0;
                var bytes = buffer.ToArray();

                var headersToPersist = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                foreach (var h in ctx.Response.Headers)
                {
                    if (string.Equals(h.Key, "Location", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(h.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                    {
                        headersToPersist[h.Key] = h.Value.ToString();
                    }
                }

                var cached = new CachedResponse
                {
                    StatusCode = ctx.Response.StatusCode,
                    Headers = headersToPersist,
                    Body = bytes.Length > 0 ? bytes : null,
                    ContentType = ctx.Response.ContentType
                };

                _cache.Set(cacheKey, cached, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TTL,
                    Size = (cached.Body?.Length ?? 0) + 512 // optional: jika pakai MemoryCache with size limit
                });

                buffer.Position = 0;
                await buffer.CopyToAsync(originalBody);
            }
        }
        finally
        {
            ctx.Response.Body = originalBody;
        }
    }

    // ⚙️ Null-safe DTO untuk cache
    private sealed class CachedResponse
    {
        public int StatusCode { get; set; }
        public Dictionary<string, string?> Headers { get; set; } = new();
        public byte[]? Body { get; set; }
        public string? ContentType { get; set; }
    }
}
