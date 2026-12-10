using System.Data;
using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaTro.Data;
using QuanLyNhaTro.Models;
using QuanLyNhaTro.ViewModels;

namespace QuanLyNhaTro.Controllers;

[Authorize]
public class InvoiceController : Controller
{
    private readonly ApplicationDbContext _context;

    public InvoiceController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? billingMonth)
    {
        if (!TryParseBillingMonth(billingMonth, out var period))
        {
            period = CurrentMonth();
        }

        var currentMonth = CurrentMonth();
        if (period > currentMonth)
        {
            period = currentMonth;
            TempData["ErrorMessage"] = "Chưa thể lập phiếu báo tiền trọ cho kỳ trong tương lai.";
        }

        var invoices = await _context.Invoices
            .Where(invoice => invoice.BillingMonth == period)
            .Include(invoice => invoice.Contract)
                .ThenInclude(contract => contract.Room)
                    .ThenInclude(room => room.Building)
            .Include(invoice => invoice.Receipts)
            .Include(invoice => invoice.ServiceItems)
            .Include(invoice => invoice.Contract)
                .ThenInclude(contract => contract.ContractTenants)
                    .ThenInclude(assignment => assignment.Tenant)
            .AsSplitQuery()
            .AsNoTracking()
            .OrderBy(invoice => invoice.RoomLabelSnapshot)
            .ThenBy(invoice => invoice.InvoiceCode)
            .ToListAsync();

        var model = new InvoiceIndexViewModel
        {
            BillingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            CurrentMonth = currentMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            BillingMonthLabel = $"T{period.Month} {period.Year}",
            PreviousMonthLabel = period.AddMonths(-1).ToString("MM/yyyy", CultureInfo.InvariantCulture),
            Invoices = invoices.Select(InvoiceItemViewModel.FromInvoice).ToList()
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel(string? billingMonth)
    {
        if (!TryParseBillingMonth(billingMonth, out var period))
        {
            period = CurrentMonth();
        }

        var currentMonth = CurrentMonth();
        if (period > currentMonth)
        {
            period = currentMonth;
        }

        var invoices = await _context.Invoices
            .Where(invoice => invoice.BillingMonth == period)
            .Include(invoice => invoice.Contract)
            .Include(invoice => invoice.Receipts)
            .Include(invoice => invoice.ServiceItems)
            .AsSplitQuery()
            .AsNoTracking()
            .OrderBy(invoice => invoice.RoomLabelSnapshot)
            .ThenBy(invoice => invoice.InvoiceCode)
            .ToListAsync();

        var reportRows = invoices.Select(invoice =>
        {
            var paidAmount = CalculatePaidAmount(invoice);
            var remainingAmount = Math.Max(invoice.TotalAmount - paidAmount, 0m);
            var paymentStatus = remainingAmount <= 0m
                ? "Đã thanh toán"
                : paidAmount > 0m ? "Thanh toán một phần" : "Chưa thanh toán";
            var serviceAmount = invoice.ServiceItems.Sum(item => item.Amount);
            var serviceDetails = FormatServiceDetailsForExcel(invoice.ServiceItems);

            return new
            {
                Invoice = invoice,
                ServiceAmount = serviceAmount,
                ServiceDetails = serviceDetails,
                PaidAmount = paidAmount,
                RemainingAmount = remainingAmount,
                PaymentStatus = paymentStatus
            };
        }).ToList();

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("BaoCaoThuTienCongNo");
        var periodLabel = period.ToString("MM/yyyy", CultureInfo.InvariantCulture);

        worksheet.Cell(1, 1).Value = $"BÁO CÁO THU TIỀN VÀ CÔNG NỢ - THÁNG {periodLabel}";
        worksheet.Range(1, 1, 1, 18).Merge();
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Cell(2, 1).Value = "Ngày xuất";
        worksheet.Cell(2, 2).Value = DateTime.Now;
        worksheet.Cell(2, 2).Style.DateFormat.Format = "dd/MM/yyyy HH:mm";

        var summary = new[]
        {
            ("Tổng giá trị phiếu báo tiền trọ", reportRows.Sum(row => row.Invoice.TotalAmount)),
            ("Tổng tiền đã thu", reportRows.Sum(row => row.PaidAmount)),
            ("Tổng tiền còn nợ", reportRows.Sum(row => row.RemainingAmount)),
            ("Tổng tiền điện", reportRows.Sum(row => row.Invoice.ElectricityAmount)),
            ("Tổng tiền nước", reportRows.Sum(row => row.Invoice.WaterAmount)),
            ("Tổng tiền dịch vụ", reportRows.Sum(row => row.ServiceAmount))
        };

        for (var index = 0; index < summary.Length; index++)
        {
            var column = index * 2 + 1;
            worksheet.Cell(4, column).Value = summary[index].Item1;
            worksheet.Cell(5, column).Value = summary[index].Item2;
            worksheet.Cell(4, column).Style.Font.Bold = true;
            worksheet.Cell(5, column).Style.NumberFormat.Format = "#,##0";
        }

        var headers = new[]
        {
            "STT", "Mã phiếu báo tiền trọ", "Phòng", "Người thuê", "Mã hợp đồng",
            "Từ ngày", "Đến ngày", "Tiền phòng", "Tiền điện", "Tiền nước",
            "Tổng tiền dịch vụ", "Chi tiết dịch vụ", "Giảm trừ", "Tổng phải thanh toán", "Đã thu",
            "Còn nợ", "Trạng thái hợp đồng", "Trạng thái thanh toán"
        };

        for (var column = 0; column < headers.Length; column++)
        {
            worksheet.Cell(7, column + 1).Value = headers[column];
        }

        var headerRange = worksheet.Range(7, 1, 7, headers.Length);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.BackgroundColor = XLColor.LightBlue;
        headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        headerRange.Style.Alignment.WrapText = true;

        for (var index = 0; index < reportRows.Count; index++)
        {
            var row = reportRows[index];
            var invoice = row.Invoice;
            var excelRow = index + 8;
            var startDate = invoice.BillingStartDate ?? invoice.BillingMonth;
            var endDate = invoice.BillingEndDate ?? invoice.BillingMonth.AddMonths(1).AddDays(-1);

            worksheet.Cell(excelRow, 1).Value = index + 1;
            worksheet.Cell(excelRow, 2).Value = invoice.InvoiceCode;
            worksheet.Cell(excelRow, 3).Value = invoice.RoomLabelSnapshot;
            worksheet.Cell(excelRow, 4).Value = invoice.PrimaryTenantName;
            worksheet.Cell(excelRow, 5).Value = invoice.ContractCodeSnapshot;
            worksheet.Cell(excelRow, 6).Value = startDate;
            worksheet.Cell(excelRow, 7).Value = endDate;
            worksheet.Cell(excelRow, 8).Value = invoice.RentAmount;
            worksheet.Cell(excelRow, 9).Value = invoice.ElectricityAmount;
            worksheet.Cell(excelRow, 10).Value = invoice.WaterAmount;
            worksheet.Cell(excelRow, 11).Value = row.ServiceAmount;
            worksheet.Cell(excelRow, 12).Value = row.ServiceDetails;
            worksheet.Cell(excelRow, 13).Value = invoice.DiscountAmount;
            worksheet.Cell(excelRow, 14).Value = invoice.TotalAmount;
            worksheet.Cell(excelRow, 15).Value = row.PaidAmount;
            worksheet.Cell(excelRow, 16).Value = row.RemainingAmount;
            worksheet.Cell(excelRow, 17).Value = invoice.Contract?.Status switch
            {
                "Active" => "Đang hiệu lực",
                "Expired" => "Hết hạn",
                "Terminated" => "Đã chấm dứt",
                "Completed" => "Đã hoàn thành",
                "Cancelled" => "Đã hủy",
                "Draft" => "Bản nháp",
                _ => invoice.Contract?.Status ?? string.Empty
            };
            worksheet.Cell(excelRow, 18).Value = row.PaymentStatus;
        }

        if (reportRows.Count > 0)
        {
            worksheet.Range(8, 8, reportRows.Count + 7, 11).Style.NumberFormat.Format = "#,##0";
            worksheet.Range(8, 12, reportRows.Count + 7, 12).Style.Alignment.WrapText = true;
            worksheet.Range(8, 13, reportRows.Count + 7, 16).Style.NumberFormat.Format = "#,##0";
            worksheet.Range(8, 6, reportRows.Count + 7, 7).Style.DateFormat.Format = "dd/MM/yyyy";
        }

        worksheet.SheetView.FreezeRows(7);
        worksheet.Columns().AdjustToContents();
        worksheet.Column(3).Width = Math.Min(Math.Max(worksheet.Column(3).Width, 18), 30);
        worksheet.Column(4).Width = Math.Min(Math.Max(worksheet.Column(4).Width, 20), 35);
        worksheet.Column(12).Width = Math.Min(Math.Max(worksheet.Column(12).Width, 26), 48);
        worksheet.Column(17).Width = 20;
        worksheet.Column(18).Width = 22;
        var usedRange = worksheet.RangeUsed();
        if (usedRange is not null)
        {
            usedRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            usedRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        var fileName = $"BaoCaoThuTienCongNo_{period:yyyyMM}.xlsx";
        return File(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAmounts(
        int id,
        decimal rentAmount,
        decimal discountAmount,
        string? billingMonth)
    {
        var wantsJson = string.Equals(
            Request.Headers["X-Requested-With"].ToString(),
            "XMLHttpRequest",
            StringComparison.OrdinalIgnoreCase);

        if (!ModelState.IsValid)
        {
            const string message = "Dữ liệu khoản tiền không hợp lệ. Vui lòng kiểm tra lại.";
            if (wantsJson)
            {
                return BadRequest(new { success = false, message });
            }

            TempData["ErrorMessage"] = message;
            return RedirectToAction(nameof(Index), new { billingMonth });
        }

        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        var invoice = await _context.Invoices
            .Include(item => item.Receipts)
            .Include(item => item.ServiceItems)
            .AsSplitQuery()
            .FirstOrDefaultAsync(item => item.InvoiceId == id);

        if (invoice is null)
        {
            await transaction.RollbackAsync();
            if (wantsJson)
            {
                return NotFound(new { success = false, message = "Không tìm thấy phiếu báo tiền trọ." });
            }

            return NotFound();
        }

        var returnPeriod = TryParseBillingMonth(billingMonth, out var parsedPeriod)
            ? parsedPeriod
            : new DateTime(invoice.BillingMonth.Year, invoice.BillingMonth.Month, 1);
        var returnMonth = returnPeriod.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        if (invoice.Status == "Paid" || invoice.Receipts.Count > 0)
        {
            await transaction.RollbackAsync();
            const string message = "Không thể sửa khoản tiền sau khi phiếu báo tiền trọ đã phát sinh phiếu thu.";
            if (wantsJson)
            {
                return BadRequest(new { success = false, message });
            }

            TempData["ErrorMessage"] = message;
            return RedirectToAction(nameof(Index), new { billingMonth = returnMonth });
        }

        if (rentAmount < 0m || discountAmount < 0m)
        {
            await transaction.RollbackAsync();
            const string message = "Các khoản tiền không được nhỏ hơn 0.";
            if (wantsJson)
            {
                return BadRequest(new { success = false, message });
            }

            TempData["ErrorMessage"] = message;
            return RedirectToAction(nameof(Index), new { billingMonth = returnMonth });
        }

        var serviceTotal = invoice.ServiceItems.Sum(item => item.Amount);
        var amountBeforeDiscount = rentAmount
            + invoice.ElectricityAmount
            + invoice.WaterAmount
            + serviceTotal;

        if (discountAmount > amountBeforeDiscount)
        {
            await transaction.RollbackAsync();
            const string message = "Tiền giảm trừ không được lớn hơn tổng tiền trước khi giảm.";
            if (wantsJson)
            {
                return BadRequest(new { success = false, message });
            }

            TempData["ErrorMessage"] = message;
            return RedirectToAction(nameof(Index), new { billingMonth = returnMonth });
        }

        invoice.RentAmount = rentAmount;
        invoice.DiscountAmount = discountAmount;
        invoice.TotalAmount = amountBeforeDiscount - discountAmount;

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            var message = $"Đã tự động lưu thay đổi phiếu báo tiền trọ {invoice.InvoiceCode}.";

            if (wantsJson)
            {
                return Json(new
                {
                    success = true,
                    invoiceId = invoice.InvoiceId,
                    totalAmount = invoice.TotalAmount,
                    message
                });
            }

            TempData["SuccessMessage"] = message;
        }
        catch (Exception exception) when (exception is DbUpdateException or SqlException)
        {
            await transaction.RollbackAsync();
            const string message = "Không thể lưu các khoản tiền. Vui lòng thử lại.";
            if (wantsJson)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message });
            }

            TempData["ErrorMessage"] = message;
        }

        return RedirectToAction(nameof(Index), new { billingMonth = returnMonth });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateMonth(string? billingMonth)
    {
        if (!TryParseBillingMonth(billingMonth, out var period))
        {
            TempData["ErrorMessage"] = "Vui lòng chọn kỳ thanh toán hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        var currentMonth = CurrentMonth();
        if (period > currentMonth)
        {
            TempData["ErrorMessage"] = "Chưa thể lập phiếu báo tiền trọ cho kỳ trong tương lai.";
            return RedirectToAction(nameof(Index), new
            {
                billingMonth = currentMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture)
            });
        }

        var periodEnd = period.AddMonths(1).AddDays(-1);
        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        var periodConfig = await _context.InvoicePeriodConfigs
            .FirstOrDefaultAsync(item => item.BillingMonth == period);
        var currentConfig = await _context.SystemConfigs
            .AsNoTracking()
            .OrderBy(item => item.ConfigId)
            .FirstOrDefaultAsync();

        // Include every non-draft contract whose effective rental dates overlap this calendar month.
        var contracts = await _context.RentalContracts
            .Where(contract =>
                contract.Status != "Draft"
                && contract.Status != "Cancelled"
                && contract.StartDate.Date <= periodEnd
                && (contract.ActualEndDate ?? contract.EndDate).Date >= period)
            .Include(contract => contract.Room)
                .ThenInclude(room => room.Building)
            .Include(contract => contract.ContractTenants)
                .ThenInclude(assignment => assignment.Tenant)
            .Include(contract => contract.ContractServices)
                .ThenInclude(item => item.Service)
            .AsSplitQuery()
            .AsNoTracking()
            .OrderBy(contract => contract.Room.Building.BuildingName)
            .ThenBy(contract => contract.Room.RoomCode)
            .ThenBy(contract => contract.StartDate)
            .ToListAsync();

        if (contracts.Count == 0)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Không tìm thấy hợp đồng có thời gian thuê giao với tháng này.";
            return RedirectToAction(nameof(Index), new
            {
                billingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture)
            });
        }

        var contractIds = contracts.Select(contract => contract.ContractId).ToList();
        var roomIds = contracts.Select(contract => contract.RoomId).Distinct().ToList();

        var settlements = await _context.MoveOutSettlements
            .AsNoTracking()
            .Where(item => contractIds.Contains(item.ContractId))
            .ToDictionaryAsync(item => item.ContractId);

        var existingInvoices = await _context.Invoices
            .Where(invoice => invoice.BillingMonth == period)
            .ToListAsync();
        var existingSet = existingInvoices
            .Select(invoice => invoice.ContractId)
            .ToHashSet();

        var isNewPeriodConfig = false;
        string? legacyPriceWarning = null;

        if (periodConfig is null)
        {
            if (existingInvoices.Count > 0)
            {
                periodConfig = CreatePeriodConfigFromExistingInvoices(period, existingInvoices);
                isNewPeriodConfig = true;

                if (existingInvoices.Select(invoice => invoice.ElectricityUnitPrice).Distinct().Count() > 1
                    || existingInvoices.Select(invoice => invoice.WaterUnitPrice).Distinct().Count() > 1)
                {
                    legacyPriceWarning = $"Kỳ {period:MM/yyyy} đã có phiếu báo tiền trọ với đơn giá điện hoặc nước không đồng nhất. Hệ thống dùng mức xuất hiện nhiều nhất làm bộ giá tham chiếu cho phiếu báo còn thiếu; vui lòng kiểm tra lại phiếu báo cũ.";
                }
            }
            else if (currentConfig is not null
                && currentConfig.ElectricityPrice > 0m
                && currentConfig.WaterPrice > 0m)
            {
                periodConfig = CreatePeriodConfigFromSystemConfig(period, currentConfig);
                isNewPeriodConfig = true;
            }
            else
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Chưa có cấu hình đơn giá điện, nước. Hãy cập nhật đơn giá tại mục Quản lý dịch vụ trước khi lập phiếu báo tiền trọ.";
                return RedirectToAction(nameof(Index), new
                {
                    billingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture)
                });
            }
        }

        // A room may have multiple contracts in one month, provided their occupied dates do not overlap.
        var occupiedPeriods = new Dictionary<int, (DateTime Start, DateTime End)>();
        foreach (var contract in contracts)
        {
            var effectiveEnd = (contract.ActualEndDate ?? contract.EndDate).Date;
            if (settlements.TryGetValue(contract.ContractId, out var settlement)
                && settlement.MoveOutDate.Date < effectiveEnd)
            {
                effectiveEnd = settlement.MoveOutDate.Date;
            }

            var start = contract.StartDate.Date > period ? contract.StartDate.Date : period;
            var end = effectiveEnd < periodEnd ? effectiveEnd : periodEnd;

            if (start <= end)
            {
                occupiedPeriods[contract.ContractId] = (start, end);
            }
        }

        if (occupiedPeriods.Count == 0)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Không có hợp đồng nào còn thời gian thuê trong tháng đã chọn.";
            return RedirectToAction(nameof(Index), new
            {
                billingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture)
            });
        }

        var conflictingRoomIds = new HashSet<int>();
        foreach (var roomGroup in contracts
            .Where(contract => occupiedPeriods.ContainsKey(contract.ContractId))
            .GroupBy(contract => contract.RoomId))
        {
            var ordered = roomGroup
                .Select(contract => occupiedPeriods[contract.ContractId])
                .OrderBy(item => item.Start)
                .ToList();

            DateTime? previousEnd = null;
            foreach (var item in ordered)
            {
                if (previousEnd.HasValue && item.Start <= previousEnd.Value)
                {
                    conflictingRoomIds.Add(roomGroup.Key);
                    break;
                }

                if (!previousEnd.HasValue || item.End > previousEnd.Value)
                {
                    previousEnd = item.End;
                }
            }
        }

        var priorReadings = await _context.UtilityReadings
            .AsNoTracking()
            .Where(reading => roomIds.Contains(reading.RoomId) && reading.ReadingMonth < period)
            .OrderByDescending(reading => reading.ReadingMonth)
            .ThenByDescending(reading => reading.RecordedAt)
            .ToListAsync();
        var previousReadingsByRoom = priorReadings
            .GroupBy(reading => reading.RoomId)
            .ToDictionary(group => group.Key, group => group.First());

        var currentReadings = await _context.UtilityReadings
            .AsNoTracking()
            .Where(reading => roomIds.Contains(reading.RoomId) && reading.ReadingMonth == period)
            .ToDictionaryAsync(reading => reading.RoomId);

        var newInvoices = new List<Invoice>();
        var errors = new List<string>();
        var alreadyCreatedCount = 0;
        var repairedTenantSnapshotCount = 0;

        foreach (var contract in contracts)
        {
            var roomLabel = $"{contract.Room.Building.BuildingName} - Phòng {contract.Room.RoomCode}";

            if (!occupiedPeriods.TryGetValue(contract.ContractId, out var occupiedPeriod))
            {
                continue;
            }

            if (conflictingRoomIds.Contains(contract.RoomId))
            {
                errors.Add($"{roomLabel}: thời gian thuê của các hợp đồng trong tháng đang bị chồng lấn; hãy kiểm tra lại ngày bắt đầu và ngày trả phòng.");
                continue;
            }

            if (existingSet.Contains(contract.ContractId))
            {
                var existingInvoice = existingInvoices.First(invoice => invoice.ContractId == contract.ContractId);
                if (string.IsNullOrWhiteSpace(existingInvoice.TenantNamesSnapshot)
                    || string.Equals(
                        existingInvoice.TenantNamesSnapshot,
                        "Chưa có thông tin người thuê",
                        StringComparison.Ordinal))
                {
                    var recoveredTenantNames = BuildTenantNames(
                        contract,
                        occupiedPeriod.Start,
                        occupiedPeriod.End);
                    if (!string.Equals(
                        recoveredTenantNames,
                        "Chưa có thông tin người thuê",
                        StringComparison.Ordinal))
                    {
                        existingInvoice.TenantNamesSnapshot = recoveredTenantNames;
                        repairedTenantSnapshotCount++;
                    }
                }

                alreadyCreatedCount++;
                continue;
            }

            var hasSettlement = settlements.TryGetValue(contract.ContractId, out var moveOutSettlement);
            var endsBeforeMonthEnd = occupiedPeriod.End < periodEnd;
            var hasFinalSettlementReading = hasSettlement
                && moveOutSettlement!.MoveOutDate.Date == occupiedPeriod.End;

            if (endsBeforeMonthEnd && !hasFinalSettlementReading)
            {
                errors.Add($"{roomLabel}: hợp đồng kết thúc giữa tháng nhưng chưa có phiếu quyết toán với chỉ số điện nước cuối cùng.");
                continue;
            }

            decimal previousElectricity;
            decimal previousWater;
            if (contract.StartDate.Date >= period)
            {
                if (!contract.MoveInElectricityReading.HasValue || !contract.MoveInWaterReading.HasValue)
                {
                    errors.Add($"{roomLabel}: hợp đồng bắt đầu trong tháng nhưng chưa có chỉ số điện nước bàn giao. Hãy bổ sung tại chi tiết hợp đồng.");
                    continue;
                }

                previousElectricity = contract.MoveInElectricityReading.Value;
                previousWater = contract.MoveInWaterReading.Value;
            }
            else if (previousReadingsByRoom.TryGetValue(contract.RoomId, out var previousReading))
            {
                previousElectricity = previousReading.ElectricityReading;
                previousWater = previousReading.WaterReading;
            }
            else
            {
                errors.Add($"{roomLabel}: không tìm thấy chỉ số điện nước kỳ trước để xác định mức tiêu thụ đầu tháng.");
                continue;
            }

            decimal currentElectricity;
            decimal currentWater;
            if (hasFinalSettlementReading)
            {
                currentElectricity = moveOutSettlement!.FinalElectricityReading;
                currentWater = moveOutSettlement.FinalWaterReading;
            }
            else if (currentReadings.TryGetValue(contract.RoomId, out var currentReading))
            {
                currentElectricity = currentReading.ElectricityReading;
                currentWater = currentReading.WaterReading;
            }
            else
            {
                errors.Add($"{roomLabel}: chưa có chỉ số điện nước tháng {period:MM/yyyy}.");
                continue;
            }

            var electricityConsumption = currentElectricity - previousElectricity;
            var waterConsumption = currentWater - previousWater;
            if (electricityConsumption < 0m || waterConsumption < 0m)
            {
                errors.Add($"{roomLabel}: chỉ số điện hoặc nước cuối kỳ nhỏ hơn chỉ số đầu kỳ; chưa thể lập phiếu báo tiền trọ.");
                continue;
            }

            var applicableServices = contract.ContractServices
                .Where(item =>
                    item.StartDate.Date <= occupiedPeriod.End
                    && (!item.EndDate.HasValue || item.EndDate.Value.Date >= occupiedPeriod.Start))
                .OrderBy(item => item.Service.ServiceName)
                .ThenBy(item => item.StartDate)
                .ThenBy(item => item.ContractServiceId)
                .ToList();

            var duplicateServiceNames = applicableServices
                .GroupBy(item => item.ServiceId)
                .Where(group => group.Count() > 1)
                .Select(group => group.First().Service.ServiceName)
                .ToList();

            if (duplicateServiceNames.Count > 0)
            {
                errors.Add($"{roomLabel}: phát hiện đăng ký dịch vụ chồng lấn trong kỳ {period:MM/yyyy} ({string.Join(", ", duplicateServiceNames)}); hãy kiểm tra lại dịch vụ của hợp đồng.");
                continue;
            }

            var serviceItems = applicableServices.Select(item =>
            {
                var billableQuantity = Math.Max(item.Quantity - item.FreeQuantity, 0);
                var amount = decimal.Round(
                    billableQuantity * item.UnitPrice,
                    0,
                    MidpointRounding.AwayFromZero);

                return new InvoiceServiceItem
                {
                    ContractServiceId = item.ContractServiceId,
                    ServiceNameSnapshot = item.Service.ServiceName,
                    UnitNameSnapshot = item.Service.UnitName,
                    Quantity = item.Quantity,
                    FreeQuantitySnapshot = item.FreeQuantity,
                    UnitPriceSnapshot = item.UnitPrice,
                    Amount = amount
                };
            }).ToList();

            var serviceAmount = serviceItems.Sum(item => item.Amount);

            var tenantNames = BuildTenantNames(
                contract,
                occupiedPeriod.Start,
                occupiedPeriod.End);

            var daysInMonth = DateTime.DaysInMonth(period.Year, period.Month);
            var occupiedDays = (occupiedPeriod.End - occupiedPeriod.Start).Days + 1;
            var rentAmount = ProrateMonthlyAmount(contract.MonthlyRent, occupiedDays, daysInMonth);
            var electricityAmount = decimal.Round(
                electricityConsumption * periodConfig!.ElectricityPrice,
                0,
                MidpointRounding.AwayFromZero);
            var waterAmount = decimal.Round(
                waterConsumption * periodConfig.WaterPrice,
                0,
                MidpointRounding.AwayFromZero);
            const decimal discountAmount = 0m;
            var totalAmount = rentAmount
                + electricityAmount
                + waterAmount
                + serviceAmount
                - discountAmount;

            newInvoices.Add(new Invoice
            {
                InvoiceCode = $"HD-{period:yyyyMM}-{contract.ContractId:D4}",
                ContractId = contract.ContractId,
                BillingMonth = period,
                BillingStartDate = occupiedPeriod.Start,
                BillingEndDate = occupiedPeriod.End,
                IssuedAt = DateTime.Now,
                RoomLabelSnapshot = roomLabel,
                TenantNamesSnapshot = tenantNames,
                ContractCodeSnapshot = contract.ContractCode,
                RentAmount = rentAmount,
                PreviousElectricityReading = previousElectricity,
                CurrentElectricityReading = currentElectricity,
                ElectricityUnitPrice = periodConfig.ElectricityPrice,
                ElectricityAmount = electricityAmount,
                PreviousWaterReading = previousWater,
                CurrentWaterReading = currentWater,
                WaterUnitPrice = periodConfig.WaterPrice,
                WaterAmount = waterAmount,
                DiscountAmount = discountAmount,
                TotalAmount = totalAmount,
                Status = "Unpaid",
                ServiceItems = serviceItems
            });
        }

        var shouldSavePeriodConfig = isNewPeriodConfig
            && (existingInvoices.Count > 0 || newInvoices.Count > 0);

        if (newInvoices.Count > 0)
        {
            _context.Invoices.AddRange(newInvoices);
        }

        if (shouldSavePeriodConfig)
        {
            _context.InvoicePeriodConfigs.Add(periodConfig!);
        }

        if (newInvoices.Count > 0 || shouldSavePeriodConfig || repairedTenantSnapshotCount > 0)
        {
            try
            {
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (Exception exception) when (exception is DbUpdateException or SqlException)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Không thể lưu phiếu báo tiền trọ hoặc bộ đơn giá của kỳ. Có thể dữ liệu đã được thay đổi hoặc phiếu báo đã được lập ở phiên khác; hãy tải lại trang và kiểm tra.";
                return RedirectToAction(nameof(Index), new
                {
                    billingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture)
                });
            }
        }
        else
        {
            await transaction.RollbackAsync();
        }

        if (newInvoices.Count > 0)
        {
            TempData["SuccessMessage"] = $"Đã lập {newInvoices.Count} phiếu báo tiền trọ cho kỳ {period:MM/yyyy}. Tổng giá trị: {newInvoices.Sum(invoice => invoice.TotalAmount):N0} VNĐ."
                + (alreadyCreatedCount > 0 ? $" Bỏ qua {alreadyCreatedCount} phiếu báo đã tồn tại." : string.Empty)
                + (repairedTenantSnapshotCount > 0 ? $" Đã bổ sung thông tin người thuê cho {repairedTenantSnapshotCount} phiếu báo đã có." : string.Empty);
        }
        else if (alreadyCreatedCount > 0 && errors.Count == 0)
        {
            TempData["SuccessMessage"] = $"Các phiếu báo tiền trọ hợp lệ cho kỳ {period:MM/yyyy} đã tồn tại; không phát sinh phiếu báo trùng."
                + (repairedTenantSnapshotCount > 0 ? $" Đã bổ sung thông tin người thuê cho {repairedTenantSnapshotCount} phiếu báo." : string.Empty);
        }
        else
        {
            TempData["ErrorMessage"] = "Không tạo được phiếu báo tiền trọ mới cho kỳ này.";
        }

        var generationWarnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(legacyPriceWarning))
        {
            generationWarnings.Add(legacyPriceWarning);
        }

        generationWarnings.AddRange(errors.Take(5));
        if (errors.Count > 5)
        {
            generationWarnings.Add($"Còn {errors.Count - 5} phòng cần kiểm tra.");
        }

        if (generationWarnings.Count > 0)
        {
            TempData["GenerationWarnings"] = string.Join(" | ", generationWarnings);
        }

        return RedirectToAction(nameof(Index), new
        {
            billingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture)
        });
    }

    [HttpGet]
    public async Task<IActionResult> CreateReceipt(int invoiceId)
    {
        var invoice = await _context.Invoices
            .Include(item => item.Receipts)
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.InvoiceId == invoiceId);

        if (invoice is null)
        {
            return NotFound();
        }

        var paidAmount = CalculatePaidAmount(invoice);
        var remainingAmount = Math.Max(invoice.TotalAmount - paidAmount, 0m);
        if (remainingAmount <= 0m)
        {
            TempData["ErrorMessage"] = "Phiếu báo tiền trọ này đã được thanh toán đủ.";
            return RedirectToAction(nameof(Details), new { id = invoiceId });
        }

        var model = new ReceiptCreateViewModel
        {
            InvoiceId = invoice.InvoiceId,
            InvoiceCode = invoice.InvoiceCode,
            RoomLabel = invoice.RoomLabelSnapshot,
            TenantNames = invoice.PrimaryTenantName,
            BillingMonth = invoice.BillingMonth,
            TotalAmount = invoice.TotalAmount,
            PaidAmount = paidAmount,
            RemainingAmount = remainingAmount,
            Amount = remainingAmount,
            ReceivedAt = DateTime.Now,
            PaymentMethod = "Cash",
            PayerName = GetDefaultPayerName(invoice)
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateReceipt(ReceiptCreateViewModel model)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var invoice = await _context.Invoices
            .Include(item => item.Receipts)
            .FirstOrDefaultAsync(item => item.InvoiceId == model.InvoiceId);

        if (invoice is null)
        {
            return NotFound();
        }

        var paidAmount = CalculatePaidAmount(invoice);
        var remainingAmount = Math.Max(invoice.TotalAmount - paidAmount, 0m);

        model.InvoiceCode = invoice.InvoiceCode;
        model.RoomLabel = invoice.RoomLabelSnapshot;
        model.TenantNames = invoice.PrimaryTenantName;
        model.BillingMonth = invoice.BillingMonth;
        model.TotalAmount = invoice.TotalAmount;
        model.PaidAmount = paidAmount;
        model.RemainingAmount = remainingAmount;

        if (remainingAmount <= 0m)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Phiếu báo tiền trọ này đã được thanh toán đủ.";
            return RedirectToAction(nameof(Details), new { id = invoice.InvoiceId });
        }

        if (model.PaymentMethod is not ("Cash" or "BankTransfer"))
        {
            ModelState.AddModelError(nameof(model.PaymentMethod), "Vui lòng chọn phương thức nhận tiền hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(model.PayerName))
        {
            ModelState.AddModelError(nameof(model.PayerName), "Vui lòng nhập họ tên người nộp hoặc chuyển tiền.");
        }

        if (model.ReceivedAt > DateTime.Now.AddMinutes(1))
        {
            ModelState.AddModelError(nameof(model.ReceivedAt), "Thời điểm nhận tiền không được ở tương lai.");
        }

        if (model.Amount > remainingAmount)
        {
            ModelState.AddModelError(nameof(model.Amount), "Số tiền nhận không được vượt quá số tiền còn nợ của phiếu báo tiền trọ.");
        }

        if (!ModelState.IsValid)
        {
            await transaction.RollbackAsync();
            return View(model);
        }

        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var receipt = new Receipt
        {
            ReceiptCode = $"PT-{DateTime.Now:yyyyMMdd}-{suffix}",
            InvoiceId = invoice.InvoiceId,
            PaymentMethod = model.PaymentMethod,
            PayerName = model.PayerName.Trim(),
            CollectorName = User.Identity?.Name?.Trim(),
            ReceivedAt = model.ReceivedAt,
            Amount = model.Amount,
            Notes = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim()
        };

        _context.Receipts.Add(receipt);
        invoice.Status = paidAmount + model.Amount >= invoice.TotalAmount
            ? "Paid"
            : "PartiallyPaid";

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["SuccessMessage"] = $"Đã lập phiếu thu {receipt.ReceiptCode} với số tiền {receipt.Amount:N0} VNĐ.";
            return RedirectToAction(nameof(Details), new { id = invoice.InvoiceId });
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(string.Empty, "Không thể lưu phiếu thu. Vui lòng tải lại trang và thử lại.");
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> PrintReceipt(int id)
    {
        var receipt = await _context.Receipts
            .Include(item => item.Invoice)
                .ThenInclude(invoice => invoice.Receipts)
            .FirstOrDefaultAsync(item => item.ReceiptId == id);

        return receipt is null ? NotFound() : View(receipt);
    }

    [HttpGet]
    public async Task<IActionResult> PrintInvoice(int id)
    {
        var invoice = await _context.Invoices
            .Include(item => item.Receipts)
            .Include(item => item.ServiceItems)
            .AsSplitQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.InvoiceId == id);

        if (invoice is null)
        {
            return NotFound();
        }

        var bankConfig = await _context.SystemConfigs
            .AsNoTracking()
            .OrderBy(item => item.ConfigId)
            .FirstOrDefaultAsync();

        ViewBag.BankCode = bankConfig?.BankCode;
        ViewBag.BankAccount = bankConfig?.BankAccount;
        ViewBag.AccountName = bankConfig?.AccountName;
        ViewBag.TransferContent = BuildTransferContent(invoice);
        ViewBag.VietQrUrl = BuildStaticVietQrUrl(bankConfig);

        return View(invoice);
    }

    [HttpGet]
    public async Task<IActionResult> PrintAll(string? month, string? billingMonth)
    {
        var rawMonth = !string.IsNullOrWhiteSpace(month) ? month : billingMonth;
        if (!TryParseBillingMonth(rawMonth, out var period))
        {
            TempData["ErrorMessage"] = "Vui lòng chọn kỳ thanh toán hợp lệ để in.";
            return RedirectToAction(nameof(Index));
        }

        var currentMonth = CurrentMonth();
        if (period > currentMonth)
        {
            TempData["ErrorMessage"] = "Chưa có phiếu báo tiền trọ cho kỳ trong tương lai.";
            return RedirectToAction(nameof(Index), new
            {
                billingMonth = currentMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture)
            });
        }

        var invoices = await _context.Invoices
            .Where(invoice => invoice.BillingMonth == period)
            .Include(invoice => invoice.Contract)
                .ThenInclude(contract => contract.Room)
                    .ThenInclude(room => room.Building)
            .Include(invoice => invoice.Receipts)
            .Include(invoice => invoice.ServiceItems)
            .AsSplitQuery()
            .AsNoTracking()
            .ToListAsync();

        if (invoices.Count == 0)
        {
            TempData["ErrorMessage"] = $"Chưa có phiếu báo tiền trọ nào trong kỳ {period:MM/yyyy} để in.";
            return RedirectToAction(nameof(Index), new
            {
                billingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture)
            });
        }

        var bankConfig = await _context.SystemConfigs
            .AsNoTracking()
            .OrderBy(item => item.ConfigId)
            .FirstOrDefaultAsync();
        var vietQrUrl = BuildStaticVietQrUrl(bankConfig);

        var sortedInvoices = invoices
            .OrderBy(invoice => invoice.Contract?.Room?.Building?.BuildingName ?? invoice.RoomLabelSnapshot, NaturalStringComparer.Instance)
            .ThenBy(invoice => invoice.Contract?.Room?.RoomCode ?? invoice.RoomLabelSnapshot, NaturalStringComparer.Instance)
            .ThenBy(invoice => invoice.InvoiceCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(invoice => invoice.InvoiceId)
            .Select(invoice => new InvoicePrintItemViewModel
            {
                Invoice = invoice,
                BankCode = bankConfig?.BankCode,
                BankAccount = bankConfig?.BankAccount,
                AccountName = bankConfig?.AccountName,
                TransferContent = BuildTransferContent(invoice),
                VietQrUrl = vietQrUrl
            })
            .ToList();

        var model = new InvoicePrintAllViewModel
        {
            BillingMonth = period.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            BillingMonthDisplay = period.ToString("MM/yyyy", CultureInfo.InvariantCulture),
            Invoices = sortedInvoices
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var invoice = await _context.Invoices
            .Include(item => item.Contract)
            .Include(item => item.Receipts)
            .Include(item => item.ServiceItems)
            .AsSplitQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.InvoiceId == id);

        if (invoice is null)
        {
            return NotFound();
        }

        var bankConfig = await _context.SystemConfigs
            .AsNoTracking()
            .OrderBy(item => item.ConfigId)
            .FirstOrDefaultAsync();

        ViewBag.BankCode = bankConfig?.BankCode;
        ViewBag.BankAccount = bankConfig?.BankAccount;
        ViewBag.AccountName = bankConfig?.AccountName;
        ViewBag.TransferContent = BuildTransferContent(invoice);
        ViewBag.VietQrUrl = BuildStaticVietQrUrl(bankConfig);

        return View(invoice);
    }

    private static InvoicePeriodConfig CreatePeriodConfigFromSystemConfig(
        DateTime period,
        SystemConfig config)
    {
        return new InvoicePeriodConfig
        {
            BillingMonth = period,
            ElectricityPrice = config.ElectricityPrice,
            WaterPrice = config.WaterPrice
        };
    }

    private static InvoicePeriodConfig CreatePeriodConfigFromExistingInvoices(
        DateTime period,
        IReadOnlyCollection<Invoice> invoices)
    {
        return new InvoicePeriodConfig
        {
            BillingMonth = period,
            ElectricityPrice = MostCommonAmount(invoices.Select(invoice => invoice.ElectricityUnitPrice)),
            WaterPrice = MostCommonAmount(invoices.Select(invoice => invoice.WaterUnitPrice))
        };
    }

    private static string FormatServiceDetailsForExcel(IEnumerable<InvoiceServiceItem> serviceItems)
    {
        var entries = serviceItems
            .OrderBy(item => item.ServiceNameSnapshot)
            .ThenBy(item => item.InvoiceServiceItemId)
            .Select(item =>
                $"{item.ServiceNameSnapshot} (SL: {item.Quantity}, miễn phí: {item.FreeQuantitySnapshot}, tính phí: {item.BillableQuantity} × {item.UnitPriceSnapshot:N0} đ = {item.Amount:N0} đ)");

        return string.Join("; ", entries);
    }

    private static decimal MostCommonAmount(IEnumerable<decimal> amounts)
    {
        return amounts
            .GroupBy(amount => amount)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .First()
            .Key;
    }

    private static decimal CalculatePaidAmount(Invoice invoice)
    {
        var paidAmount = invoice.Receipts.Sum(receipt => receipt.Amount);

        // Preserve older invoices that were marked Paid before receipt tracking existed.
        if (paidAmount == 0m && invoice.Status == "Paid")
        {
            return invoice.TotalAmount;
        }

        return Math.Min(paidAmount, invoice.TotalAmount);
    }

    private static string GetDefaultPayerName(Invoice invoice) =>
        invoice.PrimaryTenantName;

    private static string? BuildStaticVietQrUrl(SystemConfig? bankConfig)
    {
        if (bankConfig is null)
        {
            return null;
        }

        var bankCode = bankConfig.BankCode?.Trim();
        var bankAccount = bankConfig.BankAccount?.Trim();

        if (string.IsNullOrWhiteSpace(bankCode)
            || string.IsNullOrWhiteSpace(bankAccount)
            || bankCode.Length > 20
            || bankAccount.Length > 19
            || !bankCode.All(char.IsAsciiLetterOrDigit)
            || !bankAccount.All(char.IsAsciiLetterOrDigit))
        {
            return null;
        }

        var encodedBankCode = Uri.EscapeDataString(bankCode);
        var encodedBankAccount = Uri.EscapeDataString(bankAccount);

        return $"https://img.vietqr.io/image/{encodedBankCode}-{encodedBankAccount}-qr_only.svg";
    }

    private static string BuildTransferContent(Invoice invoice)
    {
        var invoiceCode = new string(invoice.InvoiceCode
            .Where(char.IsLetterOrDigit)
            .ToArray())
            .ToUpperInvariant();

        var tenantName = GetDefaultPayerName(invoice);
        var roomLabel = invoice.RoomLabelSnapshot;
        var roomIndex = roomLabel.LastIndexOf("Phòng ", StringComparison.OrdinalIgnoreCase);
        if (roomIndex >= 0)
        {
            roomLabel = roomLabel[roomIndex..];
        }

        var purpose = $"Đóng tiền trọ tháng {invoice.BillingMonth:MM/yyyy}";
        return string.Join(" ", new[]
        {
            invoiceCode,
            NormalizeTransferText(tenantName),
            NormalizeTransferText(roomLabel),
            NormalizeTransferText(purpose)
        }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static string NormalizeTransferText(string value)
    {
        var normalized = value
            .Replace('đ', 'd')
            .Replace('Đ', 'D')
            .Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();

        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character) || character == '/')
            {
                builder.Append(char.ToUpperInvariant(character));
            }
            else if (builder.Length > 0 && builder[^1] != ' ')
            {
                builder.Append(' ');
            }
        }

        return builder.ToString().Trim();
    }

    private static string BuildTenantNames(
        RentalContract contract,
        DateTime occupiedStart,
        DateTime occupiedEnd)
    {
        var primaryTenantName = contract.ContractTenants
            .OrderByDescending(assignment => assignment.IsPrimaryTenant)
            .ThenBy(assignment => assignment.Tenant.FullName)
            .Select(assignment => assignment.Tenant.FullName.Trim())
            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));

        return string.IsNullOrWhiteSpace(primaryTenantName)
            ? "Chưa có thông tin người thuê"
            : primaryTenantName;
    }

    private static decimal ProrateMonthlyAmount(decimal monthlyAmount, int occupiedDays, int daysInMonth)
    {
        if (monthlyAmount <= 0m || occupiedDays <= 0 || daysInMonth <= 0)
        {
            return 0m;
        }

        return decimal.Round(
            monthlyAmount * occupiedDays / daysInMonth,
            0,
            MidpointRounding.AwayFromZero);
    }

    private static DateTime CurrentMonth()
    {
        var today = DateTime.Today;
        return new DateTime(today.Year, today.Month, 1);
    }

    private static bool TryParseBillingMonth(string? value, out DateTime period)
    {
        if (DateTime.TryParseExact(
            value,
            "yyyy-MM",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed))
        {
            period = new DateTime(parsed.Year, parsed.Month, 1);
            return true;
        }

        period = default;
        return false;
    }

    private sealed class NaturalStringComparer : IComparer<string?>
    {
        public static readonly NaturalStringComparer Instance = new();
        private static readonly CultureInfo VietnameseCulture = CultureInfo.GetCultureInfo("vi-VN");

        public int Compare(string? left, string? right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }

            if (left is null)
            {
                return -1;
            }

            if (right is null)
            {
                return 1;
            }

            var leftIndex = 0;
            var rightIndex = 0;

            while (leftIndex < left.Length && rightIndex < right.Length)
            {
                if (char.IsDigit(left[leftIndex]) && char.IsDigit(right[rightIndex]))
                {
                    var leftStart = leftIndex;
                    while (leftIndex < left.Length && char.IsDigit(left[leftIndex]))
                    {
                        leftIndex++;
                    }

                    var rightStart = rightIndex;
                    while (rightIndex < right.Length && char.IsDigit(right[rightIndex]))
                    {
                        rightIndex++;
                    }

                    var leftNum = left.AsSpan(leftStart, leftIndex - leftStart).TrimStart('0');
                    var rightNum = right.AsSpan(rightStart, rightIndex - rightStart).TrimStart('0');

                    var lengthComparison = leftNum.Length.CompareTo(rightNum.Length);
                    if (lengthComparison != 0)
                    {
                        return lengthComparison;
                    }

                    var digitComparison = leftNum.CompareTo(rightNum, StringComparison.Ordinal);
                    if (digitComparison != 0)
                    {
                        return digitComparison;
                    }

                    continue;
                }

                var leftTextStart = leftIndex;
                while (leftIndex < left.Length && !char.IsDigit(left[leftIndex]))
                {
                    leftIndex++;
                }

                var rightTextStart = rightIndex;
                while (rightIndex < right.Length && !char.IsDigit(right[rightIndex]))
                {
                    rightIndex++;
                }

                var textComparison = VietnameseCulture.CompareInfo.Compare(
                    left.AsSpan(leftTextStart, leftIndex - leftTextStart),
                    right.AsSpan(rightTextStart, rightIndex - rightTextStart),
                    CompareOptions.IgnoreCase);
                if (textComparison != 0)
                {
                    return textComparison;
                }
            }

            return left.Length.CompareTo(right.Length);
        }
    }
}
