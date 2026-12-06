using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaTro.Data;
using QuanLyNhaTro.Models;
using QuanLyNhaTro.Services;
using QuanLyNhaTro.ViewModels;

namespace QuanLyNhaTro.Controllers;

public class AccountController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IBrandingService _brandingService;

    public AccountController(
        ApplicationDbContext context,
        IPasswordHasher<User> passwordHasher,
        IBrandingService brandingService)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _brandingService = brandingService;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Room");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var username = model.Username.Trim();
        var user = await _context.Users.SingleOrDefaultAsync(item => item.Username == username);

        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "Tên đăng nhập hoặc mật khẩu không chính xác.");
            return View(model);
        }

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, model.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(string.Empty, "Tên đăng nhập hoặc mật khẩu không chính xác.");
            return View(model);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, model.Password);
            await _context.SaveChangesAsync();
        }

        await SignInUserAsync(user);

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction("Index", "Room");
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Settings()
    {
        var user = await GetSignedInUserAsync();
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        return View(await BuildSettingsViewModelAsync(user));
    }

    // Keep the previous URL working for saved bookmarks.
    [Authorize]
    [HttpGet]
    public IActionResult ChangePassword()
    {
        return RedirectToAction(nameof(Settings));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(
        [Bind(Prefix = "Profile")] UpdateAccountProfileViewModel model)
    {
        var user = await GetSignedInUserAsync();
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        if (!ModelState.IsValid)
        {
            return View("Settings", await BuildSettingsViewModelAsync(user, profile: model));
        }

        user.FullName = model.FullName.Trim();
        await _context.SaveChangesAsync();

        // Refresh the authentication cookie so User.Identity.Name immediately reflects the new name.
        await SignInUserAsync(user);

        TempData["ProfileStatusMessage"] = "Đã cập nhật họ và tên tài khoản.";
        return RedirectToAction(nameof(Settings));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateBoardingHouseName(
        [Bind(Prefix = "BoardingHouse")] BoardingHouseSettingsViewModel model)
    {
        var user = await GetSignedInUserAsync();
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        if (!ModelState.IsValid)
        {
            return View("Settings", await BuildSettingsViewModelAsync(user, boardingHouse: model));
        }

        var normalizedName = string.IsNullOrEmpty(model.BoardingHouseName)
            ? null
            : model.BoardingHouseName.Trim();

        var config = await _context.SystemConfigs
            .OrderBy(item => item.ConfigId)
            .FirstOrDefaultAsync();

        if (config is null)
        {
            config = new SystemConfig();
            _context.SystemConfigs.Add(config);
        }

        config.BoardingHouseName = normalizedName;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu tên nhà trọ. Vui lòng kiểm tra dữ liệu và thử lại.");
            return View("Settings", await BuildSettingsViewModelAsync(user, boardingHouse: model));
        }

        _brandingService.InvalidateCache();

        TempData["BoardingHouseStatusMessage"] = normalizedName is null
            ? "Đã khôi phục tên nhà trọ về mặc định."
            : "Đã lưu tên nhà trọ.";
        return RedirectToAction(nameof(Settings));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateBankInfo(
        [Bind(Prefix = "BankInfo")] BankAccountSettingsViewModel model)
    {
        var user = await GetSignedInUserAsync();
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        NormalizeBankInfo(model);

        if (!ModelState.IsValid)
        {
            return View("Settings", await BuildSettingsViewModelAsync(user, bankInfo: model));
        }

        var config = await _context.SystemConfigs
            .OrderBy(item => item.ConfigId)
            .FirstOrDefaultAsync();

        if (config is null)
        {
            config = new SystemConfig();
            _context.SystemConfigs.Add(config);
        }

        config.BankCode = model.BankCode;
        config.BankAccount = model.BankAccount;
        config.AccountName = model.AccountName;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu thông tin tài khoản nhận tiền. Vui lòng kiểm tra dữ liệu và thử lại.");
            return View("Settings", await BuildSettingsViewModelAsync(user, bankInfo: model));
        }

        TempData["BankStatusMessage"] = "Đã lưu thông tin tài khoản nhận tiền.";
        return RedirectToAction(nameof(Settings));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(
        [Bind(Prefix = "Password")] ChangePasswordViewModel model)
    {
        var user = await GetSignedInUserAsync();
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        if (!ModelState.IsValid)
        {
            return View("Settings", await BuildSettingsViewModelAsync(user, password: model));
        }

        var currentPasswordVerification = _passwordHasher.VerifyHashedPassword(
            user, user.PasswordHash, model.CurrentPassword);

        if (currentPasswordVerification == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(
                "Password.CurrentPassword",
                "Mật khẩu hiện tại không chính xác.");
            return View("Settings", await BuildSettingsViewModelAsync(user, password: model));
        }

        var newPasswordVerification = _passwordHasher.VerifyHashedPassword(
            user, user.PasswordHash, model.NewPassword);

        if (newPasswordVerification != PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(
                "Password.NewPassword",
                "Mật khẩu mới phải khác mật khẩu hiện tại.");
            return View("Settings", await BuildSettingsViewModelAsync(user, password: model));
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, model.NewPassword);
        await _context.SaveChangesAsync();

        TempData["PasswordStatusMessage"] = "Đổi mật khẩu thành công.";
        return RedirectToAction(nameof(Settings));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    private async Task<AccountSettingsViewModel> BuildSettingsViewModelAsync(
        User user,
        UpdateAccountProfileViewModel? profile = null,
        ChangePasswordViewModel? password = null,
        BankAccountSettingsViewModel? bankInfo = null,
        BoardingHouseSettingsViewModel? boardingHouse = null)
    {
        if (bankInfo is null || boardingHouse is null)
        {
            var config = await _context.SystemConfigs
                .AsNoTracking()
                .OrderBy(item => item.ConfigId)
                .FirstOrDefaultAsync();

            bankInfo ??= config is null
                ? new BankAccountSettingsViewModel()
                : new BankAccountSettingsViewModel
                {
                    BankCode = config.BankCode,
                    BankAccount = config.BankAccount,
                    AccountName = config.AccountName
                };

            boardingHouse ??= config is null
                ? new BoardingHouseSettingsViewModel()
                : new BoardingHouseSettingsViewModel
                {
                    BoardingHouseName = config.BoardingHouseName
                };
        }

        return new AccountSettingsViewModel
        {
            Username = user.Username,
            Profile = profile ?? new UpdateAccountProfileViewModel { FullName = user.FullName },
            BoardingHouse = boardingHouse,
            BankInfo = bankInfo,
            Password = password ?? new ChangePasswordViewModel()
        };
    }

    private static void NormalizeBankInfo(BankAccountSettingsViewModel model)
    {
        model.BankCode = NormalizeOptionalText(model.BankCode);
        model.BankAccount = NormalizeOptionalText(model.BankAccount);
        model.AccountName = NormalizeOptionalText(model.AccountName);
    }

    private static string? NormalizeOptionalText(string? value)
    {
        var normalizedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(normalizedValue) ? null : normalizedValue;
    }

    private async Task<User?> GetSignedInUserAsync()
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return null;
        }

        return await _context.Users.FindAsync(userId);
    }

    private async Task SignInUserAsync(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new("Username", user.Username)
        };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false });
    }
}
