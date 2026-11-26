using System.Globalization;

namespace Shafran.Web.Services;

public static class Fmt
{
    static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    /// 22 714 637,73 — как на оригинале
    public static string Money(decimal v) => v.ToString("#,0.00", Ru);
    /// 36,000 — суммы в Moliya как на оригинале
    public static string Sum(decimal v) => v.ToString("#,0.##", CultureInfo.InvariantCulture);
    /// 16 100 000 — суммы в заявках
    public static string Money0(decimal v) => v.ToString("#,0", Ru).Replace('\u00A0', ' ').Replace('\u202F', ' ');
    public static string Num(decimal v) => v.ToString("#,0.##", Ru);
    /// 43 570 488,43 — Savdo / Mijoz оригинала (обычный пробел, запятая)
    public static string Ru2(decimal v) => v.ToString("#,0.00", CultureInfo.InvariantCulture).Replace(",", " ").Replace(".", ",");
    /// 353 425 641 — sales_monthly.php
    public static string Ru0(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ");
    public static string D(DateOnly? d) => d?.ToString("yyyy-MM-dd") ?? "";
    public static string D(DateTime? d) => d?.ToString("yyyy-MM-dd") ?? "";
    public static string Dt(DateTime? d) => d?.ToString("yyyy-MM-dd HH:mm:ss") ?? "";
}
