using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

public record SalesRow(string Key, string Name, decimal Sale, decimal Profit)
{
    /// Nacenka % = прибыль / себестоимость * 100
    public decimal Markup => Sale - Profit == 0 ? 0 : Math.Round(Profit / (Sale - Profit) * 100, 2);
}

/// Отчёты Savdo / Mijoz / Izlish на основе импортированных XML.
public class Reports(AppDb db)
{
    /// Ограничение отчётов Savdo одной аптекой (код ORG) — для уровня ≥ 4
    public string? OnlyBranch { get; set; }

    /// Последняя дата, за которую загружен SALE.XML
    public async Task<DateOnly?> LastSaleDayAsync()
    {
        var d = await db.ImpMoves.AsNoTracking().Where(x => x.Kind == "SALE").MaxAsync(x => (DateTime?)x.Date);
        return d == null ? null : DateOnly.FromDateTime(d.Value);
    }

    /// Код филиала в XML -> название. Если Code не задан, сопоставляется по названию.
    public async Task<Dictionary<string, string>> BranchNamesAsync()
    {
        var list = await db.Branches.AsNoTracking().ToListAsync();
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in list)
        {
            d[b.Name] = b.Name;
            if (!string.IsNullOrEmpty(b.Code)) d[b.Code] = b.Name;
        }
        return d;
    }

    public async Task<Dictionary<string, string>> StaffNamesAsync()
    {
        var list = await db.Staff.AsNoTracking().Select(x => new { x.Id, x.FullName, x.Code }).ToListAsync();
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in list)
        {
            d[s.FullName] = s.FullName;
            d[s.Id.ToString()] = s.FullName; // U в SALE.XML = ID пользователя (users.php)
            if (!string.IsNullOrEmpty(s.Code)) d[s.Code] = s.FullName;
        }
        return d;
    }

    static string Name(Dictionary<string, string> d, string? key) =>
        string.IsNullOrEmpty(key) ? "—" : d.TryGetValue(key, out var n) ? n : key;

    /// Сотрудник из FOM (поле U): если не привязан к нашему сотруднику (Kod XML в staff_info.php) — "FOM #344"
    static string StaffName(Dictionary<string, string> d, string? key) =>
        string.IsNullOrEmpty(key) ? "—" : d.TryGetValue(key, out var n) ? n : "FOM #" + key;

    /// SALE (FOM): продажи за день по аптеке и сотруднику, с себестоимостью (P) — для Savdo.
    IQueryable<ImpMove> Sales(DateTime from, DateTime toExclusive) =>
        db.ImpMoves.AsNoTracking().Where(x => x.Kind == "SALE" && x.Date >= from && x.Date < toExclusive
            && (OnlyBranch == null || x.BranchCode == OnlyBranch));

    /// RASHOD (FOM): продажи по товарам (аптека × товар × поставщик партии × день), сумма продажи без себестоимости —
    /// для отчётов по товарам/производителям/поставщикам и излишков.
    IQueryable<ImpMove> GoodsSales(DateTime from, DateTime toExclusive) =>
        db.ImpMoves.AsNoTracking().Where(x => x.Kind == "RASHOD" && x.Date >= from && x.Date < toExclusive
            && (OnlyBranch == null || x.BranchCode == OnlyBranch));

    /// sales.php — по аптекам с начала месяца
    public async Task<List<SalesRow>> ByBranchAsync(DateTime from, DateTime toExclusive)
    {
        var names = await BranchNamesAsync();
        var raw = await Sales(from, toExclusive)
            .GroupBy(x => x.BranchCode)
            .Select(g => new { g.Key, Sale = g.Sum(x => x.Sum), Cost = g.Sum(x => x.CostSum) })
            .ToListAsync();
        return raw.Select(x => new SalesRow(x.Key, Name(names, x.Key), x.Sale, x.Sale - x.Cost))
                  .OrderByDescending(x => x.Sale).ToList();
    }

    /// sales_by_staff_month.php — по сотрудникам за период
    public async Task<List<SalesRow>> ByStaffAsync(DateTime from, DateTime toExclusive)
    {
        var names = await StaffNamesAsync();
        var raw = await Sales(from, toExclusive)
            .GroupBy(x => x.StaffCode)
            .Select(g => new { g.Key, Sale = g.Sum(x => x.Sum), Cost = g.Sum(x => x.CostSum) })
            .ToListAsync();
        return raw.Select(x => new SalesRow(x.Key ?? "", StaffName(names, x.Key), x.Sale, x.Sale - x.Cost))
                  .OrderByDescending(x => x.Sale).ToList();
    }

    /// sales_by_staff.php — сотрудник × день
    public async Task<(List<DateOnly> days, List<(string name, Dictionary<DateOnly, (decimal sale, decimal profit)> cells, decimal total, decimal profit)> rows)>
        ByStaffDailyAsync(DateTime from, DateTime toExclusive)
    {
        var names = await StaffNamesAsync();
        var raw = await Sales(from, toExclusive)
            .GroupBy(x => new { x.StaffCode, x.Date.Date })
            .Select(g => new { g.Key.StaffCode, g.Key.Date, Sale = g.Sum(x => x.Sum), Cost = g.Sum(x => x.CostSum) })
            .ToListAsync();
        var days = new List<DateOnly>();
        for (var d = DateOnly.FromDateTime(from); d < DateOnly.FromDateTime(toExclusive); d = d.AddDays(1)) days.Add(d);
        var rows = raw.GroupBy(x => x.StaffCode)
            .Select(g => (
                name: StaffName(names, g.Key),
                cells: g.ToDictionary(x => DateOnly.FromDateTime(x.Date), x => (x.Sale, x.Sale - x.Cost)),
                total: g.Sum(x => x.Sale),
                profit: g.Sum(x => x.Sale - x.Cost)))
            .OrderByDescending(x => x.total).ToList();
        return (days, rows);
    }

    /// sales_monthly.php — последние 12 месяцев по аптекам
    public async Task<(List<DateOnly> months, List<(string name, decimal[] sale, decimal[] profit)> rows)> MonthlyAsync(DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);
        var from = first.ToDateTime(TimeOnly.MinValue);
        var to = new DateOnly(today.Year, today.Month, 1).AddMonths(1).ToDateTime(TimeOnly.MinValue);
        var names = await BranchNamesAsync();
        var raw = await Sales(from, to)
            .GroupBy(x => new { x.BranchCode, x.Date.Year, x.Date.Month })
            .Select(g => new { g.Key.BranchCode, g.Key.Year, g.Key.Month, Sale = g.Sum(x => x.Sum), Cost = g.Sum(x => x.CostSum) })
            .ToListAsync();
        // SALE приходит только за текущий день и копится с момента запуска сайта.
        // Для месяцев/аптек без SALE берём сумму продаж из RASHOD (себестоимости там нет -> прибыль 0).
        var have = raw.Select(x => (x.BranchCode, x.Year, x.Month)).ToHashSet();
        var fromRashod = await GoodsSales(from, to)
            .GroupBy(x => new { x.BranchCode, x.Date.Year, x.Date.Month })
            .Select(g => new { g.Key.BranchCode, g.Key.Year, g.Key.Month, Sale = g.Sum(x => x.Sum) })
            .ToListAsync();
        raw.AddRange(fromRashod.Where(x => !have.Contains((x.BranchCode, x.Year, x.Month)))
            .Select(x => new { x.BranchCode, x.Year, x.Month, x.Sale, Cost = x.Sale }));
        var months = Enumerable.Range(0, 12).Select(i => first.AddMonths(i)).ToList();
        var rows = raw.GroupBy(x => x.BranchCode).Select(g =>
        {
            var s = new decimal[12]; var p = new decimal[12];
            foreach (var x in g)
            {
                int i = (x.Year - first.Year) * 12 + x.Month - first.Month;
                if (i is >= 0 and < 12) { s[i] += x.Sale; p[i] += x.Sale - x.Cost; }
            }
            return (Name(names, g.Key), s, p);
        }).OrderByDescending(x => x.s.Sum()).ToList();
        return (months, rows);
    }

    public record ClientRow(string Name, decimal Qty, decimal Sale, decimal Profit, decimal Stock);

    /// client_list.php — продажи и остатки по товарам / производителям / поставщикам
    public async Task<List<ClientRow>> ClientAsync(string by, string? branchCode, DateTime from, DateTime toExclusive, HashSet<string>? goodFilter = null, int take = 500)
    {
        var goods = await db.ImpGoods.AsNoTracking().Select(x => new { x.Code, x.Name, x.ProducerCode }).ToListAsync();
        var goodName = goods.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var goodProd = goods.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().ProducerCode ?? "");
        var prod = (await db.ImpProducers.AsNoTracking().ToListAsync()).GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var orgs = (await db.ImpOrgs.AsNoTracking().ToListAsync()).GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().Name);

        var sq = GoodsSales(from, toExclusive);
        if (!string.IsNullOrEmpty(branchCode)) sq = sq.Where(x => x.BranchCode == branchCode);
        var sales = await sq.GroupBy(x => x.GoodCode)
            .Select(g => new { g.Key, Qty = g.Sum(x => x.Qty), Sale = g.Sum(x => x.Sum), Cost = g.Sum(x => x.CostSum) }).ToListAsync();
        if (goodFilter != null) sales = sales.Where(x => goodFilter.Contains(x.Key)).ToList();

        var bq = db.ImpBalances.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(branchCode)) bq = bq.Where(x => x.BranchCode == branchCode);
        var stock = (await bq.GroupBy(x => x.GoodCode).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToListAsync())
            .ToDictionary(x => x.Key, x => x.Qty);

        // поставщик товара = последний PRIHOD
        Dictionary<string, string> goodOrg = new();
        if (by == "suppliers")
            goodOrg = (await db.ImpMoves.AsNoTracking().Where(x => x.Kind == "PRIHOD" && x.OrgCode != null)
                    .Select(x => new { x.GoodCode, x.OrgCode, x.Date }).ToListAsync())
                .GroupBy(x => x.GoodCode).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Date).First().OrgCode!);

        string KeyOf(string good) => by switch
        {
            "producers" => goodProd.TryGetValue(good, out var p) && prod.TryGetValue(p, out var pn) ? pn : (goodProd.GetValueOrDefault(good) ?? "—"),
            "suppliers" => goodOrg.TryGetValue(good, out var o) ? (orgs.TryGetValue(o, out var on) ? on : o) : "—",
            _ => goodName.TryGetValue(good, out var gn) ? gn : good
        };

        return sales.GroupBy(x => KeyOf(x.Key))
            .Select(g => new ClientRow(g.Key, g.Sum(x => x.Qty), g.Sum(x => x.Sale), g.Sum(x => x.Sale - x.Cost),
                                       g.Sum(x => stock.GetValueOrDefault(x.Key))))
            .OrderByDescending(x => x.Sale).Take(take).ToList();
    }

    /// Товары клиента: производителя (по GOOD.ProducerCode) или поставщика (по PRIHOD.OrgCode)
    public async Task<HashSet<string>> ClientGoodsAsync(string type, string code) =>
        await ClientGoodsAsync(new[] { (type, code) });

    /// Все товары клиента — как в оригинале: объединение доступов Mahsulotlar (good), Ishlab chiqaruvchilar (producer), Ta'minotchilar (org)
    public async Task<HashSet<string>> ClientGoodsAsync(IEnumerable<(string type, string code)> access)
    {
        var acc = access.Where(a => !string.IsNullOrEmpty(a.code)).ToList();
        var goods = acc.Where(a => a.type == "good").Select(a => a.code).ToList();
        var prods = acc.Where(a => a.type == "producer").Select(a => a.code).ToList();
        var orgs = acc.Where(a => a.type is "org" or "supplier").Select(a => a.code).ToList();
        var set = new HashSet<string>(goods, StringComparer.OrdinalIgnoreCase);
        if (prods.Count > 0)
            set.UnionWith(await db.ImpGoods.AsNoTracking().Where(x => x.ProducerCode != null && prods.Contains(x.ProducerCode)).Select(x => x.Code).ToListAsync());
        if (orgs.Count > 0)
        {
            set.UnionWith(await db.ImpMoves.AsNoTracking().Where(x => (x.Kind == "PRIHOD" || x.Kind == "RASHOD") && x.OrgCode != null && orgs.Contains(x.OrgCode))
                .Select(x => x.GoodCode).Distinct().ToListAsync());
            set.UnionWith(await db.ImpBalances.AsNoTracking().Where(x => x.OrgCode != null && orgs.Contains(x.OrgCode)).Select(x => x.GoodCode).Distinct().ToListAsync());
        }
        return set;
    }

    /// Продажи и остатки клиента в разрезе аптек
    public async Task<List<ClientRow>> ClientByBranchAsync(HashSet<string> goods, DateTime from, DateTime toExclusive)
    {
        var names = await BranchNamesAsync();
        var codes = goods.ToList();
        var sales = await GoodsSales(from, toExclusive).Where(x => codes.Contains(x.GoodCode))
            .GroupBy(x => x.BranchCode)
            .Select(g => new { g.Key, Qty = g.Sum(x => x.Qty), Sale = g.Sum(x => x.Sum), Cost = g.Sum(x => x.CostSum) }).ToListAsync();
        var stock = (await db.ImpBalances.AsNoTracking().Where(x => codes.Contains(x.GoodCode))
            .GroupBy(x => x.BranchCode).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToListAsync())
            .ToDictionary(x => x.Key, x => x.Qty);
        var keys = sales.Select(x => x.Key).Union(stock.Keys).Distinct();
        return keys.Select(k =>
        {
            var s = sales.FirstOrDefault(x => x.Key == k);
            return new ClientRow(Name(names, k), s?.Qty ?? 0, s?.Sale ?? 0, (s?.Sale ?? 0) - (s?.Cost ?? 0), stock.GetValueOrDefault(k));
        }).OrderByDescending(x => x.Sale).ToList();
    }

    public record IzlishRow(string Good, string Branch, decimal Qty, decimal Cost, DateOnly? Expiry, string? TargetBranch, decimal TargetSold);

    /// izlish_apt.php — излишки: товар лежит в аптеке и не продаётся N дней,
    /// а в другой аптеке (filtr_fil2) за тот же период продаётся.
    /// type: 1 = не продаётся 30 дней, 2 = не продаётся 60 дней, 3 = срок годности < 90 дней (если в BALANCE есть срок)
    public async Task<List<IzlishRow>> IzlishAsync(string? fromBranch, int type, string? toBranch, DateOnly today, int take = 1000)
    {
        var names = await BranchNamesAsync();
        var goods = (await db.ImpGoods.AsNoTracking().Select(x => new { x.Code, x.Name }).ToListAsync())
            .GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().Name);
        int days = type == 2 ? 60 : 30;
        var since = today.AddDays(-days).ToDateTime(TimeOnly.MinValue);

        var bq = db.ImpBalances.AsNoTracking().Where(x => x.Qty > 0);
        if (!string.IsNullOrEmpty(fromBranch)) bq = bq.Where(x => x.BranchCode == fromBranch);
        if (type == 3)
        {
            var lim = today.AddDays(90);
            bq = bq.Where(x => x.Expiry != null && x.Expiry <= lim);
        }
        var bal = await bq.ToListAsync();

        var sold = (await db.ImpMoves.AsNoTracking().Where(x => x.Kind == "RASHOD" && x.Date >= since && x.Qty > 0)
                .GroupBy(x => new { x.BranchCode, x.GoodCode }).Select(g => new { g.Key.BranchCode, g.Key.GoodCode, Qty = g.Sum(x => x.Qty) })
                .ToListAsync())
            .ToDictionary(x => (x.BranchCode, x.GoodCode), x => x.Qty);

        // по каждому товару — аптеки, где он продаётся, по убыванию
        var soldByGood = sold.GroupBy(kv => kv.Key.GoodCode)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(kv => kv.Value).Select(kv => (kv.Key.BranchCode, kv.Value)).ToList());

        var res = new List<IzlishRow>();
        foreach (var b in bal)
        {
            if (type != 3 && sold.ContainsKey((b.BranchCode, b.GoodCode))) continue;
            string? target = null; decimal tq = 0;
            if (!string.IsNullOrEmpty(toBranch))
            {
                tq = sold.GetValueOrDefault((toBranch, b.GoodCode));
                if (tq <= 0) continue;
                target = toBranch;
            }
            else
            {
                if (soldByGood.TryGetValue(b.GoodCode, out var list))
                    foreach (var (br, q) in list)
                        if (br != b.BranchCode && q > 0) { target = br; tq = q; break; }
            }
            res.Add(new IzlishRow(goods.GetValueOrDefault(b.GoodCode) ?? b.GoodCode, Name(names, b.BranchCode), b.Qty, b.Qty * b.CostPrice,
                                  b.Expiry, target == null ? null : Name(names, target), tq));
        }
        return res.OrderByDescending(x => x.Cost).Take(take).ToList();
    }
}
