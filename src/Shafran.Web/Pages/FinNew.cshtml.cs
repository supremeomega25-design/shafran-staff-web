using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// fin_new.php — Yangi order.
/// GET ?id_zav=&summa_zay=&mode= — из заявки (fin_zayavka.php «Order tuzish»).
/// POST {id_zav, document_id, date, from_schet_id, from_organ_id, to_schet_id, to_organ_id, valyuta_id, summa, comment, statya_id, prioritet}
public class FinNewModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<FinDocType> Docs { get; set; } = new();
    public List<FinAccount> Accounts { get; set; } = new();
    public List<FinOrg> Orgs { get; set; } = new();
    public List<Currency> Currencies { get; set; } = new();
    public List<FinArticle> Articles { get; set; } = new();
    public FinRequest? Zay { get; set; }
    public decimal? Summa { get; set; }
    public string? Error { get; set; }
    public Form F { get; set; } = new();

    public class Form
    {
        public int id_zav { get; set; }
        public int? document_id { get; set; }
        public DateOnly? date { get; set; }
        public int? from_schet_id { get; set; }
        public int? from_organ_id { get; set; }
        public int? to_schet_id { get; set; }
        public int? to_organ_id { get; set; }
        public int? valyuta_id { get; set; }
        public decimal summa { get; set; }
        public string? comment { get; set; }
        public int? statya_id { get; set; }
        public int prioritet { get; set; } = 1;
    }

    async Task LoadAsync()
    {
        Docs = await Db.FinDocTypes.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Accounts = (await Db.FinAccounts.AsNoTracking().ToListAsync()).OrderBy(x => FinRefs.Short(x.Name)).ToList(); // как на оригинале: по названию
        Orgs = await Db.FinOrgs.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.Name).ToListAsync();
        Currencies = await Db.Currencies.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Articles = await Db.FinArticles.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
    }

    /// Шаблоны оригинала fin_new.php?template=N: (документ, откуда-счёт, откуда-орг., куда-счёт, куда-орг., валюта, статья)
    public static readonly (int N, string Title, int Doc, int From, int? FromOrg, int To, int? ToOrg, int Cur, int? Art)[] Templates =
    {
        (1, "Расчет с поставщиком", 4, 2001, 1, 6003, null, 1, 23),
        (2, "Зарплата", 20, 2001, 1, 6010, null, 1, 11),
        (3, "Личный счет", 23, 2001, 1, 7001, null, 1, 39),
        (4, "Расход", 26, 2001, 1, 9010, 1, 1, null),
        (5, "Приход ОС", 11, 6020, 2147483647, 2001, 1, 1, 12),
        (6, "Инкассация", 10, 2001, 1, 2021, null, 1, 32),
    };

    public async Task<IActionResult> OnGetAsync(int? id_zav, decimal? summa_zay, int? template)
    {
        if (!FinRefs.CanCreate(U)) return Denied();
        await LoadAsync();
        if (Templates.FirstOrDefault(x => x.N == template) is { N: > 0 } tp)
        {
            F.document_id = tp.Doc; F.from_schet_id = tp.From; F.from_organ_id = tp.FromOrg;
            F.to_schet_id = tp.To; F.to_organ_id = tp.ToOrg; F.valyuta_id = tp.Cur; F.statya_id = tp.Art;
        }
        if (id_zav is int z && z > 0)
        {
            Zay = await Db.FinRequests.AsNoTracking().Include(x => x.Author).FirstOrDefaultAsync(x => x.Id == z);
            F.id_zav = z;
            F.summa = summa_zay ?? Zay?.Amount ?? 0;
            F.comment = Zay?.Text;
        }
        F.date = Clock.Today;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromForm] Form f)
    {
        if (!FinRefs.CanCreate(U)) return Denied();
        F = f;
        if (f.document_id == null || f.valyuta_id == null || f.summa <= 0 || (f.from_schet_id == null && f.to_schet_id == null))
        {
            Error = U.T("Hujjat, valyuta, summa va hisob to'ldirilishi kerak");
            await LoadAsync();
            if (f.id_zav > 0) Zay = await Db.FinRequests.AsNoTracking().Include(x => x.Author).FirstOrDefaultAsync(x => x.Id == f.id_zav);
            return Page();
        }
        var o = new FinOrder
        {
            DocTypeId = f.document_id.Value,
            Date = f.date ?? Clock.Today,
            FromAccountId = f.from_schet_id, FromOrgId = f.from_organ_id,
            ToAccountId = f.to_schet_id, ToOrgId = f.to_organ_id,
            CurrencyId = f.valyuta_id.Value,
            Amount = f.summa,
            Comment = string.IsNullOrWhiteSpace(f.comment) ? null : f.comment.Trim(),
            ArticleId = f.statya_id,
            Priority = f.prioritet is >= 1 and <= 3 ? f.prioritet : 1,
            AuthorId = Me.Id,
            CreatedAt = Clock.Now,
            RequestId = f.id_zav > 0 ? f.id_zav : null
        };
        Db.FinOrders.Add(o);
        await Db.SaveChangesAsync();
        if (f.id_zav > 0 && await Db.FinRequests.FindAsync(f.id_zav) is { } r)
        {
            r.OrderId = o.Id;
            await Db.SaveChangesAsync();
            return Redirect("/fin_zayavka.php");
        }
        return Redirect($"/fin.php?filtr_date1={o.Date:yyyy-MM-dd}&filtr_date2={o.Date:yyyy-MM-dd}");
    }
}
