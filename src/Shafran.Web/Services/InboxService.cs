using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

/// Приёмник данных от аптечной программы.
/// Сервер изменить нельзя, поэтому принимаем запрос В ЛЮБОМ виде, в каком он приходит:
///  1) сохраняем целиком (метод, путь, query, заголовки, тело на диск) — чтобы точно увидеть формат;
///  2) пытаемся распознать данные (multipart с файлами, ZIP, голый XML, XML в полях формы, Excel)
///     и передаём их в XmlImporter;
///  3) отвечаем "OK".
public class InboxService(AppDb db, XmlImporter importer, IConfiguration cfg, IWebHostEnvironment env, ILogger<InboxService> log)
{
    public string Dir
    {
        get
        {
            var d = cfg["Upload:Dir"] ?? "uploads";
            if (!Path.IsPathRooted(d)) d = Path.Combine(env.ContentRootPath, d);
            d = Path.Combine(d, "inbox");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    public bool Enabled => cfg.GetValue("Inbox:Enabled", true);

    /// Реальный IP клиента. Заголовки CF-Connecting-IP / X-Forwarded-For верим ТОЛЬКО если запрос пришёл
    /// с этого же компьютера (cloudflared / nginx). Иначе любой мог бы подставить чужой IP в заголовок.
    public static string ClientIp(HttpContext http)
    {
        var remote = http.Connection.RemoteIpAddress;
        var direct = remote?.ToString() ?? "";
        if (remote == null || !IPAddress.IsLoopback(remote)) return direct;
        var h = http.Request.Headers;
        var ip = h["CF-Connecting-IP"].ToString();
        if (string.IsNullOrEmpty(ip)) ip = h["X-Forwarded-For"].ToString().Split(',')[0].Trim();
        return string.IsNullOrEmpty(ip) ? direct : ip;
    }

    /// Данные от анонимного отправителя загружаются в базу автоматически, только если его IP в Inbox:ImportIps.
    /// Остальные запросы сохраняются, и админ может разобрать их вручную на inbox.php («Qayta ishlash»).
    /// Иначе кто угодно из интернета мог бы прислать поддельный BALANCE/SALE и затереть данные.
    public bool AutoImportAllowed(HttpContext http)
    {
        var ips = cfg.GetSection("Inbox:ImportIps").Get<string[]>() ?? Array.Empty<string>();
        var ip = ClientIp(http);
        return ips.Any(a => string.Equals(a.Trim(), ip, StringComparison.OrdinalIgnoreCase));
    }

    /// Разбирает сохранённый анонимный запрос, если отправитель доверенный; иначе только пишет в лог
    public async Task<string> ProcessIfTrustedAsync(HttpContext http, long id, CancellationToken ct = default)
    {
        if (AutoImportAllowed(http)) return await ProcessAsync(id, ct);
        log.LogWarning("Inbox #{Id}: сохранён без загрузки — IP {Ip} нет в Inbox:ImportIps (разобрать вручную на inbox.php)", id, ClientIp(http));
        return "saved";
    }

    /// Пустой список AllowedIps = принимать от всех
    public bool IpAllowed(HttpContext http)
    {
        var allowed = cfg.GetSection("Inbox:AllowedIps").Get<string[]>() ?? Array.Empty<string>();
        if (allowed.Length == 0) return true;
        var ip = ClientIp(http);
        return allowed.Any(a => string.Equals(a.Trim(), ip, StringComparison.OrdinalIgnoreCase));
    }

    static readonly string[] Masked = { "Authorization", "Cookie", "X-Api-Key", "Proxy-Authorization" };

    /// Сохраняет запрос. Тело должно быть буферизовано (EnableBuffering) — читаем с начала.
    /// redactBody: вместо тела сохраняются только имена полей формы (для входа — чтобы не хранить пароль)
    public async Task<InboundRequest> CaptureAsync(HttpContext http, CancellationToken ct = default, bool redactBody = false)
    {
        var req = http.Request;
        var headers = req.Headers.ToDictionary(h => h.Key, h =>
        {
            var v = h.Value.ToString();
            // секреты храним частично: видно, какой заголовок и схема, но не весь токен
            return Masked.Contains(h.Key, StringComparer.OrdinalIgnoreCase) && v.Length > 12 ? v[..12] + "…(" + v.Length + ")" : v;
        });

        var item = new InboundRequest
        {
            ReceivedAt = Clock.Now,
            Method = req.Method,
            Path = req.Path.Value ?? "/",
            Query = req.QueryString.Value,
            Headers = JsonSerializer.Serialize(headers),
            ContentType = req.ContentType,
            RemoteIp = ClientIp(http),
        };
        db.InboundRequests.Add(item);
        await db.SaveChangesAsync(ct);

        var file = Path.Combine(Dir, item.Id + ".bin");
        if (req.Body.CanSeek) req.Body.Position = 0;
        if (redactBody)
        {
            var keys = req.HasFormContentType ? string.Join("&", (await req.ReadFormAsync(ct)).Keys.Select(k => k + "=***")) : "(tana saqlanmadi)";
            await File.WriteAllTextAsync(file, keys, ct);
        }
        else
            await using (var fs = File.Create(file))
                await req.Body.CopyToAsync(fs, ct);
        if (req.Body.CanSeek) req.Body.Position = 0;

        item.BodyFile = item.Id + ".bin";
        item.BodySize = new FileInfo(file).Length;
        await db.SaveChangesAsync(ct);
        log.LogInformation("Inbox #{Id}: {Method} {Path} {Type} {Size} bytes from {Ip}", item.Id, item.Method, item.Path, item.ContentType, item.BodySize, item.RemoteIp);
        return item;
    }

    /// Разбирает сохранённый запрос и загружает найденные файлы. Можно вызывать повторно (кнопка на inbox.php).
    public async Task<string> ProcessAsync(long id, CancellationToken ct = default)
    {
        var item = await db.InboundRequests.FirstOrDefaultAsync(x => x.Id == id, ct)
                   ?? throw new InvalidOperationException("Inbox #" + id + " topilmadi");
        var path = Path.Combine(Dir, item.BodyFile ?? "");
        var results = new List<string>();
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0) results.Add("bo'sh so'rov");
            else
            {
                var hint = TypeFromName(item.Path) ?? TypeFromQuery(item.Query);
                foreach (var (name, open) in ExtractParts(path, item.ContentType))
                {
                    var type = TypeFromName(name) ?? hint;
                    await using var s = open();
                    await ImportPartAsync(name, type, s, results, ct);
                }
                if (results.Count == 0) results.Add("ma'lumot topilmadi (format: " + (item.ContentType ?? "?") + ")");
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Inbox #{Id} process failed", id);
            results.Add("xato: " + ex.Message);
        }
        item.Result = string.Join("; ", results);
        item.Processed = results.Any(r => r.Contains(": ") && !r.Contains("xato") && !r.Contains('?'));
        await db.SaveChangesAsync(ct);
        return item.Result;
    }

    async Task ImportPartAsync(string name, string? type, Stream s, List<string> results, CancellationToken ct)
    {
        // ZIP внутри — разворачиваем
        var buffered = new MemoryStream();
        await s.CopyToAsync(buffered, ct);
        buffered.Position = 0;
        var head = buffered.Length >= 4 ? buffered.GetBuffer().AsSpan(0, 4).ToArray() : Array.Empty<byte>();

        if (head.Length == 4 && head[0] == 'P' && head[1] == 'K' && !IsXlsx(buffered))
        {
            using var zip = new ZipArchive(buffered, ZipArchiveMode.Read, leaveOpen: true);
            foreach (var e in zip.Entries.Where(e => e.Length > 0))
            {
                await using var es = e.Open();
                await ImportPartAsync(e.FullName, TypeFromName(e.FullName) ?? type, es, results, ct);
            }
            return;
        }

        if (type == null)
        {
            // тип по корневому элементу XML (<SALE>, <RASHOD> …)
            if (LooksLikeXml(buffered)) type = TypeFromXmlRoot(buffered) ?? TypeFromSignature(buffered);
            else if (IsXlsx(buffered)) type = "DOLG";
        }
        buffered.Position = 0;

        if (type == null) { results.Add($"{name}: turi?"); return; }
        if (type != "DOLG" && !LooksLikeXml(buffered)) { results.Add($"{name}: XML emas?"); return; }
        buffered.Position = 0;
        var rows = await importer.ImportAsync(type, buffered, null, ct);
        results.Add($"{name} → {type}: {rows}");
    }

    // ---------- разбор тела ----------

    /// Части запроса: файлы multipart, поля формы с XML, либо всё тело целиком.
    static IEnumerable<(string name, Func<Stream> open)> ExtractParts(string path, string? contentType)
    {
        var ct = contentType ?? "";
        if (ct.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
        {
            var boundary = HeaderUtilities.RemoveQuotes(MediaTypeHeaderValue.Parse(ct).Boundary).Value;
            if (!string.IsNullOrEmpty(boundary))
            {
                foreach (var p in ReadMultipart(path, boundary)) yield return p;
                yield break;
            }
        }
        if (ct.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            var form = QueryHelpers.ParseQuery(File.ReadAllText(path));
            // тип может прийти отдельным полем: type=SALE&data=<...>
            var typeField = form.Where(kv => kv.Key is "type" or "TYPE" or "file" or "table" or "name")
                                .Select(kv => kv.Value.ToString()).FirstOrDefault(v => TypeFromName(v) != null);
            foreach (var (k, v) in form)
            {
                var value = v.ToString();
                if (value.TrimStart().StartsWith('<'))
                {
                    var bytes = Encoding.UTF8.GetBytes(value);
                    yield return (TypeFromName(k) != null ? k : (typeField ?? k), () => new MemoryStream(bytes));
                }
            }
            yield break;
        }
        yield return ("body", () => File.OpenRead(path));
    }

    static List<(string name, Func<Stream> open)> ReadMultipart(string path, string boundary)
    {
        var list = new List<(string, Func<Stream>)>();
        using var fs = File.OpenRead(path);
        var reader = new MultipartReader(boundary, fs) { BodyLengthLimit = null };
        while (reader.ReadNextSectionAsync().GetAwaiter().GetResult() is { } section)
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var cd)) continue;
            var field = HeaderUtilities.RemoveQuotes(cd.Name).Value ?? "";
            var fileName = HeaderUtilities.RemoveQuotes(cd.FileNameStar.HasValue ? cd.FileNameStar : cd.FileName).Value;
            var ms = new MemoryStream();
            section.Body.CopyTo(ms);
            var bytes = ms.ToArray();
            if (bytes.Length == 0) continue;
            // для поля без файла берём только содержимое, похожее на XML/ZIP
            if (string.IsNullOrEmpty(fileName) && !(bytes[0] == '<' || (bytes.Length > 3 && bytes[0] == 0xEF) || (bytes[0] == 'P' && bytes.Length > 1 && bytes[1] == 'K')))
                continue;
            // имя: сначала поле (fileToUpload_sale), затем имя файла (SALE.XML)
            var name = TypeFromName(field) != null ? field : (fileName ?? field);
            list.Add((name, () => new MemoryStream(bytes)));
        }
        return list;
    }

    // ---------- определение типа ----------

    public static string? TypeFromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var n = Path.GetFileName(name.Replace('\\', '/')).ToUpperInvariant();
        if (n.StartsWith("FILETOUPLOAD_")) n = n["FILETOUPLOAD_".Length..];
        var stem = Path.GetFileNameWithoutExtension(n);
        if (XmlImporter.Types.Contains(stem)) return stem;
        if (n.EndsWith(".XLSX") || n.EndsWith(".XLS")) return "DOLG";
        // SALE_20261124.XML, RASHOD-01.XML
        foreach (var t in XmlImporter.Types.OrderByDescending(t => t.Length))
            if (stem.StartsWith(t + "_") || stem.StartsWith(t + "-") || stem.StartsWith(t + ".")
                || stem.EndsWith("_" + t) || stem.EndsWith("-" + t)) return t;
        // путь /api/sale, /upload/rashod
        foreach (var seg in name.Split('/', StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            var s = Path.GetFileNameWithoutExtension(seg).ToUpperInvariant();
            if (XmlImporter.Types.Contains(s)) return s;
        }
        return null;
    }

    static string? TypeFromQuery(string? query)
    {
        if (string.IsNullOrEmpty(query)) return null;
        foreach (var (k, v) in QueryHelpers.ParseQuery(query))
            if (k is "type" or "TYPE" or "file" or "table" or "name")
                if (TypeFromName(v.ToString()) is { } t) return t;
        return null;
    }

    static bool LooksLikeXml(MemoryStream ms)
    {
        var b = ms.GetBuffer();
        int i = 0, len = (int)ms.Length;
        if (len >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) i = 3; // UTF-8 BOM
        while (i < len && (b[i] == ' ' || b[i] == '\r' || b[i] == '\n' || b[i] == '\t')) i++;
        return i < len && b[i] == '<';
    }

    static bool IsXlsx(MemoryStream ms)
    {
        try
        {
            ms.Position = 0;
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);
            return zip.GetEntry("xl/workbook.xml") != null;
        }
        catch { return false; }
        finally { ms.Position = 0; }
    }

    /// FOM шлёт все файлы как <XMLDATA><P …/></XMLDATA> — тип узнаём по набору атрибутов строки:
    /// GOOD {I,N,P} · ORG/PRODUCER {I,N} · BALANCE {G,O,F,Q,S} · PRIHOD {D,G,O,Q,S} · RASHOD {D,G,O,F,Q,S} · SALE {D,U,O,Q,S,P,R}
    public static string? TypeFromSignature(MemoryStream ms)
    {
        try
        {
            ms.Position = 0;
            using var r = System.Xml.XmlReader.Create(ms, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
            HashSet<string>? keys = null;
            var ids = new List<long>();
            while (r.Read() && ids.Count < 200)
            {
                if (r.NodeType != System.Xml.XmlNodeType.Element || r.Depth == 0 || !r.HasAttributes) continue;
                var k = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (r.MoveToNextAttribute()) k.Add(r.LocalName);
                r.MoveToElement();
                keys ??= k;
                if (r.GetAttribute("I") is { } i && long.TryParse(i, out var id)) ids.Add(id); else if (keys.SetEquals(k)) ids.Add(long.MinValue);
            }
            if (keys == null) return null;
            bool Is(params string[] a) => keys.SetEquals(a);
            if (Is("D", "U", "O", "Q", "S", "P", "R") || (keys.Contains("U") && keys.Contains("P") && keys.Contains("D"))) return "SALE";
            if (Is("D", "G", "O", "F", "Q", "S")) return "RASHOD";
            if (Is("D", "G", "O", "Q", "S")) return "PRIHOD";
            if (Is("G", "O", "F", "Q", "S")) return "BALANCE";
            if (Is("I", "N", "P")) return "GOOD";
            if (Is("I", "N"))
                // справочник ORG содержит аптеки с маленькими кодами (1..31), PRODUCER — коды 55000+
                return ids.Any(x => x is >= 1 and <= 100) ? "ORG" : "PRODUCER";
        }
        catch { }
        finally { ms.Position = 0; }
        return null;
    }

    static string? TypeFromXmlRoot(MemoryStream ms)
    {
        try
        {
            ms.Position = 0;
            using var r = System.Xml.XmlReader.Create(ms, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
            // корень и первый дочерний элемент: <SALE>…</SALE> или <DATA><SALE …/></DATA>
            int seen = 0;
            while (r.Read() && seen < 3)
                if (r.NodeType == System.Xml.XmlNodeType.Element)
                {
                    seen++;
                    var t = TypeFromName(r.LocalName);
                    if (t != null) return t;
                }
        }
        catch { }
        finally { ms.Position = 0; }
        return null;
    }
}
