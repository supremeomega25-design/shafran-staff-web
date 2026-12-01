using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

/// Настройки, которые админ меняет на settings.php без перезапуска сайта.
/// Хранятся в таблице Meta (ключ "set:<Key>"); если не заданы — берутся из appsettings.json, иначе значение по умолчанию.
/// Новую настройку достаточно добавить в Defs и читать через Get("Key").
public class AppSettings(AppDb db, IConfiguration cfg, ILogger<AppSettings> log)
{
    /// Options — если задано, на settings.php показывается список выбора вместо числа
    public record Def(string Key, string Group, string Label, string Help, double Default, double Min, double Max, string Unit,
        (int Value, string Label)[]? Options = null);

    public static readonly Def[] Defs =
    {
        new("UI:Theme", "Ko'rinish", "Sayt dizayni",
            "Barcha foydalanuvchilar uchun: klassik (eski) yoki zamonaviy ko'rinish", 0, 0, 1, "",
            new[] { (0, "Klassik (eski)"), (1, "Zamonaviy") }),
        new("Attendance:RadiusM", "Davomat", "Keldi/Ketdi radiusi",
            "Xodim filialdan shuncha metr ichida bo'lsa, belgi qabul qilinadi (GPS xatoligi ham qo'shiladi, lekin radiusdan oshmaydi)", 150, 10, 5000, "m"),
        new("Attendance:MaxAccuracyM", "Davomat", "GPS aniqligi chegarasi",
            "Telefon joylashuvni bundan yomonroq aniqlikda bersa, belgi qabul qilinmaydi", 200, 10, 5000, "m"),
        new("Attendance:MinGapMin", "Davomat", "Takroriy belgi oralig'i",
            "Bir xil belgini (Keldi yoki Ketdi) qayta qo'yish uchun kamida shuncha daqiqa o'tishi kerak", 2, 0, 240, "daq"),
        new("Attendance:SelfieMode", "Davomat — selfi", "Belgida selfi",
            "Keldim/Ketdim bosilganda old kamera ochiladi va surat olinadi (galereyadan tanlab bo'lmaydi)", 0, 0, 2, "",
            new[] { (0, "O'chiq"), (1, "Har safar"), (2, "Tasodifiy (N tadan 1)") }),
        new("Attendance:SelfieEvery", "Davomat — selfi", "Tasodifiy rejimda N",
            "Tasodifiy rejimda o'rtacha har N ta belgidan bittasida selfi so'raladi", 5, 2, 20, ""),
        new("Attendance:PhotoDays", "Davomat — selfi", "Suratlarni saqlash muddati",
            "Shundan eski suratlar har kuni avtomatik o'chiriladi (belgining o'zi qoladi)", 60, 1, 365, "kun"),
        new("Attendance:PhotoViewers", "Davomat — selfi", "Suratlarni kim ko'radi",
            "Xodim o'z suratini doim ko'radi", 1, 0, 1, "",
            new[] { (0, "Faqat ofis (1–3)"), (1, "Ofis + filial mudiri") }),
    };

    const string Prefix = "set:";
    static Dictionary<string, string>? cache;
    static readonly object Lock = new();

    Dictionary<string, string> Load()
    {
        var c = cache;
        if (c != null) return c;
        lock (Lock)
        {
            cache ??= db.Meta.AsNoTracking().Where(x => x.Key.StartsWith(Prefix))
                .ToDictionary(x => x.Key[Prefix.Length..], x => x.Value);
            return cache;
        }
    }

    public static Def Find(string key) => Defs.First(d => d.Key == key);

    /// Значение, заданное в админке (null — не задано)
    public double? Stored(string key) =>
        Load().TryGetValue(key, out var v) && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    /// Без админки: appsettings.json → значение по умолчанию
    public double Fallback(string key) => cfg.GetValue(key, Find(key).Default);

    public double Get(string key) => Stored(key) ?? Fallback(key);

    /// Сохранить (null — вернуть к значению по умолчанию)
    public async Task SetAsync(string key, double? value, string by)
    {
        var def = Find(key);
        var k = Prefix + key;
        var row = await db.Meta.FirstOrDefaultAsync(x => x.Key == k);
        if (value == null) { if (row != null) db.Meta.Remove(row); }
        else
        {
            var v = Math.Clamp(value.Value, def.Min, def.Max).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (row == null) db.Meta.Add(new AppMeta { Key = k, Value = v }); else row.Value = v;
        }
        await db.SaveChangesAsync();
        lock (Lock) cache = null;
        log.LogWarning("Sozlamalar: {Key} = {Value} — {By}", key, value?.ToString() ?? "(default)", by);
    }
}
