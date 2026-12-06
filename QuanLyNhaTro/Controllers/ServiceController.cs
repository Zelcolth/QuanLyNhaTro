using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaTro.Data;
using QuanLyNhaTro.Models;
using QuanLyNhaTro.ViewModels;

namespace QuanLyNhaTro.Controllers;

[Authorize]
public class ServiceController : Controller
{
    private readonly ApplicationDbContext _context;

    public ServiceController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await BuildIndexViewModelAsync());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateUtilityPrices(
        [Bind(Prefix = "UtilityPrices")] UtilityPricingConfigViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View("Index", await BuildIndexViewModelAsync(model));
        }

        var config = await _context.SystemConfigs
            .OrderBy(item => item.ConfigId)
            .FirstOrDefaultAsync();

        if (config is null)
        {
            config = new SystemConfig();
            _context.SystemConfigs.Add(config);
        }

        config.ElectricityPrice = model.ElectricityPrice;
        config.WaterPrice = model.WaterPrice;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu đơn giá điện và nước. Vui lòng kiểm tra dữ liệu và thử lại.");
            return View("Index", await BuildIndexViewModelAsync(model));
        }

        TempData["UtilityPriceSuccessMessage"] = "Đã lưu đơn giá điện và nước.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new ServiceFormViewModel
        {
            DefaultPrice = 0m,
            DefaultFreeQuantity = 0,
            IsMandatory = false,
            IsActive = true
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ServiceFormViewModel model)
    {
        NormalizeCreateInput(model);
        ValidateNormalizedFields(model, validateCode: true, validateName: true);

        if (!string.IsNullOrWhiteSpace(model.ServiceCode)
            && await _context.Services.AsNoTracking().AnyAsync(service => service.ServiceCode == model.ServiceCode))
        {
            ModelState.AddModelError(nameof(model.ServiceCode), "Mã dịch vụ đã tồn tại. Vui lòng nhập mã khác.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var service = new Service
        {
            ServiceCode = model.ServiceCode,
            ServiceName = model.ServiceName,
            UnitName = model.UnitName,
            DefaultPrice = model.DefaultPrice,
            DefaultFreeQuantity = model.DefaultFreeQuantity,
            IsMandatory = model.IsMandatory,
            IsActive = model.IsActive,
            Description = model.Description
        };

        _context.Services.Add(service);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception)
        {
            if (IsUniqueConstraintViolation(exception))
            {
                ModelState.AddModelError(
                    nameof(model.ServiceCode),
                    "Mã dịch vụ đã tồn tại (có thể vừa được tạo ở phiên khác). Vui lòng nhập mã khác.");
            }
            else
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể lưu dịch vụ. Vui lòng kiểm tra lại dữ liệu và thử lại.");
            }

            return View(model);
        }

        TempData["SuccessMessage"] = $"Đã thêm dịch vụ \"{service.ServiceName}\" thành công.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        var service = await _context.Services
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ServiceId == id);

        if (service is null)
        {
            return NotFound();
        }

        var isUsedByContracts = await _context.ContractServices
            .AsNoTracking()
            .AnyAsync(item => item.ServiceId == service.ServiceId);

        return View(MapViewModel(service, isUsedByContracts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ServiceFormViewModel model)
    {
        if (id != model.ServiceId)
        {
            return NotFound();
        }

        var service = await _context.Services
            .FirstOrDefaultAsync(item => item.ServiceId == id);

        if (service is null)
        {
            return NotFound();
        }

        var isUsedByContracts = await _context.ContractServices
            .AsNoTracking()
            .AnyAsync(item => item.ServiceId == service.ServiceId);

        // Keep ServiceCode immutable after creation to preserve business identity.
        model.ServiceCode = service.ServiceCode;
        ModelState.Remove(nameof(model.ServiceCode));

        // Lock ServiceName and UnitName once any contract registration references this service.
        if (isUsedByContracts)
        {
            model.ServiceName = service.ServiceName;
            model.UnitName = service.UnitName;
            ModelState.Remove(nameof(model.ServiceName));
            ModelState.Remove(nameof(model.UnitName));
        }
        else
        {
            model.ServiceName = model.ServiceName?.Trim() ?? string.Empty;
            model.UnitName = NormalizeOptionalText(model.UnitName);
        }

        model.Description = NormalizeOptionalText(model.Description);
        model.IsUsedByContracts = isUsedByContracts;

        ValidateNormalizedFields(model, validateCode: false, validateName: !isUsedByContracts);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (!isUsedByContracts)
        {
            service.ServiceName = model.ServiceName;
            service.UnitName = model.UnitName;
        }

        service.DefaultPrice = model.DefaultPrice;
        service.DefaultFreeQuantity = model.DefaultFreeQuantity;
        service.IsMandatory = model.IsMandatory;
        service.IsActive = model.IsActive;
        service.Description = model.Description;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!await _context.Services.AnyAsync(item => item.ServiceId == id))
            {
                return NotFound();
            }

            ModelState.AddModelError(
                string.Empty,
                "Dữ liệu dịch vụ đã được thay đổi bởi người khác. Vui lòng tải lại trang và thử lại.");
            return View(model);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Không thể cập nhật dịch vụ. Vui lòng kiểm tra lại dữ liệu và thử lại.");
            return View(model);
        }

        TempData["SuccessMessage"] = $"Đã cập nhật dịch vụ \"{service.ServiceName}\" thành công.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var service = await _context.Services.FindAsync(id);

        if (service is null)
        {
            return NotFound();
        }

        service.IsActive = !service.IsActive;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            TempData["ErrorMessage"] = "Không thể cập nhật trạng thái cung cấp dịch vụ. Vui lòng thử lại.";
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = service.IsActive
            ? $"Đã bật cung cấp dịch vụ \"{service.ServiceName}\"."
            : $"Đã ngừng cung cấp đăng ký mới cho dịch vụ \"{service.ServiceName}\". Các hợp đồng đang sử dụng không bị ảnh hưởng.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var service = await _context.Services.FindAsync(id);

        if (service is null)
        {
            return NotFound();
        }

        var isUsedByContracts = await _context.ContractServices
            .AsNoTracking()
            .AnyAsync(item => item.ServiceId == id);

        if (isUsedByContracts)
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa dịch vụ \"{service.ServiceName}\" vì đã có hợp đồng đăng ký sử dụng. Hãy chuyển sang trạng thái Ngừng cung cấp nếu không còn cho đăng ký mới.";
            return RedirectToAction(nameof(Index));
        }

        _context.Services.Remove(service);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa dịch vụ \"{service.ServiceName}\" vì dữ liệu đang được tham chiếu bởi hợp đồng. Hãy chuyển sang trạng thái Ngừng cung cấp.";
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = $"Đã xóa dịch vụ \"{service.ServiceName}\" thành công.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<ServiceIndexViewModel> BuildIndexViewModelAsync(
        UtilityPricingConfigViewModel? utilityPrices = null)
    {
        var services = await _context.Services
            .AsNoTracking()
            .OrderByDescending(service => service.IsActive)
            .ThenByDescending(service => service.IsMandatory)
            .ThenBy(service => service.ServiceName)
            .ThenBy(service => service.ServiceCode)
            .ToListAsync();

        var usedServiceIds = await _context.ContractServices
            .AsNoTracking()
            .Select(item => item.ServiceId)
            .Distinct()
            .ToListAsync();

        if (utilityPrices is null)
        {
            var config = await _context.SystemConfigs
                .AsNoTracking()
                .OrderBy(item => item.ConfigId)
                .FirstOrDefaultAsync();

            utilityPrices = config is null
                ? new UtilityPricingConfigViewModel()
                : new UtilityPricingConfigViewModel
                {
                    ElectricityPrice = config.ElectricityPrice,
                    WaterPrice = config.WaterPrice
                };
        }

        return new ServiceIndexViewModel
        {
            Services = services,
            UsedServiceIds = usedServiceIds.ToHashSet(),
            UtilityPrices = utilityPrices
        };
    }

    private static ServiceFormViewModel MapViewModel(Service service, bool isUsedByContracts)
    {
        return new ServiceFormViewModel
        {
            ServiceId = service.ServiceId,
            ServiceCode = service.ServiceCode,
            ServiceName = service.ServiceName,
            UnitName = service.UnitName,
            DefaultPrice = service.DefaultPrice,
            DefaultFreeQuantity = service.DefaultFreeQuantity,
            IsMandatory = service.IsMandatory,
            IsActive = service.IsActive,
            Description = service.Description,
            IsUsedByContracts = isUsedByContracts
        };
    }

    private static void NormalizeCreateInput(ServiceFormViewModel model)
    {
        model.ServiceCode = model.ServiceCode?.Trim().ToUpperInvariant() ?? string.Empty;
        model.ServiceName = model.ServiceName?.Trim() ?? string.Empty;
        model.UnitName = NormalizeOptionalText(model.UnitName);
        model.Description = NormalizeOptionalText(model.Description);
    }

    private void ValidateNormalizedFields(
        ServiceFormViewModel model,
        bool validateCode,
        bool validateName)
    {
        if (validateCode && string.IsNullOrWhiteSpace(model.ServiceCode))
        {
            ModelState.Remove(nameof(model.ServiceCode));
            ModelState.AddModelError(nameof(model.ServiceCode), "Vui lòng nhập mã dịch vụ.");
        }

        if (validateName && string.IsNullOrWhiteSpace(model.ServiceName))
        {
            ModelState.Remove(nameof(model.ServiceName));
            ModelState.AddModelError(nameof(model.ServiceName), "Vui lòng nhập tên dịch vụ.");
        }
    }

    private static string? NormalizeOptionalText(string? value)
    {
        var normalizedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(normalizedValue) ? null : normalizedValue;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        return exception.InnerException is SqlException sqlException
            && (sqlException.Number == 2601 || sqlException.Number == 2627);
    }
}
