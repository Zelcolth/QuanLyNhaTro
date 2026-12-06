using System.ComponentModel.DataAnnotations;

namespace QuanLyNhaTro.ViewModels;

public sealed class BoardingHouseSettingsViewModel : IValidatableObject
{
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [StringLength(100, ErrorMessage = "Tên nhà trọ không được vượt quá 100 ký tự.")]
    [Display(Name = "Tên nhà trọ")]
    public string? BoardingHouseName { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (BoardingHouseName is not null
            && BoardingHouseName.Length > 0
            && string.IsNullOrWhiteSpace(BoardingHouseName))
        {
            yield return new ValidationResult(
                "Tên nhà trọ không được chỉ chứa khoảng trắng.",
                new[] { nameof(BoardingHouseName) });
        }
    }
}
