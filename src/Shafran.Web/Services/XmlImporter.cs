using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

/// Импорт выгрузок учётной программы: BALANCE, GOOD, ORG, PRIHOD, PRODUCER, RASHOD, SALE (.XML) и долги (Excel).
/// Структура XML заранее неизвестна, поэтому:
///  1) строки-записи находятся автоматически (атрибуты <ROW A=".."/> или вложенные поля <ROW><A>..</A></ROW>);
///  2) нужные поля ищутся по списку возможных имён из appsettings.json → "Import" (регистр не важен);
///  3) вся запись целиком сохраняется в колонку Raw (jsonb), поэтому ничего не теряется.
public class XmlImporter(AppDb db, IConfiguration cfg, ILogger<XmlImporter> log)
{
    static XmlImporter() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static readonly string[] Types = { "BALANCE", "GOOD", "ORG", "PRIHOD", "PRODUCER", "RASHOD", "SALE", "DOLG" };

    public async Task<int> ImportAsync(string type, Stream file, int? userId, CancellationToken ct = default)
    {
        type = type.ToUpperInvariant();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        log.LogInformation("Import {Type}: начало (user={User})", type, userId?.ToString() ?? "server");
        var logRow = new ImportLog { FileType = type == "DOLG" ? "DOLG.XLSX" : type + ".XML", CreatedAt = Clock.Now, UploadedById = userId };
        try
        {
            // файл копируется во временный, чтобы читать его дважды (определение структуры + импорт)
            var tmp = Path.GetTempFileName();
            try
            {
                await using (var fs = File.Create(tmp)) await file.CopyToAsync(fs, ct);
                log.LogInformation("Import {Type}: файл получен, {Size:N0} байт", type, new FileInfo(tmp).Length);
                if (type != "DOLG" && await FixEncodingAsync(tmp, ct))
                    log.LogInformation("Import {Type}: файл в кодировке Windows-1251 без объявления — перекодирован в UTF-8", type);
                logRow.Rows = type == "DOLG" ? await ImportDebtAsync(tmp, ct) : await ImportXmlAsync(type, tmp, ct);
            }
            finally { File.Delete(tmp); }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Import {Type} failed", type);
            logRow.Error = ex.Message;
        }
        db.ImportLogs.Add(logRow);
        await db.SaveChangesAsync(ct);
        if (logRow.Error == null)
            log.LogInformation("Import {Type}: готово, {Rows:N0} строк за {Ms} мс", type, logRow.Rows, sw.ElapsedMilliseconds);
        if (logRow.Error != null) throw new InvalidOperationException(logRow.Error);
        return logRow.Rows;
    }

    // ---------------- XML ----------------

    /// FOM может прислать XML в Windows-1251 без <?xml encoding=...?> — XmlReader тогда читает его как UTF-8 и падает
    /// («Invalid character in the given encoding»). Если у файла нет BOM и объявления кодировки и он не является
    /// корректным UTF-8 — перекодируем из 1251 в UTF-8. Возвращает true, если файл перекодирован.
    static async Task<bool> FixEncodingAsync(string path, CancellationToken ct)
    {
        var head = new byte[200];
        int n;
        await using (var f = File.OpenRead(path)) n = await f.ReadAsync(head, ct);
        if (n >= 2 && ((head[0] == 0xEF && head[1] == 0xBB) || (head[0] == 0xFF && head[1] == 0xFE) || (head[0] == 0xFE && head[1] == 0xFF))) return false;
        var start = Encoding.ASCII.GetString(head, 0, n);
        if (start.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && start.Contains("encoding", StringComparison.OrdinalIgnoreCase)) return false;

        // строгая проверка UTF-8 по всему файлу
        var dec = new UTF8Encoding(false, true).GetDecoder();
        var buf = new byte[1 << 16]; var chars = new char[1 << 17];
        bool valid = true;
        await using (var f = File.OpenRead(path))
        {
            int r;
            try
            {
                while ((r = await f.ReadAsync(buf, ct)) > 0) dec.GetChars(buf, 0, r, chars, 0, false);
                dec.GetChars(buf, 0, 0, chars, 0, true);
            }
            catch (DecoderFallbackException) { valid = false; }
        }
        if (valid) return false;

        var tmp = path + ".utf8";
        using (var rd = new StreamReader(path, Encoding.GetEncoding(1251)))
        await using (var wr = new StreamWriter(tmp, false, new UTF8Encoding(false)))
        {
            var cb = new char[1 << 16]; int r;
            while ((r = await rd.ReadAsync(cb, ct)) > 0) await wr.WriteAsync(cb.AsMemory(0, r), ct);
        }
        File.Move(tmp, path, true);
        return true;
    }

