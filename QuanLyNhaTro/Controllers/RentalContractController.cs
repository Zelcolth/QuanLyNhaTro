using System.Data;
using System.Data.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaTro.Data;
using QuanLyNhaTro.Models;
using QuanLyNhaTro.ViewModels;

namespace QuanLyNhaTro.Controllers;

[Authorize]
public class RentalContractController : Controller
{
    private readonly ApplicationDbContext _context;

    public RentalContractController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        await SynchronizeExpiredContractsAsync();

        var contracts = await _context.RentalContracts
            .Include(contract => contract.Room)
                .ThenInclude(room => room.Building)
            .Include(contract => contract.ContractTenants)
                .ThenInclude(contractTenant => contractTenant.Tenant)
            .AsNoTracking()
            .OrderByDescending(contract => contract.StartDate)
            .ThenBy(contract => contract.ContractCode)
            .ToListAsync();

        ViewBag.ActiveContracts = contracts.Count(contract => contract.Status == "Active");
        ViewBag.DraftContracts = contracts.Count(contract => contract.Status == "Draft");
        ViewBag.ExpiredContracts = contracts.Count(contract => contract.Status == "Expired");
        ViewBag.TerminatedContracts = contracts.Count(contract => contract.Status == "Terminated");

        return View(contracts);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        await SynchronizeExpiredContractsAsync();

