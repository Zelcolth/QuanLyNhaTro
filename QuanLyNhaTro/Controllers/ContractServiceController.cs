using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaTro.Data;
using QuanLyNhaTro.Models;
using QuanLyNhaTro.ViewModels;

namespace QuanLyNhaTro.Controllers;

[Authorize]
public class ContractServiceController : Controller
{
    private readonly ApplicationDbContext _context;

    public ContractServiceController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Create(int contractId)
    {
        var contract = await LoadContractSummaryAsync(contractId);
        if (contract is null)
        {
            return NotFound();
        }

        if (contract.Status != "Active")
        {
            TempData["ErrorMessage"] = "Chỉ có thể đăng ký dịch vụ cho hợp đồng đang hiệu lực.";
            return RedirectToAction("Details", "RentalContract", new { id = contractId });
        }

        var today = DateTime.Today;
        var currentMonth = FirstDayOfMonth(today);
        var nextMonth = currentMonth.AddMonths(1);
        var hasCurrentMonthInvoice = await _context.Invoices
            .AsNoTracking()
            .AnyAsync(invoice => invoice.ContractId == contractId && invoice.BillingMonth == currentMonth);

        var effectiveStartDate = hasCurrentMonthInvoice ? nextMonth : today;
        var targetStartMonth = FirstDayOfMonth(effectiveStartDate);
        var availableServices = await GetAvailableServicesAsync(contractId, targetStartMonth);

        var firstService = availableServices.FirstOrDefault();
        var model = new ContractServiceFormViewModel
        {
            ContractId = contract.ContractId,
            ContractCode = contract.ContractCode,
            RoomLabel = FormatRoomLabel(contract),
            EffectiveStartDate = effectiveStartDate,
            HasCurrentMonthInvoice = hasCurrentMonthInvoice,
            AvailableServices = availableServices,
            ServiceId = firstService?.ServiceId ?? 0,
            Quantity = 1,
            FreeQuantity = firstService?.DefaultFreeQuantity ?? 0,
            UnitPrice = firstService?.DefaultPrice ?? 0m
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ContractServiceFormViewModel model)
    {
        model.Notes = NormalizeOptionalText(model.Notes);

        var today = DateTime.Today;
        var currentMonth = FirstDayOfMonth(today);
        var nextMonth = currentMonth.AddMonths(1);

        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        try
        {
            var contract = await LoadContractSummaryAsync(model.ContractId);
            if (contract is null)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            if (contract.Status != "Active")
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Chỉ có thể đăng ký dịch vụ cho hợp đồng đang hiệu lực.";
                return RedirectToAction("Details", "RentalContract", new { id = contract.ContractId });
            }

            var hasCurrentMonthInvoice = await _context.Invoices
                .AnyAsync(invoice => invoice.ContractId == contract.ContractId && invoice.BillingMonth == currentMonth);
            var startDate = (hasCurrentMonthInvoice ? nextMonth : today).Date;
            var targetStartMonth = FirstDayOfMonth(startDate);

            model.ContractCode = contract.ContractCode;
            model.RoomLabel = FormatRoomLabel(contract);
            model.EffectiveStartDate = startDate;
            model.HasCurrentMonthInvoice = hasCurrentMonthInvoice;

            var service = model.ServiceId > 0
                ? await _context.Services.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.ServiceId == model.ServiceId)
                : null;

            if (service is null)
            {
                ModelState.AddModelError(nameof(model.ServiceId), "Dịch vụ được chọn không tồn tại.");
            }
            else if (!service.IsActive)
            {
                ModelState.AddModelError(nameof(model.ServiceId), "Dịch vụ này đã ngừng cung cấp đăng ký mới.");
            }
            else if (await HasOverlappingPeriodAsync(
                contract.ContractId,
                service.ServiceId,
                targetStartMonth,
                targetEndMonthEnd: null,
                excludeId: null))
            {
                ModelState.AddModelError(
                    nameof(model.ServiceId),
                    $"Dịch vụ \"{service.ServiceName}\" đã có đăng ký hiệu lực hoặc bị ngừng trong tháng {targetStartMonth:MM/yyyy}. Không thể đăng ký chồng tháng; chỉ có thể đăng ký lại từ tháng kế tiếp.");
            }

            if (!ModelState.IsValid)
            {
                model.AvailableServices = await GetAvailableServicesAsync(contract.ContractId, targetStartMonth);
                await transaction.RollbackAsync();
                return View(model);
            }

            var contractService = new ContractService
            {
                ContractId = contract.ContractId,
                ServiceId = service!.ServiceId,
                Quantity = model.Quantity,
                FreeQuantity = model.FreeQuantity,
                UnitPrice = model.UnitPrice,
                StartDate = startDate,
                EndDate = null,
                Notes = model.Notes,
                CreatedAt = DateTime.Now
            };

            _context.ContractServices.Add(contractService);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["SuccessMessage"] = hasCurrentMonthInvoice
                ? $"Đã đăng ký dịch vụ \"{service.ServiceName}\" bắt đầu từ {startDate:dd/MM/yyyy} (do phiếu báo tiền trọ tháng {currentMonth:MM/yyyy} đã được lập)."
                : $"Đã đăng ký dịch vụ \"{service.ServiceName}\" bắt đầu từ {startDate:dd/MM/yyyy} (tính đủ phí tháng {currentMonth:MM/yyyy}).";

            return RedirectToAction("Details", "RentalContract", new { id = contract.ContractId });
        }
        catch (Exception exception) when (exception is DbUpdateException or SqlException)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(string.Empty, GetConcurrencyErrorMessage(exception, "Không thể đăng ký dịch vụ."));
            await PopulateCreateDisplayAsync(model, currentMonth, nextMonth, today);
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        var record = await _context.ContractServices
            .Include(item => item.Contract)
                .ThenInclude(contract => contract.Room)
                    .ThenInclude(room => room.Building)
            .Include(item => item.Service)
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ContractServiceId == id);

        if (record is null)
        {
            return NotFound();
        }

        if (record.Contract.Status != "Active")
        {
            TempData["ErrorMessage"] = "Chỉ có thể điều chỉnh dịch vụ cho hợp đồng đang hiệu lực.";
            return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
        }

        var today = DateTime.Today;
        var nextMonthStart = FirstDayOfMonth(today).AddMonths(1);

        if (record.EndDate.HasValue && record.EndDate.Value.Date < today)
        {
            TempData["ErrorMessage"] = "Không thể điều chỉnh bản đăng ký dịch vụ đã ngừng.";
            return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
        }

        ContractService targetToEdit;
        bool isEditingFutureRecord;
        DateTime effectiveStartDate;

        if (record.StartDate.Date > today)
        {
            var isInvoiced = await _context.InvoiceServiceItems
                .AsNoTracking()
                .AnyAsync(item => item.ContractServiceId == record.ContractServiceId);

            if (isInvoiced)
            {
                TempData["ErrorMessage"] = "Không thể điều chỉnh bản đăng ký dịch vụ này vì đã có phiếu báo tiền trọ tham chiếu.";
                return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
            }

            targetToEdit = record;
            isEditingFutureRecord = true;
            effectiveStartDate = record.StartDate.Date;
        }
        else
        {
            var futureRecord = await _context.ContractServices
                .AsNoTracking()
                .FirstOrDefaultAsync(item =>
                    item.ContractId == record.ContractId
                    && item.ServiceId == record.ServiceId
                    && item.ContractServiceId != record.ContractServiceId
                    && item.StartDate > today
                    && item.EndDate == null);

            if (futureRecord is not null)
            {
                var isFutureInvoiced = await _context.InvoiceServiceItems
                    .AsNoTracking()
                    .AnyAsync(item => item.ContractServiceId == futureRecord.ContractServiceId);

                if (isFutureInvoiced)
                {
                    TempData["ErrorMessage"] = "Không thể điều chỉnh bản đăng ký kỳ sau vì đã có phiếu báo tiền trọ tham chiếu.";
                    return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
                }

                targetToEdit = futureRecord;
                isEditingFutureRecord = true;
                effectiveStartDate = futureRecord.StartDate.Date;
            }
            else if (record.EndDate.HasValue)
            {
                TempData["ErrorMessage"] = "Dịch vụ này đã được ghi nhận ngừng. Không thể điều chỉnh bản ghi đã ngừng; hãy đăng ký lại từ tháng kế tiếp nếu cần.";
                return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
            }
            else
            {
                targetToEdit = record;
                isEditingFutureRecord = false;
                effectiveStartDate = nextMonthStart;
            }
        }

        var model = new ContractServiceFormViewModel
        {
            ContractId = record.ContractId,
            ContractServiceId = targetToEdit.ContractServiceId,
            ServiceId = record.ServiceId,
            Quantity = targetToEdit.Quantity,
            FreeQuantity = targetToEdit.FreeQuantity,
            UnitPrice = targetToEdit.UnitPrice,
            Notes = targetToEdit.Notes,
            ContractCode = record.Contract.ContractCode,
            RoomLabel = FormatRoomLabel(record.Contract),
            ServiceName = record.Service.ServiceName,
            UnitName = record.Service.UnitName,
            EffectiveStartDate = effectiveStartDate,
            IsEditingScheduledFutureRecord = isEditingFutureRecord
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ContractServiceFormViewModel model)
    {
        if (model.ContractServiceId != id)
        {
            return NotFound();
        }

        model.Notes = NormalizeOptionalText(model.Notes);

        var today = DateTime.Today;
        var currentMonthStart = FirstDayOfMonth(today);
        var nextMonthStart = currentMonthStart.AddMonths(1);
        var currentMonthEnd = nextMonthStart.AddDays(-1);

        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        try
        {
            var record = await _context.ContractServices
                .Include(item => item.Contract)
                    .ThenInclude(contract => contract.Room)
                        .ThenInclude(room => room.Building)
                .Include(item => item.Service)
                .FirstOrDefaultAsync(item => item.ContractServiceId == id);

            if (record is null)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            if (record.Contract.Status != "Active")
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Chỉ có thể điều chỉnh dịch vụ cho hợp đồng đang hiệu lực.";
                return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
            }

            // Lock identity fields from server state.
            model.ContractId = record.ContractId;
            model.ServiceId = record.ServiceId;
            model.ContractCode = record.Contract.ContractCode;
            model.RoomLabel = FormatRoomLabel(record.Contract);
            model.ServiceName = record.Service.ServiceName;
            model.UnitName = record.Service.UnitName;
            ModelState.Remove(nameof(model.ContractId));
            ModelState.Remove(nameof(model.ServiceId));

            if (record.EndDate.HasValue && record.EndDate.Value.Date < today)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Không thể điều chỉnh bản đăng ký dịch vụ đã ngừng.";
                return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
            }

            if (record.StartDate.Date > today)
            {
                model.EffectiveStartDate = record.StartDate.Date;
                model.IsEditingScheduledFutureRecord = true;

                var isInvoiced = await _context.InvoiceServiceItems
                    .AnyAsync(item => item.ContractServiceId == record.ContractServiceId);

                if (isInvoiced)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] = "Không thể điều chỉnh bản đăng ký dịch vụ này vì đã có phiếu báo tiền trọ tham chiếu.";
                    return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
                }

                if (!ModelState.IsValid)
                {
                    await transaction.RollbackAsync();
                    return View(model);
                }

                var targetStartMonth = FirstDayOfMonth(record.StartDate);
                DateTime? targetEndMonthEnd = record.EndDate.HasValue
                    ? LastDayOfMonth(record.EndDate.Value)
                    : null;

                if (await HasOverlappingPeriodAsync(
                    record.ContractId,
                    record.ServiceId,
                    targetStartMonth,
                    targetEndMonthEnd,
                    excludeId: record.ContractServiceId))
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Phát hiện xung đột thời gian đăng ký dịch vụ trong cùng tháng. Vui lòng tải lại trang và kiểm tra lịch sử.");
                    await transaction.RollbackAsync();
                    return View(model);
                }

                record.Quantity = model.Quantity;
                record.FreeQuantity = model.FreeQuantity;
                record.UnitPrice = model.UnitPrice;
                record.Notes = model.Notes;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] =
                    $"Đã cập nhật lịch điều chỉnh dịch vụ \"{record.Service.ServiceName}\" áp dụng từ {record.StartDate:dd/MM/yyyy}.";
                return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
            }

            var futureRecord = await _context.ContractServices
                .FirstOrDefaultAsync(item =>
                    item.ContractId == record.ContractId
                    && item.ServiceId == record.ServiceId
                    && item.ContractServiceId != record.ContractServiceId
                    && item.StartDate > today
                    && item.EndDate == null);

            if (futureRecord is not null)
            {
                model.EffectiveStartDate = futureRecord.StartDate.Date;
                model.IsEditingScheduledFutureRecord = true;

                var isFutureInvoiced = await _context.InvoiceServiceItems
                    .AnyAsync(item => item.ContractServiceId == futureRecord.ContractServiceId);

                if (isFutureInvoiced)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] = "Không thể điều chỉnh bản đăng ký kỳ sau vì đã có phiếu báo tiền trọ tham chiếu.";
                    return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
                }

                if (!ModelState.IsValid)
                {
                    await transaction.RollbackAsync();
                    return View(model);
                }

                futureRecord.Quantity = model.Quantity;
                futureRecord.FreeQuantity = model.FreeQuantity;
                futureRecord.UnitPrice = model.UnitPrice;
                futureRecord.Notes = model.Notes;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] =
                    $"Đã cập nhật lịch điều chỉnh dịch vụ \"{record.Service.ServiceName}\" áp dụng từ {futureRecord.StartDate:dd/MM/yyyy}.";
                return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
            }

            if (record.EndDate.HasValue)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Dịch vụ này đã được ghi nhận ngừng. Không thể điều chỉnh bản ghi đã ngừng.";
                return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
            }

            model.EffectiveStartDate = nextMonthStart;
            model.IsEditingScheduledFutureRecord = false;

            if (model.Quantity == record.Quantity
                && model.FreeQuantity == record.FreeQuantity
                && model.UnitPrice == record.UnitPrice
                && string.Equals(model.Notes, record.Notes, StringComparison.Ordinal))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Số lượng, số lượng miễn phí, đơn giá và ghi chú không thay đổi so với mức đang áp dụng.");
            }

            if (await HasOverlappingPeriodAsync(
                record.ContractId,
                record.ServiceId,
                nextMonthStart,
                targetEndMonthEnd: null,
                excludeId: record.ContractServiceId))
            {
                ModelState.AddModelError(
                    string.Empty,
                    $"Không thể lên lịch điều chỉnh vì đã có bản ghi dịch vụ khác giao với tháng {nextMonthStart:MM/yyyy}.");
            }

            if (!ModelState.IsValid)
            {
                await transaction.RollbackAsync();
                return View(model);
            }

            // Close the current record at month-end first so the filtered unique index
            // ([EndDate] IS NULL) is satisfied before inserting the next-month record.
            record.EndDate = currentMonthEnd;
            await _context.SaveChangesAsync();

            var nextRecord = new ContractService
            {
                ContractId = record.ContractId,
                ServiceId = record.ServiceId,
                PreviousContractServiceId = record.ContractServiceId,
                Quantity = model.Quantity,
                FreeQuantity = model.FreeQuantity,
                UnitPrice = model.UnitPrice,
                StartDate = nextMonthStart,
                EndDate = null,
                Notes = model.Notes,
                CreatedAt = DateTime.Now
            };

            _context.ContractServices.Add(nextRecord);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["SuccessMessage"] =
                $"Đã lên lịch điều chỉnh dịch vụ \"{record.Service.ServiceName}\" áp dụng từ {nextMonthStart:dd/MM/yyyy}. Tháng {currentMonthStart:MM/yyyy} vẫn giữ mức cũ.";
            return RedirectToAction("Details", "RentalContract", new { id = record.ContractId });
        }
        catch (Exception exception) when (exception is DbUpdateException or SqlException)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(string.Empty, GetConcurrencyErrorMessage(exception, "Không thể cập nhật điều chỉnh dịch vụ."));
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Stop(int id)
    {
        var today = DateTime.Today;

        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        try
        {
            var target = await _context.ContractServices
                .Include(item => item.Contract)
                .Include(item => item.Service)
                .FirstOrDefaultAsync(item => item.ContractServiceId == id);

            if (target is null)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            if (target.Contract.Status != "Active")
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Chỉ có thể ngừng dịch vụ cho hợp đồng đang hiệu lực.";
                return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
            }

            // Case C: Already stopped in the past.
            if (target.EndDate.HasValue && target.EndDate.Value.Date < today)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Dịch vụ này đã ngừng sử dụng trước đó.";
                return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
            }

            // Case B: Future registration not yet started.
            if (target.StartDate.Date > today)
            {
                var isInvoiced = await _context.InvoiceServiceItems
                    .AnyAsync(item => item.ContractServiceId == target.ContractServiceId);

                if (isInvoiced)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] = "Không thể hủy bản đăng ký dịch vụ này vì đã có phiếu báo tiền trọ tham chiếu.";
                    return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
                }

                if (target.PreviousContractServiceId.HasValue)
                {
                    var previousRecord = await _context.ContractServices
                        .AsNoTracking()
                        .FirstOrDefaultAsync(item =>
                            item.ContractServiceId == target.PreviousContractServiceId.Value);

                    var isValidPreviousRelation = previousRecord is not null
                        && previousRecord.ContractServiceId != target.ContractServiceId
                        && previousRecord.ContractId == target.ContractId
                        && previousRecord.ServiceId == target.ServiceId
                        && previousRecord.EndDate.HasValue
                        && previousRecord.EndDate.Value.Date == target.StartDate.Date.AddDays(-1);

                    if (!isValidPreviousRelation)
                    {
                        await transaction.RollbackAsync();
                        TempData["ErrorMessage"] =
                            "Không thể hủy điều chỉnh vì bản ghi dịch vụ trước đó không tồn tại hoặc không hợp lệ. Vui lòng kiểm tra lại lịch sử dịch vụ.";
                        return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
                    }

                    // Scheduled term change: preserve subscription continuity by restoring
                    // the previous terms on the future record instead of deleting it or reopening history.
                    target.Quantity = previousRecord!.Quantity;
                    target.FreeQuantity = previousRecord.FreeQuantity;
                    target.UnitPrice = previousRecord.UnitPrice;
                    target.Notes = previousRecord.Notes;
                    target.EndDate = null;
                    target.PreviousContractServiceId = null;

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    TempData["SuccessMessage"] =
                        $"Đã hủy điều chỉnh đã lên lịch cho dịch vụ \"{target.Service.ServiceName}\". Từ {target.StartDate:dd/MM/yyyy}, dịch vụ tiếp tục áp dụng mức trước đó.";
                    return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
                }

                _context.ContractServices.Remove(target);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] =
                    $"Đã hủy đăng ký sắp áp dụng cho dịch vụ \"{target.Service.ServiceName}\" (dự kiến từ {target.StartDate:dd/MM/yyyy}).";
                return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
            }

            // Case A: Currently active service (may also have a scheduled future record).
            var futureRecords = await _context.ContractServices
                .Where(item =>
                    item.ContractId == target.ContractId
                    && item.ServiceId == target.ServiceId
                    && item.ContractServiceId != target.ContractServiceId
                    && item.StartDate > today)
                .ToListAsync();

            if (target.EndDate.HasValue && target.EndDate.Value.Date == today && futureRecords.Count == 0)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Dịch vụ này đã được ghi nhận ngừng trong hôm nay.";
                return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
            }

            if (futureRecords.Count > 0)
            {
                var futureIds = futureRecords.Select(item => item.ContractServiceId).ToList();
                var hasInvoicedFuture = await _context.InvoiceServiceItems
                    .AnyAsync(item => futureIds.Contains(item.ContractServiceId));

                if (hasInvoicedFuture)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] =
                        "Không thể ngừng dịch vụ vì bản đăng ký kỳ sau đã có phiếu báo tiền trọ tham chiếu.";
                    return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
                }

                _context.ContractServices.RemoveRange(futureRecords);
            }

            target.EndDate = today;
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["SuccessMessage"] =
                $"Đã ngừng dịch vụ \"{target.Service.ServiceName}\" từ ngày {today:dd/MM/yyyy}. Tháng {today:MM/yyyy} vẫn tính đủ phí; từ tháng sau sẽ không thu nữa.";
            return RedirectToAction("Details", "RentalContract", new { id = target.ContractId });
        }
        catch (Exception exception) when (exception is DbUpdateException or SqlException)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = GetConcurrencyErrorMessage(exception, "Không thể ngừng dịch vụ.");

            var contractId = await _context.ContractServices
                .AsNoTracking()
                .Where(item => item.ContractServiceId == id)
                .Select(item => (int?)item.ContractId)
                .FirstOrDefaultAsync();

            return contractId.HasValue
                ? RedirectToAction("Details", "RentalContract", new { id = contractId.Value })
                : RedirectToAction("Index", "RentalContract");
        }
    }

    private async Task<RentalContract?> LoadContractSummaryAsync(int contractId)
    {
        return await _context.RentalContracts
            .Include(item => item.Room)
                .ThenInclude(room => room.Building)
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ContractId == contractId);
    }

    private async Task<List<ServiceOptionViewModel>> GetAvailableServicesAsync(
        int contractId,
        DateTime targetStartMonth)
    {
        var blockedServiceIds = await _context.ContractServices
            .AsNoTracking()
            .Where(cs =>
                cs.ContractId == contractId
                && (cs.EndDate == null || cs.EndDate >= targetStartMonth))
            .Select(cs => cs.ServiceId)
            .Distinct()
            .ToListAsync();

        var blockedSet = blockedServiceIds.ToHashSet();

        var activeServices = await _context.Services
            .AsNoTracking()
            .Where(service => service.IsActive)
            .OrderByDescending(service => service.IsMandatory)
            .ThenBy(service => service.ServiceName)
            .ThenBy(service => service.ServiceId)
            .ToListAsync();

        return activeServices
            .Where(service => !blockedSet.Contains(service.ServiceId))
            .Select(service => new ServiceOptionViewModel
            {
                ServiceId = service.ServiceId,
                ServiceName = service.ServiceName,
                UnitName = service.UnitName,
                DefaultPrice = service.DefaultPrice,
                DefaultFreeQuantity = service.DefaultFreeQuantity,
                IsMandatory = service.IsMandatory
            })
            .ToList();
    }

    private async Task PopulateCreateDisplayAsync(
        ContractServiceFormViewModel model,
        DateTime currentMonth,
        DateTime nextMonth,
        DateTime today)
    {
        var contract = await LoadContractSummaryAsync(model.ContractId);
        if (contract is null)
        {
            return;
        }

        var hasCurrentMonthInvoice = await _context.Invoices
            .AsNoTracking()
            .AnyAsync(invoice => invoice.ContractId == contract.ContractId && invoice.BillingMonth == currentMonth);
        var effectiveStartDate = hasCurrentMonthInvoice ? nextMonth : today;

        model.ContractCode = contract.ContractCode;
        model.RoomLabel = FormatRoomLabel(contract);
        model.EffectiveStartDate = effectiveStartDate;
        model.HasCurrentMonthInvoice = hasCurrentMonthInvoice;
        model.AvailableServices = await GetAvailableServicesAsync(
            contract.ContractId,
            FirstDayOfMonth(effectiveStartDate));
    }

    private async Task<bool> HasOverlappingPeriodAsync(
        int contractId,
        int serviceId,
        DateTime targetStartMonth,
        DateTime? targetEndMonthEnd,
        int? excludeId)
    {
        return await _context.ContractServices.AnyAsync(cs =>
            cs.ContractId == contractId
            && cs.ServiceId == serviceId
            && (!excludeId.HasValue || cs.ContractServiceId != excludeId.Value)
            && (!targetEndMonthEnd.HasValue || cs.StartDate <= targetEndMonthEnd.Value)
            && (cs.EndDate == null || cs.EndDate >= targetStartMonth));
    }

    private static DateTime FirstDayOfMonth(DateTime date) =>
        new(date.Year, date.Month, 1);

    private static DateTime LastDayOfMonth(DateTime date) =>
        new DateTime(date.Year, date.Month, 1).AddMonths(1).AddDays(-1);

    private static string FormatRoomLabel(RentalContract contract) =>
        $"{contract.Room.Building.BuildingName} - Phòng {contract.Room.RoomCode}";

    private static string? NormalizeOptionalText(string? value)
    {
        var normalizedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(normalizedValue) ? null : normalizedValue;
    }

    private static string GetConcurrencyErrorMessage(Exception exception, string fallbackPrefix)
    {
        var sqlException = exception as SqlException
            ?? exception.InnerException as SqlException;

        return sqlException?.Number switch
        {
            1205 => "Dữ liệu đang được xử lý đồng thời ở phiên khác. Vui lòng tải lại trang và thử lại.",
            2601 or 2627 => "Bản đăng ký dịch vụ đã tồn tại hoặc vừa được tạo ở phiên khác. Vui lòng tải lại trang để kiểm tra.",
            _ => $"{fallbackPrefix} Dữ liệu có thể đã thay đổi ở phiên khác; vui lòng tải lại trang và thử lại."
        };
    }
}