    async Task<int> ImportXmlAsync(string type, string path, CancellationToken ct)
    {
        var map = new FieldMap(cfg.GetSection("Import:" + type));
        var depth = DetectRecordDepth(path);
        var first = ReadRecords(path).FirstOrDefault();
        log.LogDebug("Import {Type}: глубина записей={Depth}, поля первой строки: {Fields}", type, depth,
            first == null ? "(нет строк)" : string.Join(", ", first.Select(kv => kv.Key + "=" + (kv.Value.Length > 40 ? kv.Value[..40] + "…" : kv.Value))));
        if (first == null) log.LogWarning("Import {Type}: в файле не найдено ни одной строки", type);
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        int n;
        switch (type)
        {
            case "GOOD":
                await Exec(conn, "TRUNCATE \"ImpGoods\"", ct);
                n = await Copy(conn, "\"ImpGoods\" (\"Code\",\"Name\",\"ProducerCode\",\"Type\",\"Raw\")", path, map, (w, r) =>
                {
                    w.Write(map.Str(r, "Code")); w.Write(map.Str(r, "Name"));
                    WriteNullable(w, map.StrOrNull(r, "ProducerCode")); WriteNullable(w, map.StrOrNull(r, "Type"));
                    w.Write(Json(r), NpgsqlDbType.Jsonb);
                }, ct);
                break;
            case "ORG":
            case "PRODUCER":
                var table = type == "ORG" ? "\"ImpOrgs\"" : "\"ImpProducers\"";
                await Exec(conn, $"TRUNCATE {table}", ct);
                n = await Copy(conn, $"{table} (\"Code\",\"Name\",\"Raw\")", path, map, (w, r) =>
                {
                    w.Write(map.Str(r, "Code")); w.Write(map.Str(r, "Name")); w.Write(Json(r), NpgsqlDbType.Jsonb);
                }, ct);
                break;
            case "BALANCE":
                await Exec(conn, "TRUNCATE \"ImpBalances\"", ct);
                n = await Copy(conn, "\"ImpBalances\" (\"BranchCode\",\"GoodCode\",\"OrgCode\",\"Qty\",\"CostPrice\",\"SalePrice\",\"Expiry\",\"Raw\")", path, map, (w, r) =>
                {
                    var qty = map.Dec(r, "Qty");
                    // FOM: S = сумма остатка по себестоимости -> цена = S / Q
                    var cost = map.Has(r, "CostSum") ? (qty == 0 ? 0 : Math.Round(map.Dec(r, "CostSum") / qty, 6)) : map.Dec(r, "CostPrice");
                    w.Write(map.Str(r, "Branch")); w.Write(map.Str(r, "Good")); WriteNullable(w, map.StrOrNull(r, "Org"));
                    w.Write(qty); w.Write(cost); w.Write(map.Dec(r, "SalePrice"));
                    var exp = map.Date(r, "Expiry");
                    if (exp == null) w.WriteNull(); else w.Write(DateOnly.FromDateTime(exp.Value), NpgsqlDbType.Date);
                    w.Write(Json(r), NpgsqlDbType.Jsonb);
                }, ct);
                break;
            case "PRIHOD":
            case "RASHOD":
            case "SALE":
                // заменяем только период, который есть в файле
                var (min, max) = DateRange(path, map);
                log.LogInformation("Import {Type}: период в файле {Min:yyyy-MM-dd} … {Max:yyyy-MM-dd} — эти даты заменяются", type, min, max);
                if (min == null) log.LogWarning("Import {Type}: ни у одной строки не распознана дата (поле Date: {Names})", type, string.Join(",", cfg.GetSection($"Import:{type}:Date").Get<string[]>() ?? Array.Empty<string>()));
                if (min != null)
                    await Exec(conn, "DELETE FROM \"ImpMoves\" WHERE \"Kind\"=@k AND \"Date\">=@a AND \"Date\"<@b", ct,
                        ("k", type), ("a", min.Value.Date), ("b", max!.Value.Date.AddDays(1)));
                n = await Copy(conn, "\"ImpMoves\" (\"Kind\",\"Date\",\"BranchCode\",\"GoodCode\",\"OrgCode\",\"StaffCode\",\"DocNo\",\"Qty\",\"Sum\",\"CostSum\",\"Raw\")", path, map, (w, r) =>
                {
                    w.Write(type);
                    w.Write(map.Date(r, "Date") ?? DateTime.MinValue, NpgsqlDbType.Timestamp);
                    w.Write(map.Str(r, "Branch")); w.Write(map.Str(r, "Good"));
                    WriteNullable(w, map.StrOrNull(r, "Org")); WriteNullable(w, map.StrOrNull(r, "Staff")); WriteNullable(w, map.StrOrNull(r, "DocNo"));
                    var qty = map.Dec(r, "Qty");
                    var sum = map.Has(r, "Sum") ? map.Dec(r, "Sum") : qty * map.Dec(r, "Price");
                    var cost = map.Has(r, "CostSum") ? map.Dec(r, "CostSum") : qty * map.Dec(r, "CostPrice");
                    w.Write(qty); w.Write(sum); w.Write(cost);
                    w.Write(Json(r), NpgsqlDbType.Jsonb);
                }, ct);
                break;
            default:
                throw new ArgumentException("Noma'lum fayl turi: " + type);
        }
        await tx.CommitAsync(ct);
        if (type == "ORG") await SyncFinOrgsAsync(ct);
        await SyncBranchesAsync(ct);
        return n;
    }

