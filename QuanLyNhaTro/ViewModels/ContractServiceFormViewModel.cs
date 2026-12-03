using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace QuanLyNhaTro.ViewModels;

public class ContractServiceFormViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Hợp đồng không hợp lệ.")]
    public int ContractId { get; set; }

    public int? ContractServiceId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn dịch vụ.")]
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn dịch vụ.")]
    [Display(Name = "Dịch vụ")]
    public int ServiceId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập số lượng đăng ký.")]
    [Range(1, int.MaxValue, ErrorMessage = "Số lượng đăng ký phải lớn hơn hoặc bằng 1.")]
    [Display(Name = "Số lượng đăng ký")]
    public int Quantity { get; set; } = 1;

    [Required(ErrorMessage = "Vui lòng nhập số lượng miễn phí; có thể nhập 0.")]
    [Range(0, int.MaxValue, ErrorMessage = "Số lượng miễn phí không được âm.")]
    [Display(Name = "Số lượng miễn phí")]
    public int FreeQuantity { get; set; } = 0;

    [Required(ErrorMessage = "Vui lòng nhập đơn giá; có thể nhập 0.")]
    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Đơn giá không được âm.")]
    [Display(Name = "Đơn giá áp dụng (VNĐ)")]
    public decimal UnitPrice { get; set; }

    [StringLength(500, ErrorMessage = "Ghi chú không được vượt quá 500 ký tự.")]
    [Display(Name = "Ghi chú")]
    public string? Notes { get; set; }

    [BindNever]
    public string ContractCode { get; set; } = string.Empty;

    [BindNever]
    public string RoomLabel { get; set; } = string.Empty;

    [BindNever]
    public string ServiceName { get; set; } = string.Empty;

    [BindNever]
    public string? UnitName { get; set; }

    [BindNever]
    public DateTime EffectiveStartDate { get; set; }

    [BindNever]
    public bool HasCurrentMonthInvoice { get; set; }

    [BindNever]
    public bool IsEditingScheduledFutureRecord { get; set; }

    [BindNever]
    public List<ServiceOptionViewModel> AvailableServices { get; set; } = new();
}

public class ServiceOptionViewModel
{
    public int ServiceId { get; init; }
    public string ServiceCode { get; init; } = string.Empty;
    public string ServiceName { get; init; } = string.Empty;
    public string? UnitName { get; init; }
    public decimal DefaultPrice { get; init; }
    public int DefaultFreeQuantity { get; init; }
    public bool IsMandatory { get; init; }
}