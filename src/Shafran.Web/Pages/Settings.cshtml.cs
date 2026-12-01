using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// settings.php — настройки сайта, которые админ (уровень 1–2) меняет без перезапуска. Список — AppSettings.Defs.
public class SettingsModel(AppDb db, UserCtx u, AppSettings settings) : AppPage(db, u)
{
    public AppSettings S => settings;
    [TempData] public string? Msg { get; set; }

    public IActionResult OnGet() => U.IsAdmin ? Page() : Denied();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!U.IsAdmin) return Denied();
        var changed = 0;
        foreach (var d in AppSettings.Defs)
        {
            var raw = Request.Form[d.Key].ToString().Trim().Replace(',', '.');
            var reset = Request.Form["reset_" + d.Key] == "1";
            double? v = reset || raw == "" ? null
                : double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : settings.Stored(d.Key);
            if (v != null && (v < d.Min || v > d.Max)) { Msg = $"{d.Label}: {d.Min:0.##} – {d.Max:0.##} {d.Unit}"; return RedirectToPage(); }
            if (v == settings.Stored(d.Key)) continue;
            await settings.SetAsync(d.Key, v, $"{Me.FullName} (id={Me.Id})");
            changed++;
        }
        Msg = changed > 0 ? "OK: saqlandi" : "O'zgarish yo'q";
        return RedirectToPage();
    }
}
