using Microsoft.AspNetCore.Mvc;
using Shafran.Web.Services;
using Shafran.Web.Data;

namespace Shafran.Web.Pages;

/// izlish.php — «Ortiqcha / muhimliklar»: как в оригинале — загрузка CSV (fileToUpload_iz) и фильтр {filtr_fil, filtr_type, filtr_fil2}.
/// Формат CSV оригинала пока неизвестен: файл сохраняется в uploads/izlish/, отчёт по нему будет добавлен по образцу файла.
public class IzlishModel(AppDb db, UserCtx u, IConfiguration cfg, IWebHostEnvironment env, ILogger<IzlishModel> log) : AppPage(db, u)
{
    public static readonly string[] Apteks =
    {
        "1 \"TETRA MED\"", "1-YUNUS OBOD 7", "5 \"FARMANI TASHMI\"", "6 \"KOMRON FARM SERVIS\"", "7 \"MANWELL-INVEST TRADE\"", "8 \"SAMARQAND\"",
        "8B \"FARHOD\"", "9 \"KADISHEVA\"", "9B \"YUNUSOBOD\"", "BERUNIY-12", "FAROBIY31", "GASTRANOM", "KELES 2 UY", "LUTFIY 24а",
        "QORA-QAMISH 2/1", "QORA-QAMISH 2/4", "QUSH BOZOR", "СКЛАД"
    };
    public string? Msg { get; set; }
    public string Dir
    {
        get
        {
            var d = cfg["Upload:Dir"] ?? "uploads";
            if (!Path.IsPathRooted(d)) d = Path.Combine(env.ContentRootPath, d);
            d = Path.Combine(d, "izlish"); Directory.CreateDirectory(d); return d;
        }
    }

    public IActionResult OnGet() => U.IsManager ? Page() : Denied();

    public async Task<IActionResult> OnPostAsync(IFormFile? fileToUpload_iz)
    {
        if (!U.IsManager) return Denied();
        if (fileToUpload_iz is { Length: > 0 } f)
        {
            var name = $"{Clock.Now:yyyyMMdd_HHmmss}_{Path.GetFileName(f.FileName)}";
            await using (var fs = System.IO.File.Create(Path.Combine(Dir, name))) await f.CopyToAsync(fs);
            log.LogInformation("izlish.php: CSV saqlandi {File} ({Size} bayt, {By})", name, f.Length, Me.Login);
            Msg = $"Fayl saqlandi: {name}";
        }
        return Page();
    }
}