    /// Аптеки в выгрузках идут кодами ORG (2..31). Привязываем коды к филиалам:
    /// существующий филиал с похожим названием получает Code, иначе создаётся новый с именем из ORG.
    async Task SyncBranchesAsync(CancellationToken ct)
    {
        var codes = await db.ImpMoves.Where(x => x.Kind == "SALE" || x.Kind == "RASHOD").Select(x => x.BranchCode)
            .Union(db.ImpBalances.Select(x => x.BranchCode)).Distinct().ToListAsync(ct);
        codes = codes.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (codes.Count == 0) return;
        var branches = await db.Branches.ToListAsync(ct);
        var known = branches.Where(b => b.Code != null).Select(b => b.Code!).ToHashSet();
        var orgNames = await db.ImpOrgs.Where(o => codes.Contains(o.Code)).ToDictionaryAsync(o => o.Code, o => o.Name, ct);
        static string Norm(string s) => new string(s.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        foreach (var code in codes.Where(c => !known.Contains(c)))
        {
            if (!orgNames.TryGetValue(code, out var name) || string.IsNullOrWhiteSpace(name)) continue; // ORG ещё не загружен
            var n = Norm(name);
            var match = branches.FirstOrDefault(b => b.Code == null && n.Length > 0 &&
                (Norm(b.Name) == n || n.StartsWith(Norm(b.Name)) || Norm(b.Name).StartsWith(n)));
            if (match != null) { match.Code = code; log.LogInformation("Филиал «{Branch}» привязан к коду ORG {Code} («{Org}»)", match.Name, code, name.Trim()); }
            else
            {
                // как в оригинале: новые филиалы из выгрузки не появляются в filials.php и фильтрах — создаём неактивным
                // (нужен только для привязки кода в отчётах); включить можно в filials.php
                log.LogInformation("Создан неактивный филиал «{Org}» для кода ORG {Code}", name.Trim(), code);
                var nextId = branches.Count == 0 ? 1 : branches.Max(b => b.Id) + 1;
                match = new Branch { Id = nextId, Name = name.Trim(), Code = code, IsActive = false };
                db.Branches.Add(match);
                branches.Add(match);
            }
            known.Add(code);
        }
        await db.SaveChangesAsync(ct);
    }

    /// Tashkilotlar (fin_org.php) = справочник ORG из FOM: ID совпадают (1 СКЛАД, 2…31 аптеки, поставщики, сотрудники 1000000xxx).
    /// Новые добавляются, названия обновляются, вручную удалённые (IsDeleted) не возвращаются.
    async Task SyncFinOrgsAsync(CancellationToken ct)
    {
        var src = await db.ImpOrgs.AsNoTracking().Select(o => new { o.Code, o.Name }).ToListAsync(ct);
        var have = await db.FinOrgs.ToDictionaryAsync(o => o.Id, ct);
        int added = 0, renamed = 0;
        foreach (var o in src)
        {
            if (!int.TryParse(o.Code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
            var name = o.Name.Trim();
            if (have.TryGetValue(id, out var f)) { if (f.Name != name && name.Length > 0) { f.Name = name; renamed++; } }
            else { db.FinOrgs.Add(new FinOrg { Id = id, Name = name }); have[id] = null!; added++; }
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("Tashkilotlar: +{Added}, переименовано {Renamed}", added, renamed);
    }

    static void WriteNullable(NpgsqlBinaryImporter w, string? v) { if (v == null) w.WriteNull(); else w.Write(v); }

    static async Task Exec(NpgsqlConnection c, string sql, CancellationToken ct, params (string, object)[] ps)
    {
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (k, v) in ps) cmd.Parameters.AddWithValue(k, v);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    static async Task<int> Copy(NpgsqlConnection c, string target, string path, FieldMap map,
        Action<NpgsqlBinaryImporter, Dictionary<string, string>> write, CancellationToken ct)
    {
        int n = 0;
        await using var w = await c.BeginBinaryImportAsync($"COPY {target} FROM STDIN (FORMAT BINARY)", ct);
        foreach (var r in ReadRecords(path))
        {
            await w.StartRowAsync(ct);
            write(w, r);
            n++;
        }
        await w.CompleteAsync(ct);
        return n;
    }

    static (DateTime? min, DateTime? max) DateRange(string path, FieldMap map)
    {
        DateTime? min = null, max = null;
        foreach (var r in ReadRecords(path))
        {
            var d = map.Date(r, "Date");
            if (d == null) continue;
            if (min == null || d < min) min = d;
            if (max == null || d > max) max = d;
        }
        return (min, max);
    }

    static string Json(Dictionary<string, string> r) => JsonSerializer.Serialize(r);

    static XmlReaderSettings Rs => new() { DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true, IgnoreWhitespace = true, XmlResolver = null };

    /// Определяет глубину элементов-записей по началу файла.
    static int DetectRecordDepth(string path)
    {
        using var r = XmlReader.Create(path, Rs);
        while (r.Read())
        {
            if (r.NodeType == XmlNodeType.Element && r.Depth >= 1 && r.HasAttributes && r.IsEmptyElement)
                return r.Depth;                                   // <ROW A="1" B="2"/>
            if (r.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && r.Depth >= 3)
                return r.Depth - 2;                               // <ROWS><ROW><A>1</A></ROW></ROWS> -> текст глубины 3, запись 1
            if (r.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && r.Depth == 2)
                return 1;
        }
        return 1;
    }

    /// Потоково читает записи как словарь ИМЯ_ПОЛЯ(верхний регистр) → значение.
    public static IEnumerable<Dictionary<string, string>> ReadRecords(string path)
    {
        int depth = DetectRecordDepth(path);
        using var r = XmlReader.Create(path, Rs);
        r.MoveToContent();
        while (!r.EOF)
        {
            if (r.NodeType == XmlNodeType.Element && r.Depth == depth)
            {
                var el = (XElement)XNode.ReadFrom(r);
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var a in el.Attributes()) d[a.Name.LocalName.ToUpperInvariant()] = a.Value;
                foreach (var c in el.Elements())
                    if (!c.HasElements) d[c.Name.LocalName.ToUpperInvariant()] = c.Value;
                yield return d;
            }
            else r.Read();
        }
    }

    // ---------------- Excel (долги) ----------------

    async Task<int> ImportDebtAsync(string path, CancellationToken ct)
    {
        var rows = ReadXlsx(path);
        if (rows.Count == 0) return 0;
        var map = new FieldMap(cfg.GetSection("Import:DOLG"));
        var header = rows[0].Select(h => h.Trim().ToUpperInvariant()).ToList();

        await db.ImpDebts.ExecuteDeleteAsync(ct);
        int n = 0;
        foreach (var row in rows.Skip(1))
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Count && i < row.Count; i++)
                if (header[i].Length > 0) d[header[i]] = row[i];
            var name = map.Has(d, "Org") ? map.Str(d, "Org") : (row.Count > 0 ? row[0] : "");
            if (string.IsNullOrWhiteSpace(name)) continue;
            var amount = map.Has(d, "Amount") ? map.Dec(d, "Amount")
                : row.Select(FieldMap.ParseDec).LastOrDefault(x => x != 0);
            var date = map.Date(d, "Date");
            db.ImpDebts.Add(new ImpDebt { OrgName = name, Amount = amount, Date = date == null ? null : DateOnly.FromDateTime(date.Value), Raw = Json(d) });
            n++;
        }
        await db.SaveChangesAsync(ct);
        return n;
    }

    /// Минимальный ридер .xlsx (первый лист) без внешних библиотек.
    static List<List<string>> ReadXlsx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var shared = new List<string>();
        var ss = zip.GetEntry("xl/sharedStrings.xml");
        if (ss != null)
            using (var s = ss.Open())
                shared = XDocument.Load(s).Root!.Elements(ns + "si").Select(si => string.Concat(si.Descendants(ns + "t").Select(t => t.Value))).ToList();

        var sheet = zip.GetEntry("xl/worksheets/sheet1.xml") ?? zip.Entries.First(e => e.FullName.StartsWith("xl/worksheets/sheet"));
        using var st = sheet.Open();
        var result = new List<List<string>>();
        foreach (var row in XDocument.Load(st).Descendants(ns + "row"))
        {
            var cells = new List<string>();
            foreach (var c in row.Elements(ns + "c"))
            {
                int col = ColIndex((string?)c.Attribute("r") ?? "");
                while (cells.Count < col) cells.Add("");
                var t = (string?)c.Attribute("t");
                var v = c.Element(ns + "v")?.Value ?? string.Concat(c.Descendants(ns + "t").Select(x => x.Value));
                if (t == "s" && int.TryParse(v, out var si) && si < shared.Count) v = shared[si];
                cells.Add(v);
            }
            result.Add(cells);
        }
        return result;
    }

