using System.ComponentModel.DataAnnotations;

namespace QuanLyNhaTro.ViewModels;

public sealed class MoveOutSettlementViewModel
{
    public int SettlementId { get; set; }
    [Range(1, int.MaxValue)]
    public int ContractId { get; set; }
    public string ContractCode { get; set; } = string.Empty;
    public string RoomLabel { get; set; } = string.Empty;
    public string TenantNames { get; set; } = string.Empty;
    [Required(ErrorMessage = "Vui lòng chọn ngày trả phòng.")]
    public DateTime MoveOutDate { get; set; } = DateTime.Today;
    public decimal DepositAmount { get; set; }
    public decimal OutstandingInvoiceAmount { get; set; }
    public decimal InvoiceAdjustmentAmount { get; set; }
    public bool IsInvoiceReconciled { get; set; }
    public bool IsFinalReadingLocked { get; set; }

    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Chỉ số điện trước khi trả phòng không hợp lệ.")]
    public decimal PreviousElectricityReading { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Chỉ số điện khi trả phòng không hợp lệ.")]
    public decimal FinalElectricityReading { get; set; }
    public decimal ElectricityUnitPrice { get; set; }
    public decimal ElectricityAmount => decimal.Round(
        Math.Max(FinalElectricityReading - PreviousElectricityReading, 0m) * ElectricityUnitPrice,
        0, MidpointRounding.AwayFromZero);

    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Chỉ số nước trước khi trả phòng không hợp lệ.")]
    public decimal PreviousWaterReading { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Chỉ số nước khi trả phòng không hợp lệ.")]
    public decimal FinalWaterReading { get; set; }
    public decimal WaterUnitPrice { get; set; }
    public decimal WaterAmount => decimal.Round(
        Math.Max(FinalWaterReading - PreviousWaterReading, 0m) * WaterUnitPrice,
        0, MidpointRounding.AwayFromZero);

    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Phí rác không được âm.")]
    public decimal GarbageFee { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Phí vệ sinh không được âm.")]
    public decimal CleaningFee { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Phí sửa chữa không được âm.")]
    public decimal RepairFee { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Khoản phí khác không được âm.")]
    public decimal OtherFee { get; set; }
    [StringLength(1000, ErrorMessage = "Ghi chú không được vượt quá 1000 ký tự.")]
    public string? Notes { get; set; }
    public string Status { get; set; } = "Draft";
    public bool HasPreviousReading { get; set; }
    public bool HasCurrentMonthInvoice { get; set; }
    public decimal TotalDeductions => Status == "Confirmed" && !IsInvoiceReconciled
        ? OutstandingInvoiceAmount + ElectricityAmount + WaterAmount + GarbageFee
            + CleaningFee + RepairFee + OtherFee
        : OutstandingInvoiceAmount + InvoiceAdjustmentAmount + CleaningFee + RepairFee + OtherFee;
    public decimal InvoiceAdditionalCharge => Status == "Confirmed" && !IsInvoiceReconciled
        ? 0m
        : Math.Max(InvoiceAdjustmentAmount, 0m);
    public decimal InvoiceRefundCredit => Status == "Confirmed" && !IsInvoiceReconciled
        ? 0m
        : Math.Max(-InvoiceAdjustmentAmount, 0m);
    public decimal TotalPositiveDeductions => Status == "Confirmed" && !IsInvoiceReconciled
        ? TotalDeductions
        : OutstandingInvoiceAmount + InvoiceAdditionalCharge + CleaningFee + RepairFee + OtherFee;
    public decimal RefundAmount => Math.Max(DepositAmount - TotalDeductions, 0m);
    public decimal AdditionalAmountDue => Math.Max(TotalDeductions - DepositAmount, 0m);

    // Display-only reconciliation context from the move-out month invoice.
    public DateTime ContractStartDate { get; set; }
    public string? MoveOutInvoiceCode { get; set; }
    public DateTime? MoveOutInvoiceBillingMonth { get; set; }
    public DateTime? MoveOutInvoiceStartDate { get; set; }
    public DateTime? MoveOutInvoiceEndDate { get; set; }
    public decimal? MoveOutInvoiceRentAmount { get; set; }
    public decimal? MoveOutInvoiceGarbageFee { get; set; }
    public decimal? MoveOutInvoiceWifiFee { get; set; }
    public decimal? MoveOutInvoiceDiscountAmount { get; set; }
    public decimal? MoveOutInvoiceTotalAmount { get; set; }
    public decimal? MoveOutInvoiceElectricityReading { get; set; }
    public decimal? MoveOutInvoiceWaterReading { get; set; }
    public decimal? ExpectedMoveOutMonthTotal => MoveOutInvoiceTotalAmount.HasValue
        ? MoveOutInvoiceTotalAmount.Value + InvoiceAdjustmentAmount
        : null;
    public DateTime? ExpectedMoveOutStartDate => MoveOutInvoiceBillingMonth.HasValue
        ? (ContractStartDate.Date > MoveOutInvoiceBillingMonth.Value.Date
            ? ContractStartDate.Date
            : MoveOutInvoiceBillingMonth.Value.Date)
        : null;
}