        var contract = await _context.RentalContracts
            .Include(item => item.Room)
                .ThenInclude(room => room.Building)
            .Include(item => item.ContractTenants)
                .ThenInclude(contractTenant => contractTenant.Tenant)
            .Include(item => item.ContractServices)
                .ThenInclude(contractService => contractService.Service)
            .AsSplitQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ContractId == id);

        if (contract is null)
        {
            return NotFound();
        }

        ViewBag.MoveOutSettlementId = await _context.MoveOutSettlements
            .Where(item => item.ContractId == contract.ContractId)
            .Select(item => (int?)item.SettlementId)
            .FirstOrDefaultAsync();

        return View(contract);
    }

    public async Task<IActionResult> Create()
    {
        await SynchronizeExpiredContractsAsync();

        var model = new RentalContractFormViewModel
        {
            StartDate = DateTime.Today,
            EndDate = DateTime.Today.AddDays(1)
        };

        await PopulateFormOptionsAsync(model, preserveTenantOptions: false);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RentalContractFormViewModel model, bool confirmOverlap = false)
    {
        await SynchronizeExpiredContractsAsync();
        NormalizeContract(model);
        await ValidateContractAsync(model);

        if (!ModelState.IsValid)
        {
            await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
            return View(model);
        }

        var hasOverlappingContract = await HasOverlappingActiveContractAsync(
            model.RoomId,
            model.StartDate,
            model.EndDate,
            null);

        if (hasOverlappingContract && !confirmOverlap)
        {
            await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
            ViewBag.OverlapWarning = "Phòng đã có hợp đồng đang hiệu lực bị chồng lấn thời gian với khoảng ngày đã chọn. Bạn vẫn có thể lưu bản nháp để hoàn thiện sau, nhưng hệ thống sẽ không cho kích hoạt khi xung đột còn tồn tại.";
            return View(model);
        }

        var contract = MapContract(model);
        AddSelectedTenants(contract, model);

        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            _context.RentalContracts.Add(contract);
            await _context.SaveChangesAsync();

            await SynchronizeRoomStatusAsync(contract.RoomId);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();

            ModelState.AddModelError(string.Empty, "Không thể lưu hợp đồng. Vui lòng kiểm tra mã hợp đồng và thông tin người thuê.");
            await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
            return View(model);
        }

        TempData["SuccessMessage"] = "Đã tạo hợp đồng ở trạng thái Bản nháp.";
        return RedirectToAction(nameof(Details), new { id = contract.ContractId });
    }

    public async Task<IActionResult> Edit(int? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        await SynchronizeExpiredContractsAsync();

        var contract = await _context.RentalContracts
            .Include(item => item.ContractTenants)
            .FirstOrDefaultAsync(item => item.ContractId == id);

        if (contract is null)
        {
            return NotFound();
        }

        var model = MapForm(contract);
        await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, RentalContractFormViewModel model, bool confirmOverlap = false)
    {
        if (id != model.ContractId)
        {
            return NotFound();
        }

        await SynchronizeExpiredContractsAsync();

        var existingContract = await _context.RentalContracts
            .Include(item => item.ContractTenants)
            .FirstOrDefaultAsync(item => item.ContractId == id);

        if (existingContract is null)
        {
            return NotFound();
        }

        NormalizeContract(model);
        model.ContractStatus = existingContract.Status;
        if (existingContract.Status != "Draft")
        {
            model.PrimaryTenantId = existingContract.ContractTenants
                .Where(item => item.IsPrimaryTenant)
                .Select(item => (int?)item.TenantId)
                .FirstOrDefault();
            ModelState.Remove(nameof(model.PrimaryTenantId));
        }
        await ValidateContractAsync(model, model.ContractId, existingContract.Status);

        if (existingContract.Status != "Draft"
            && model.StartDate.Date != existingContract.StartDate.Date)
        {
            ModelState.AddModelError(nameof(model.StartDate),
                "Không thể thay đổi ngày bắt đầu sau khi hợp đồng đã được kích hoạt.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
            return View(model);
        }

        // Warn before saving a draft, but keep the existing hard validation for active contracts.
        if (existingContract.Status == "Draft"
            && await HasOverlappingActiveContractAsync(
                model.RoomId,
                model.StartDate,
                model.EndDate,
                model.ContractId)
            && !confirmOverlap)
        {
            await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
            ViewBag.OverlapWarning = "Phòng đã có hợp đồng đang hiệu lực bị chồng lấn thời gian với khoảng ngày đã chọn. Bạn vẫn có thể lưu bản nháp để hoàn thiện sau, nhưng hệ thống sẽ không cho kích hoạt khi xung đột còn tồn tại.";
            return View(model);
        }

        var previousRoomId = existingContract.RoomId;
        existingContract.RoomId = model.RoomId;
        existingContract.ContractCode = model.ContractCode;
        existingContract.StartDate = model.StartDate;
        existingContract.EndDate = model.EndDate;
        existingContract.MonthlyRent = model.MonthlyRent;
        existingContract.Deposit = model.Deposit;
        existingContract.Terms = model.Terms;
        // Draft readings can be corrected; legacy active contracts may fill missing handover readings once.
        if (existingContract.Status == "Draft")
        {
            existingContract.MoveInElectricityReading = model.MoveInElectricityReading;
            existingContract.MoveInWaterReading = model.MoveInWaterReading;
        }
        else
        {
            existingContract.MoveInElectricityReading ??= model.MoveInElectricityReading;
            existingContract.MoveInWaterReading ??= model.MoveInWaterReading;
        }
        // Only a draft contract may change its single primary tenant.
        if (existingContract.Status == "Draft")
        {
            SynchronizePrimaryTenant(existingContract, model.PrimaryTenantId!.Value);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            await _context.SaveChangesAsync();

            await SynchronizeRoomStatusAsync(previousRoomId);
            if (previousRoomId != model.RoomId)
            {
                await SynchronizeRoomStatusAsync(model.RoomId);
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync();

            if (!await ContractExistsAsync(id))
            {
                return NotFound();
            }

            ModelState.AddModelError(string.Empty, "Dữ liệu hợp đồng đã được thay đổi bởi người khác. Vui lòng tải lại trang và thử lại.");
            await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
            return View(model);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();

            ModelState.AddModelError(string.Empty, "Không thể cập nhật hợp đồng. Vui lòng kiểm tra mã hợp đồng và danh sách người thuê.");
            await PopulateFormOptionsAsync(model, preserveTenantOptions: true);
            return View(model);
        }

        TempData["SuccessMessage"] = "Đã cập nhật hợp đồng thuê thành công.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetMoveOutDate(int id, DateTime? expectedMoveOutDate)
    {
        var contract = await _context.RentalContracts
            .Include(item => item.ContractTenants)
            .FirstOrDefaultAsync(item => item.ContractId == id);

        if (contract is null)
        {
            return NotFound();
        }

        if (contract.Status != "Active")
        {
            TempData["ErrorMessage"] = "Chỉ có thể cập nhật ngày hẹn trả phòng cho hợp đồng đang hiệu lực.";
            return RedirectToAction("Details", "Room", new { id = contract.RoomId });
        }

        if (expectedMoveOutDate.HasValue
            && (expectedMoveOutDate.Value.Date < DateTime.Today
                || expectedMoveOutDate.Value.Date > contract.EndDate.Date))
        {
            TempData["ErrorMessage"] = "Ngày hẹn trả phòng phải nằm từ hôm nay đến ngày kết thúc hợp đồng.";
            return RedirectToAction("Details", "Room", new { id = contract.RoomId });
        }

        contract.ExpectedMoveOutDate = expectedMoveOutDate?.Date;
        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = expectedMoveOutDate.HasValue
            ? "Đã cập nhật ngày khách hẹn trả phòng."
            : "Đã xóa thông tin hẹn trả phòng.";
        return RedirectToAction("Details", "Room", new { id = contract.RoomId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Activate(int id)
    {
        await SynchronizeExpiredContractsAsync();

        var contract = await _context.RentalContracts
            .Include(item => item.ContractTenants)
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ContractId == id);

        if (contract is null)
        {
            return NotFound();
        }

        if (contract.Status != "Draft")
        {
            TempData["ErrorMessage"] = "Chỉ có thể kích hoạt hợp đồng ở trạng thái Bản nháp.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (contract.ContractTenants.Count(item => item.IsPrimaryTenant) != 1)
        {
            TempData["ErrorMessage"] = "Hợp đồng bản nháp phải có duy nhất một người đứng tên trước khi kích hoạt.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var room = await _context.Rooms.AsNoTracking()
            .FirstOrDefaultAsync(item => item.RoomId == contract.RoomId);

        if (room is null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy phòng của hợp đồng.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (room.Status is "Maintenance" or "Cleaning")
        {
            TempData["ErrorMessage"] = "Không thể kích hoạt hợp đồng khi phòng đang bảo trì hoặc chờ xử lý.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var today = DateTime.Today;
        if (contract.StartDate.Date > today
            || contract.EndDate.Date < today
            || contract.StartDate.Date >= contract.EndDate.Date)
        {
            TempData["ErrorMessage"] = "Chỉ có thể kích hoạt khi ngày hiện tại nằm trong thời hạn hợp đồng. Nếu hợp đồng bắt đầu trong tương lai, hãy kích hoạt vào ngày bắt đầu.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (await HasOverlappingActiveContractAsync(
            contract.RoomId,
            contract.StartDate,
            contract.EndDate,
            contract.ContractId))
        {
            TempData["ErrorMessage"] = "Phòng đã có hợp đồng đang hiệu lực bị chồng lấn thời gian.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!contract.MoveInElectricityReading.HasValue || !contract.MoveInWaterReading.HasValue)
        {
            TempData["ErrorMessage"] = "Vui lòng nhập chỉ số điện và nước tại thời điểm bàn giao phòng trước khi kích hoạt hợp đồng.";
            return RedirectToAction(nameof(Edit), new { id });
        }

        var activationMonthStart = new DateTime(today.Year, today.Month, 1);
        var registeredMandatoryServiceCount = 0;

        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        try
        {
            var updatedRows = await _context.RentalContracts
                .Where(item => item.ContractId == contract.ContractId && item.Status == "Draft")
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, "Active"));

            if (updatedRows == 0)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Hợp đồng đã được kích hoạt hoặc trạng thái đã thay đổi.";
                return RedirectToAction(nameof(Details), new { id });
            }

            if (await HasOverlappingActiveContractAsync(
                contract.RoomId,
                contract.StartDate,
                contract.EndDate,
                contract.ContractId))
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Phòng đã có hợp đồng đang hiệu lực bị chồng lấn thời gian.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var mandatoryServices = await _context.Services
                .AsNoTracking()
                .Where(service => service.IsMandatory && service.IsActive)
                .ToListAsync();

            if (mandatoryServices.Count > 0)
            {
                var existingServiceIds = (await _context.ContractServices
                    .AsNoTracking()
                    .Where(item =>
                        item.ContractId == contract.ContractId
                        && (item.EndDate == null || item.EndDate >= activationMonthStart))
                    .Select(item => item.ServiceId)
                    .Distinct()
                    .ToListAsync())
                    .ToHashSet();

                var createdAt = DateTime.Now;
                var newSubscriptions = mandatoryServices
                    .Where(service => !existingServiceIds.Contains(service.ServiceId))
                    .Select(service => new ContractService
                    {
                        ContractId = contract.ContractId,
                        ServiceId = service.ServiceId,
                        PreviousContractServiceId = null,
                        Quantity = 1,
                        FreeQuantity = service.DefaultFreeQuantity,
                        UnitPrice = service.DefaultPrice,
                        StartDate = activationMonthStart,
                        EndDate = null,
                        Notes = null,
                        CreatedAt = createdAt
                    })
                    .ToList();

                if (newSubscriptions.Count > 0)
                {
                    _context.ContractServices.AddRange(newSubscriptions);
                    registeredMandatoryServiceCount = newSubscriptions.Count;
                }
            }

            await SynchronizeRoomStatusAsync(contract.RoomId);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            await transaction.RollbackAsync();

            TempData["ErrorMessage"] = "Không thể kích hoạt hợp đồng. Vui lòng thử lại.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = registeredMandatoryServiceCount > 0
            ? $"Đã kích hoạt hợp đồng thuê và tự động đăng ký {registeredMandatoryServiceCount} dịch vụ bắt buộc."
            : "Đã kích hoạt hợp đồng thuê.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Delete(int? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        await SynchronizeExpiredContractsAsync();

        var contract = await _context.RentalContracts
            .Include(item => item.Room)
                .ThenInclude(room => room.Building)
            .Include(item => item.ContractTenants)
                .ThenInclude(contractTenant => contractTenant.Tenant)
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ContractId == id);

        if (contract is null)
        {
            return NotFound();
        }

        return View(contract);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await SynchronizeExpiredContractsAsync();

        var contract = await _context.RentalContracts.FindAsync(id);

        if (contract is null)
        {
            return NotFound();
        }

        // Cancelled is accepted only for legacy records created by the previous version.
        if (contract.Status is not ("Draft" or "Cancelled"))
        {
            TempData["ErrorMessage"] = "Chỉ có thể xóa hợp đồng Bản nháp. Hợp đồng đã có hiệu lực hoặc đã kết thúc phải được lưu lại để tra cứu.";
            return RedirectToAction(nameof(Delete), new { id });
        }

        var roomId = contract.RoomId;
        _context.RentalContracts.Remove(contract);

        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            await _context.SaveChangesAsync();
            await SynchronizeRoomStatusAsync(roomId);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();

            TempData["ErrorMessage"] = "Không thể xóa hợp đồng vì dữ liệu vẫn đang được tham chiếu.";
            return RedirectToAction(nameof(Delete), new { id });
        }

        TempData["SuccessMessage"] = "Đã xóa hợp đồng bản nháp.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateContractAsync(
        RentalContractFormViewModel model,
        int? contractId = null,
        string contractStatus = "Draft")
    {
        var startDate = model.StartDate.Date;
        var endDate = model.EndDate.Date;
        var today = DateTime.Today;

        LocalizeContractBindingErrors();
        ModelState.Remove(nameof(RentalContractFormViewModel.ContractCode));

        if (string.IsNullOrWhiteSpace(model.ContractCode))
        {
            ModelState.AddModelError(nameof(model.ContractCode), "Vui lòng nhập mã hợp đồng.");
        }
        else if (await _context.RentalContracts.AnyAsync(item =>
            item.ContractCode == model.ContractCode
            && (!contractId.HasValue || item.ContractId != contractId.Value)))
        {
            ModelState.AddModelError(nameof(model.ContractCode), "Mã hợp đồng đã tồn tại.");
        }

        if (model.StartDate == default)
        {
            SetSingleFieldError(nameof(model.StartDate), "Vui lòng nhập ngày bắt đầu.");
        }

        if (model.EndDate == default)
        {
            SetSingleFieldError(nameof(model.EndDate), "Vui lòng nhập ngày kết thúc.");
        }

        if (model.StartDate != default
            && model.EndDate != default
            && startDate >= endDate)
        {
            ModelState.AddModelError(nameof(model.EndDate), "Ngày bắt đầu phải sớm hơn ngày kết thúc.");
        }

        var room = await _context.Rooms
            .AsNoTracking()
            .Where(item => item.RoomId == model.RoomId)
            .Select(item => new { item.RoomId, item.Status })
            .FirstOrDefaultAsync();

        if (room is null)
        {
            if (model.RoomId > 0)
            {
                ModelState.AddModelError(nameof(model.RoomId), "Phòng được chọn không tồn tại.");
            }
        }
        else if (room.Status is "Maintenance" or "Cleaning")
        {
            ModelState.AddModelError(nameof(model.RoomId), "Không thể lập hợp đồng cho phòng đang bảo trì hoặc chờ xử lý.");
        }

        if (contractStatus == "Draft")
        {
            if (!model.PrimaryTenantId.HasValue || model.PrimaryTenantId.Value <= 0)
            {
                ModelState.AddModelError(nameof(model.PrimaryTenantId), "Vui lòng chọn người đứng tên hợp đồng.");
            }
            else if (!await _context.TenantProfiles.AnyAsync(tenant => tenant.TenantId == model.PrimaryTenantId.Value))
            {
                ModelState.AddModelError(nameof(model.PrimaryTenantId), "Hồ sơ người đứng tên không tồn tại. Vui lòng tải lại trang.");
            }
        }

        if (contractStatus == "Active")
        {
            if (model.StartDate == default
                || model.EndDate == default
                || today < startDate
                || today > endDate)
            {
                ModelState.AddModelError(string.Empty, "Hợp đồng đang hiệu lực phải có ngày hiện tại nằm trong thời hạn hợp đồng.");
            }

            if (room is not null
                && model.StartDate != default
                && model.EndDate != default
                && startDate < endDate
                && await HasOverlappingActiveContractAsync(
                    model.RoomId,
                    model.StartDate,
                    model.EndDate,
                    contractId))
            {
                ModelState.AddModelError(nameof(model.RoomId), "Phòng đã có hợp đồng đang hiệu lực bị chồng lấn thời gian.");
            }
        }
    }

    private void LocalizeContractBindingErrors()
    {
        LocalizeBindingError(nameof(RentalContractFormViewModel.RoomId),
            "Vui lòng chọn phòng.", "Phòng được chọn không hợp lệ.");
        LocalizeBindingError(nameof(RentalContractFormViewModel.MonthlyRent),
            "Vui lòng nhập giá thuê thỏa thuận.", "Giá thuê thỏa thuận phải là số hợp lệ.");
        LocalizeBindingError(nameof(RentalContractFormViewModel.Deposit),
            "Vui lòng nhập tiền đặt cọc. Có thể nhập 0.", "Tiền đặt cọc phải là số hợp lệ.");
        LocalizeBindingError(nameof(RentalContractFormViewModel.StartDate),
            "Vui lòng nhập ngày bắt đầu.", "Ngày bắt đầu không hợp lệ.");
        LocalizeBindingError(nameof(RentalContractFormViewModel.EndDate),
            "Vui lòng nhập ngày kết thúc.", "Ngày kết thúc không hợp lệ.");
    }

    private void LocalizeBindingError(string field, string emptyMessage, string invalidMessage)
    {
        if (!ModelState.TryGetValue(field, out var entry)
            || !entry.Errors.Any(error => error.Exception is not null))
        {
            return;
        }

        var rawValue = entry.RawValue;
        var attemptedValue = entry.AttemptedValue;
        ModelState.Remove(field);
        ModelState.SetModelValue(field, rawValue, attemptedValue);
        ModelState.AddModelError(
            field,
            string.IsNullOrWhiteSpace(attemptedValue) ? emptyMessage : invalidMessage);
    }

    private void SetSingleFieldError(string field, string message)
    {
        object? rawValue = null;
        string? attemptedValue = null;

        if (ModelState.TryGetValue(field, out var entry))
        {
            rawValue = entry.RawValue;
            attemptedValue = entry.AttemptedValue;
        }

        ModelState.Remove(field);
        ModelState.SetModelValue(field, rawValue, attemptedValue);
        ModelState.AddModelError(field, message);
    }

    private async Task<bool> HasOverlappingActiveContractAsync(
        int roomId,
        DateTime startDate,
        DateTime endDate,
        int? contractId)
    {
        var start = startDate.Date;
        var end = endDate.Date;

        return await _context.RentalContracts.AnyAsync(item =>
            item.RoomId == roomId
            && item.Status == "Active"
            && item.StartDate.Date <= end
            && item.EndDate.Date >= start
            && (!contractId.HasValue || item.ContractId != contractId.Value));
    }

    private async Task SynchronizeExpiredContractsAsync()
    {
        var today = DateTime.Today;
        var expiredRoomIds = await _context.RentalContracts
            .Where(contract => contract.Status == "Active" && contract.EndDate.Date < today)
            .Select(contract => contract.RoomId)
            .Distinct()
            .ToListAsync();

        if (expiredRoomIds.Count == 0)
        {
            return;
        }

        await _context.RentalContracts
            .Where(contract => contract.Status == "Active" && contract.EndDate.Date < today)
            .ExecuteUpdateAsync(update => update.SetProperty(contract => contract.Status, "Expired"));

        foreach (var roomId in expiredRoomIds)
        {
            await SynchronizeRoomStatusAsync(roomId);
        }

        await _context.SaveChangesAsync();
    }

    private async Task SynchronizeRoomStatusAsync(int roomId)
    {
        var room = await _context.Rooms.FindAsync(roomId);

        if (room is null || room.Status is "Maintenance" or "Cleaning")
        {
            return;
        }

        var today = DateTime.Today;
        var hasCurrentActiveContract = await _context.RentalContracts.AnyAsync(contract =>
            contract.RoomId == roomId
            && contract.Status == "Active"
            && contract.StartDate.Date <= today
            && contract.EndDate.Date >= today);

        room.Status = hasCurrentActiveContract ? "Occupied" : "Available";
    }

    private async Task PopulateFormOptionsAsync(
        RentalContractFormViewModel model,
        bool preserveTenantOptions)
    {
        var rooms = await _context.Rooms
            .Include(room => room.Building)
            .AsNoTracking()
            .OrderBy(room => room.Building.BuildingName)
            .ThenBy(room => room.RoomCode)
            .ToListAsync();

        ViewBag.Rooms = rooms
            .Select(room => new RoomOptionViewModel
            {
                RoomId = room.RoomId,
                DisplayName = $"{room.Building.BuildingName} - Phòng {room.RoomCode}",
                MonthlyRent = room.MonthlyRent
            })
            .ToList();

        model.TenantOptions = await _context.TenantProfiles
            .AsNoTracking()
            .OrderBy(tenant => tenant.FullName)
            .Select(tenant => new ContractTenantOptionInput
            {
                TenantId = tenant.TenantId,
                FullName = tenant.FullName,
                Phone = tenant.Phone ?? string.Empty
            })
            .ToListAsync();
    }

    private static RentalContract MapContract(RentalContractFormViewModel model)
    {
        return new RentalContract
        {
            ContractCode = model.ContractCode,
            RoomId = model.RoomId,
            StartDate = model.StartDate,
            EndDate = model.EndDate,
            MoveInElectricityReading = model.MoveInElectricityReading,
            MoveInWaterReading = model.MoveInWaterReading,
            MonthlyRent = model.MonthlyRent,
            Deposit = model.Deposit,
            Status = "Draft",
            Terms = model.Terms
        };
    }

    private static RentalContractFormViewModel MapForm(RentalContract contract)
    {
        return new RentalContractFormViewModel
        {
            ContractId = contract.ContractId,
            RoomId = contract.RoomId,
            ContractCode = contract.ContractCode,
            StartDate = contract.StartDate,
            EndDate = contract.EndDate,
            MoveInElectricityReading = contract.MoveInElectricityReading,
            MoveInWaterReading = contract.MoveInWaterReading,
            MonthlyRent = contract.MonthlyRent,
            Deposit = contract.Deposit,
            Terms = contract.Terms,
            ContractStatus = contract.Status,
            PrimaryTenantId = contract.ContractTenants
                .Where(assignment => assignment.IsPrimaryTenant)
                .Select(assignment => (int?)assignment.TenantId)
                .FirstOrDefault(),
        };
    }

    private static void AddSelectedTenants(
        RentalContract contract,
        RentalContractFormViewModel model)
    {
        contract.ContractTenants.Add(new ContractTenant
        {
            TenantId = model.PrimaryTenantId!.Value,
            IsPrimaryTenant = true,
            JoinedAt = contract.StartDate.Date,
            Contract = contract
        });
    }

    private void SynchronizePrimaryTenant(RentalContract contract, int primaryTenantId)
    {
        var oldAssignments = contract.ContractTenants
            .Where(item => item.TenantId != primaryTenantId)
            .ToList();
        _context.ContractTenants.RemoveRange(oldAssignments);

        var primary = contract.ContractTenants
            .FirstOrDefault(item => item.TenantId == primaryTenantId);

        if (primary is null)
        {
            contract.ContractTenants.Add(new ContractTenant
            {
                ContractId = contract.ContractId,
                TenantId = primaryTenantId,
                IsPrimaryTenant = true,
                JoinedAt = contract.StartDate.Date
            });
        }
        else
        {
            primary.IsPrimaryTenant = true;
            primary.RelationshipToPrimaryTenant = null;
            primary.JoinedAt = contract.StartDate.Date;
            primary.LeftAt = null;
            primary.IsActive = true;
        }
    }

    private static void NormalizeContract(RentalContractFormViewModel model)
    {
        model.ContractCode = model.ContractCode?.Trim() ?? string.Empty;
        model.Terms = NormalizeOptionalText(model.Terms);
    }

    private static string? NormalizeOptionalText(string? value)
    {
        var normalizedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(normalizedValue) ? null : normalizedValue;
    }

    private async Task<bool> ContractExistsAsync(int id)
    {
        return await _context.RentalContracts.AnyAsync(contract => contract.ContractId == id);
    }
}
