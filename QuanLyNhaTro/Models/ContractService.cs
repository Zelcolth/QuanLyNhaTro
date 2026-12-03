using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QuanLyNhaTro.Models;

public class ContractService
{
    [Key]
    public int ContractServiceId { get; set; }

    public int ContractId { get; set; }

    public int ServiceId { get; set; }

    public int? PreviousContractServiceId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Số lượng đăng ký phải lớn hơn hoặc bằng 1.")]
    public int Quantity { get; set; } = 1;

    [Range(0, int.MaxValue, ErrorMessage = "Số lượng miễn phí không được âm.")]
    public int FreeQuantity { get; set; } = 0;

    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Đơn giá không được âm.")]
    public decimal UnitPrice { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime? EndDate { get; set; }

    [StringLength(500, ErrorMessage = "Ghi chú không được vượt quá 500 ký tự.")]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [NotMapped]
    public int BillableQuantity =>
        Math.Max(Quantity - FreeQuantity, 0);

    [NotMapped]
    public decimal EstimatedMonthlyAmount =>
        decimal.Round(
            BillableQuantity * UnitPrice,
            0,
            MidpointRounding.AwayFromZero);

    public RentalContract Contract { get; set; } = null!;

    public Service Service { get; set; } = null!;

    public ICollection<InvoiceServiceItem> InvoiceServiceItems { get; set; }
        = new List<InvoiceServiceItem>();
}
