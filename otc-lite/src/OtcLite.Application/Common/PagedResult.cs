namespace OtcLite.Application.Common;

public sealed class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; }
    public int Total { get; }
    public int Page { get; }
    public int PageSize { get; }
    public string? Search { get; }

    public PagedResult(IReadOnlyList<T> items, int total, int page, int pageSize, string? search)
    {
        Items   = items;
        Total   = total;
        Page    = page;
        PageSize= pageSize;
        Search  = string.IsNullOrWhiteSpace(search) ? null : search;
    }
}
