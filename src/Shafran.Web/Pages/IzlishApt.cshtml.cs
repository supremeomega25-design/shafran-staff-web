using Microsoft.AspNetCore.Mvc;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// izlish_apt.php — Berish / olish, как в оригинале: POST {filtr_fil, filtr_type (otdat | prinyat), filtr_fil2}.
/// Строится по CSV из izlish.php; формат CSV оригинала пока неизвестен — отчёт будет добавлен по образцу файла.
public class IzlishAptModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public string? Fil { get; set; }
    public string? Fil2 { get; set; }
    public string TypeCode { get; set; } = "otdat";
    public bool Searched { get; set; }

    public IActionResult OnGet(string? filtr_fil, string? filtr_type, string? filtr_fil2)
    {
        if (!U.IsManager) return Denied();
        Fil = filtr_fil; Fil2 = filtr_fil2; TypeCode = filtr_type == "prinyat" ? "prinyat" : "otdat";
        Searched = filtr_type != null;
        return Page();
    }

    public IActionResult OnPost(string? filtr_fil, string? filtr_type, string? filtr_fil2) =>
        Redirect($"/izlish_apt.php?filtr_fil={Uri.EscapeDataString(filtr_fil ?? "")}&filtr_type={Uri.EscapeDataString(filtr_type ?? "")}&filtr_fil2={Uri.EscapeDataString(filtr_fil2 ?? "")}");
}
