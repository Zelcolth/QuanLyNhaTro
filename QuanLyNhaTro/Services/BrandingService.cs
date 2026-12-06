using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using QuanLyNhaTro.Data;

namespace QuanLyNhaTro.Services;

public interface IBrandingService
{
    Task<string> GetDisplayNameAsync(CancellationToken cancellationToken = default);
    void InvalidateCache();
}

public sealed class BrandingService : IBrandingService
{
    public const string DefaultBrandName = "Quản lý nhà trọ";
    private const string CacheKey = "Branding:DisplayName";

    private readonly ApplicationDbContext _context;
    private readonly IMemoryCache _cache;

    public BrandingService(ApplicationDbContext context, IMemoryCache cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<string> GetDisplayNameAsync(CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(CacheKey, out string? cachedName) && !string.IsNullOrWhiteSpace(cachedName))
        {
            return cachedName;
        }

        var boardingHouseName = await _context.SystemConfigs
            .AsNoTracking()
            .OrderBy(item => item.ConfigId)
            .Select(item => item.BoardingHouseName)
            .FirstOrDefaultAsync(cancellationToken);

        var displayName = FormatDisplayName(boardingHouseName);
        _cache.Set(CacheKey, displayName, TimeSpan.FromMinutes(30));
        return displayName;
    }

    public void InvalidateCache()
    {
        _cache.Remove(CacheKey);
    }

    public static string FormatDisplayName(string? boardingHouseName)
    {
        var trimmed = boardingHouseName?.Trim();
        return string.IsNullOrWhiteSpace(trimmed)
            ? DefaultBrandName
            : $"{DefaultBrandName} {trimmed}";
    }
}

public sealed class BrandingViewDataFilter : IAsyncResultFilter
{
    private readonly IBrandingService _brandingService;

    public BrandingViewDataFilter(IBrandingService brandingService)
    {
        _brandingService = brandingService;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult viewResult)
        {
            viewResult.ViewData["BrandName"] = await _brandingService.GetDisplayNameAsync(
                context.HttpContext.RequestAborted);
        }

        await next();
    }
}
