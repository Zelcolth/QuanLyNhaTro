namespace QuanLyNhaTro.ViewModels;

public sealed class InvoicePrintAllViewModel
{
    public string BillingMonth { get; init; } = string.Empty;
    public string BillingMonthDisplay { get; init; } = string.Empty;
    public List<InvoicePrintItemViewModel> Invoices { get; init; } = new();
}
