using System.ComponentModel.DataAnnotations;

namespace QuanLyNhaTro.Models;

public class Service
{
    [Key]
    public int ServiceId { get; set; }

    [Required(ErrorMessage = "Mã dịch vụ không được để trống.")]
    [StringLength(50, ErrorMessage = "Mã dịch vụ không được vượt quá 50 ký tự.")]
    public string ServiceCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Tên dịch vụ không được để trống.")]
    [StringLength(150, ErrorMessage = "Tên dịch vụ không được vượt quá 150 ký tự.")]
    public string ServiceName { get; set; } = string.Empty;

    [StringLength(50, ErrorMessage = "Đơn vị tính không được vượt quá 50 ký tự.")]
    public string? UnitName { get; set; }

    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Đơn giá mặc định không được âm.")]
    public decimal DefaultPrice { get; set; } = 0m;

    [Range(0, int.MaxValue, ErrorMessage = "Số lượng miễn phí mặc định không được âm.")]
    public int DefaultFreeQuantity { get; set; } = 0;

    public bool IsMandatory { get; set; } = false;

    public bool IsActive { get; set; } = true;

    [StringLength(500, ErrorMessage = "Mô tả không được vượt quá 500 ký tự.")]
    public string? Description { get; set; }

    public ICollection<ContractService> ContractServices { get; set; }
        = new List<ContractService>();
}
