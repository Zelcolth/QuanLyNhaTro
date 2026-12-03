using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QuanLyNhaTro.Models;

public class InvoiceServiceItem
{
    [Key]
    public int InvoiceServiceItemId { get; set; }

    public int InvoiceId { get; set; }

    public int ContractServiceId { get; set; }

    [Required(ErrorMessage = "Tên dịch vụ không được để trống.")]
    [StringLength(150, ErrorMessage = "Tên dịch vụ không được vượt quá 150 ký tự.")]
    public string ServiceNameSnapshot { get; set; } = string.Empty;

    [StringLength(50, ErrorMessage = "Đơn vị tính không được vượt quá 50 ký tự.")]
    public string? UnitNameSnapshot { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Số lượng phải lớn hơn hoặc bằng 1.")]
    public int Quantity { get; set; } = 1;

    [Range(0, int.MaxValue, ErrorMessage = "Số lượng miễn phí không được âm.")]
    public int FreeQuantitySnapshot { get; set; } = 0;

    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Đơn giá không được âm.")]
    public decimal UnitPriceSnapshot { get; set; }

    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Thành tiền không được âm.")]
    public decimal Amount { get; set; }

    [NotMapped]
    public int BillableQuantity =>
        Math.Max(Quantity - FreeQuantitySnapshot, 0);

    public Invoice Invoice { get; set; } = null!;

    public ContractService ContractService { get; set; } = null!;
}