    static int ColIndex(string cellRef)
    {
        int n = 0;
        foreach (var ch in cellRef)
        {
            if (!char.IsLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return Math.Max(0, n - 1);
    }
}

/// Сопоставление логических полей с именами в XML (список кандидатов из конфигурации).
public class FieldMap
{
    readonly Dictionary<string, string[]> _m = new(StringComparer.OrdinalIgnoreCase);

    public FieldMap(IConfigurationSection s)
    {
        foreach (var c in s.GetChildren())
            _m[c.Key] = c.Get<string[]>()?.Select(x => x.ToUpperInvariant()).ToArray() ?? Array.Empty<string>();
    }

    string? Raw(Dictionary<string, string> r, string field)
    {
        if (!_m.TryGetValue(field, out var names)) names = new[] { field.ToUpperInvariant() };
        foreach (var n in names)
            if (r.TryGetValue(n, out var v)) return v;
        return null;
    }

    public bool Has(Dictionary<string, string> r, string field) => Raw(r, field) != null;
    public string Str(Dictionary<string, string> r, string field) => Raw(r, field)?.Trim() ?? "";
    public string? StrOrNull(Dictionary<string, string> r, string field) { var v = Raw(r, field)?.Trim(); return string.IsNullOrEmpty(v) ? null : v; }
    public decimal Dec(Dictionary<string, string> r, string field) => ParseDec(Raw(r, field));

    public DateTime? Date(Dictionary<string, string> r, string field)
    {
        var v = Raw(r, field)?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        string[] fmts = { "yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm:ss", "dd.MM.yyyy", "dd.MM.yyyy HH:mm:ss", "dd.MM.yyyy H:mm:ss", "yyyyMMdd", "yyyyMMddHHmmss", "dd/MM/yyyy" };
        if (DateTime.TryParseExact(v, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        if (DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var oa) && oa > 20000 && oa < 80000)
            return DateTime.FromOADate(oa); // дата из Excel
        return null;
    }

    public static decimal ParseDec(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return 0;
        v = v.Replace(" ", "").Replace(" ", "").Replace(',', '.');
        return decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
    }
}
