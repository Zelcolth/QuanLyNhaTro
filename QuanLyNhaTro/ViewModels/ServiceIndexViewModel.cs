using System.ComponentModel.DataAnnotations;
using QuanLyNhaTro.Models;

namespace QuanLyNhaTro.ViewModels;

public sealed class UtilityPricingConfigViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập đơn giá điện.")]
    [Range(typeof(decimal), "0.01", "10000000", ErrorMessage = "Đơn giá điện phải lớn hơn 0.")]
    [Display(Name = "Đơn giá điện (VNĐ/kWh)")]
    public decimal ElectricityPrice { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập đơn giá nước.")]
    [Range(typeof(decimal), "0.01", "10000000", ErrorMessage = "Đơn giá nước phải lớn hơn 0.")]
    [Display(Name = "Đơn giá nước (VNĐ/m³)")]
    public decimal WaterPrice { get; set; }
}

public sealed class ServiceIndexViewModel
{
    public List<Service> Services { get; init; } = new();

    public HashSet<int> UsedServiceIds { get; init; } = new();

    public UtilityPricingConfigViewModel UtilityPrices { get; set; } = new();
}
