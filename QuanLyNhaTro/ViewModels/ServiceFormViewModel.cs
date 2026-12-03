using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace QuanLyNhaTro.ViewModels;

public class ServiceFormViewModel
{
    public int ServiceId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã dịch vụ.")]
    [StringLength(50, ErrorMessage = "Mã dịch vụ không được vượt quá 50 ký tự.")]
    [Display(Name = "Mã dịch vụ")]
    public string ServiceCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên dịch vụ.")]
    [StringLength(150, ErrorMessage = "Tên dịch vụ không được vượt quá 150 ký tự.")]
    [Display(Name = "Tên dịch vụ")]
    public string ServiceName { get; set; } = string.Empty;

    [StringLength(50, ErrorMessage = "Đơn vị tính không được vượt quá 50 ký tự.")]
    [Display(Name = "Đơn vị tính")]
    public string? UnitName { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập đơn giá mặc định; có thể nhập 0.")]
    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Đơn giá mặc định không được âm.")]
    [Display(Name = "Đơn giá mặc định (VNĐ)")]
    public decimal DefaultPrice { get; set; } = 0m;

    [Required(ErrorMessage = "Vui lòng nhập số lượng miễn phí mặc định; có thể nhập 0.")]
    [Range(0, int.MaxValue,
        ErrorMessage = "Số lượng miễn phí mặc định không được âm.")]
    [Display(Name = "Số lượng miễn phí mặc định")]
    public int DefaultFreeQuantity { get; set; } = 0;

    [Display(Name = "Dịch vụ bắt buộc")]
    public bool IsMandatory { get; set; }

    [Display(Name = "Đang cung cấp")]
    public bool IsActive { get; set; } = true;

    [StringLength(500, ErrorMessage = "Mô tả không được vượt quá 500 ký tự.")]
    [Display(Name = "Mô tả")]
    public string? Description { get; set; }

    [BindNever]
    public bool IsUsedByContracts { get; set; }
}
