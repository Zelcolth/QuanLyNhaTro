using QuanLyNhaTro.Models;

namespace QuanLyNhaTro.ViewModels;

public sealed class InvoicePrintItemViewModel
{
    public Invoice Invoice { get; init; } = null!;
    public string? BankCode { get; init; }
    public string? BankAccount { get; init; }
    public string? AccountName { get; init; }
    public string TransferContent { get; init; } = string.Empty;
    public string? VietQrUrl { get; init; }

    public decimal PaidAmount
    {
        get
        {
            var paidAmount = Invoice.Receipts.Sum(receipt => receipt.Amount);
            if (paidAmount == 0m && Invoice.Status == "Paid")
            {
                return Invoice.TotalAmount;
            }

            return paidAmount;
        }
    }

    public decimal RemainingAmount => Math.Max(Invoice.TotalAmount - PaidAmount, 0m);

    public string PaymentStatus => RemainingAmount <= 0m
        ? "Đã thanh toán"
        : PaidAmount > 0m ? "Thanh toán một phần" : "Chưa thanh toán";

    public bool HasBankDetails => !string.IsNullOrWhiteSpace(BankCode)
        && !string.IsNullOrWhiteSpace(BankAccount)
        && !string.IsNullOrWhiteSpace(AccountName);
}
