using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// client.php — загрузка выгрузок. Поля формы как на оригинале:
/// fileToUpload_balance/good/org/prihod/producer/rashod/sale (XML) и fileToUpload_dolg (Excel).
/// Внешний сервер может слать файлы без входа: заголовок X-Api-Key или поле api_key = Upload:ImportApiKey.
[IgnoreAntiforgeryToken]
[RequestSizeLimit(512L * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 512L * 1024 * 1024)]
public class ClientModel(AppDb db, UserCtx u, XmlImporter importer, IConfiguration cfg, InboxService inbox, ILogger<ClientModel> log) : AppPage(db, u)
{
    public static readonly (string field, string file)[] Files =
    {
        ("fileToUpload_balance", "BALANCE.XML"), ("fileToUpload_good", "GOOD.XML"), ("fileToUpload_org", "ORG.XML"),
        ("fileToUpload_prihod", "PRIHOD.XML"), ("fileToUpload_producer", "PRODUCER.XML"), ("fileToUpload_rashod", "RASHOD.XML"),
        ("fileToUpload_sale", "SALE.XML"),
    };

    public string? Message { get; set; }
    public bool Ok { get; set; }

    bool ApiKeyOk()
    {
        var key = cfg["Upload:ImportApiKey"];
        if (string.IsNullOrEmpty(key)) return false;
        var given = Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrEmpty(given) && Request.HasFormContentType) given = Request.Form["api_key"].ToString();
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(given), System.Text.Encoding.UTF8.GetBytes(key));
    }

    async Task<bool> CanUploadAsync() =>
        U.Me != null && (U.IsManager || await Db.ClientAccess.AnyAsync(x => x.StaffId == U.Me.Id && x.Type == "upload"));

    public async Task<IActionResult> OnGetAsync()
    {
        if (U.Me == null) return Redirect("/login.php?returnUrl=/client.php");
        if (!await CanUploadAsync()) return Denied();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var byKey = ApiKeyOk();
        log.LogInformation("client.php POST: user={User}, byKey={ByKey}, files=[{Files}]", U.Me?.FullName ?? "-", byKey,
            Request.HasFormContentType ? string.Join("; ", Request.Form.Files.Select(f => $"{f.Name}={f.FileName} ({f.Length:N0} b)")) : "не форма: " + Request.ContentType);
        if (!byKey && U.Me == null)
        {
            // Аптечная программа шлёт файлы без нашего ключа и без нашей сессии (её нельзя перенастроить).
            // Принимаем через приёмник: запрос сохраняется целиком и разбирается.
            if (!inbox.Enabled || !inbox.IpAllowed(HttpContext)) return Unauthorized();
            var item = await inbox.CaptureAsync(HttpContext, ct);
            var res = await inbox.ProcessIfTrustedAsync(HttpContext, item.Id, ct);
            return Content("OK " + res);
        }
        if (!byKey && !await CanUploadAsync()) return Denied();

        var results = new List<string>();
        Ok = true;
        foreach (var f in Request.Form.Files)
        {
            if (f.Length == 0) continue;
            var type = f.Name.StartsWith("fileToUpload_", StringComparison.OrdinalIgnoreCase)
                ? f.Name["fileToUpload_".Length..].ToUpperInvariant() : "";
            if (!XmlImporter.Types.Contains(type)) { log.LogWarning("client.php: неизвестное поле {Field}", f.Name); results.Add($"{f.FileName}: ?"); Ok = false; continue; }
            if (type != "DOLG")
            {
                var expected = type + ".XML";
                if (!string.Equals(Path.GetFileName(f.FileName), expected, StringComparison.OrdinalIgnoreCase))
                { log.LogWarning("client.php: в поле {Field} файл «{File}», ожидался {Expected}", f.Name, f.FileName, expected); results.Add($"{f.FileName}: {expected}?"); Ok = false; continue; }
            }
            try
            {
                await using var s = f.OpenReadStream();
                var n = await importer.ImportAsync(type, s, U.Me?.Id, ct);
                results.Add($"{f.FileName}: {n}");
            }
            catch (Exception ex) { log.LogError(ex, "client.php: ошибка импорта {File}", f.FileName); results.Add($"{f.FileName}: {ex.Message}"); Ok = false; }
        }
        if (results.Count == 0) { results.Add("Fayl tanlanmagan"); Ok = false; }
        Message = string.Join("; ", results);

        if (byKey && U.Me == null)
            return Ok ? Content("OK " + Message) : BadRequest(Message);
        return Page();
    }
}
