using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Shafran.Web.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<DoskaTask> Tasks => Set<DoskaTask>();
    public DbSet<TaskMessage> TaskMessages => Set<TaskMessage>();
    public DbSet<TaskFile> TaskFiles => Set<TaskFile>();
    public DbSet<Zayavka> Zayavkas => Set<Zayavka>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<FinOrder> FinOrders => Set<FinOrder>();
    public DbSet<FinRequest> FinRequests => Set<FinRequest>();
    public DbSet<ImportLog> ImportLogs => Set<ImportLog>();
    public DbSet<ImpGood> ImpGoods => Set<ImpGood>();
    public DbSet<ImpOrg> ImpOrgs => Set<ImpOrg>();
    public DbSet<ImpProducer> ImpProducers => Set<ImpProducer>();
    public DbSet<ImpBalance> ImpBalances => Set<ImpBalance>();
    public DbSet<ImpMove> ImpMoves => Set<ImpMove>();
    public DbSet<ImpDebt> ImpDebts => Set<ImpDebt>();
    public DbSet<ClientAccess> ClientAccess => Set<ClientAccess>();
    public DbSet<StaffLog> StaffLogs => Set<StaffLog>();
    public DbSet<Violation> Violations => Set<Violation>();
    public DbSet<InboundRequest> InboundRequests => Set<InboundRequest>();
    public DbSet<AppMeta> Meta => Set<AppMeta>();
    public DbSet<FinDocType> FinDocTypes => Set<FinDocType>();
    public DbSet<FinAccount> FinAccounts => Set<FinAccount>();
    public DbSet<FinArticle> FinArticles => Set<FinArticle>();
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<FinOrg> FinOrgs => Set<FinOrg>();
    public DbSet<SubReport> SubReports => Set<SubReport>();
    public DbSet<CashPlace> CashPlaces => Set<CashPlace>();
    public DbSet<SurplusRow> SurplusRows => Set<SurplusRow>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Staff>().HasIndex(x => x.Login).IsUnique();
        b.Entity<Staff>().Property(x => x.Rating).HasPrecision(10, 2);
        b.Entity<Staff>().Property(x => x.Salary).HasPrecision(18, 2);

        b.Entity<DoskaTask>().HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<DoskaTask>().HasOne(x => x.Performer).WithMany().HasForeignKey(x => x.PerformerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<DoskaTask>().HasOne(x => x.Auditor).WithMany().HasForeignKey(x => x.AuditorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<DoskaTask>().HasOne(x => x.Requester).WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<DoskaTask>().HasMany(x => x.Messages).WithOne().HasForeignKey(x => x.TaskId);
        b.Entity<DoskaTask>().HasMany(x => x.Files).WithOne().HasForeignKey(x => x.TaskId);
        b.Entity<DoskaTask>().HasIndex(x => x.PerformerId);
        b.Entity<DoskaTask>().HasIndex(x => x.AuthorId);
        b.Entity<DoskaTask>().HasIndex(x => x.ClosedAt);

        b.Entity<Violation>().HasOne(x => x.Violator).WithMany().HasForeignKey(x => x.ViolatorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Violation>().HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Violation>().Property(x => x.Fine).HasPrecision(18, 2);

        b.Entity<InboundRequest>().HasIndex(x => x.ReceivedAt);
        b.Entity<FinOrder>().Property(x => x.Amount).HasPrecision(18, 2);
        b.Entity<FinOrder>().HasOne(x => x.FromAccount).WithMany().HasForeignKey(x => x.FromAccountId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<FinOrder>().HasOne(x => x.ToAccount).WithMany().HasForeignKey(x => x.ToAccountId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<FinOrder>().HasOne(x => x.FromOrg).WithMany().HasForeignKey(x => x.FromOrgId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<FinOrder>().HasOne(x => x.ToOrg).WithMany().HasForeignKey(x => x.ToOrgId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<FinOrder>().HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<FinOrder>().HasOne(x => x.Auditor).WithMany().HasForeignKey(x => x.AuditorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<FinOrder>().HasOne(x => x.Cashier).WithMany().HasForeignKey(x => x.CashierId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<FinOrder>().HasIndex(x => x.Date);
        b.Entity<SubReport>().Property(x => x.Amount).HasPrecision(18, 2);
        b.Entity<CashPlace>().Property(x => x.Amount).HasPrecision(18, 2);
        b.Entity<StaffLog>().HasIndex(x => new { x.StaffId, x.Time });
        b.Entity<FinRequest>().Property(x => x.Amount).HasPrecision(18, 2);

        b.Entity<ImpGood>().HasIndex(x => x.Code);
        b.Entity<ImpOrg>().HasIndex(x => x.Code);
        b.Entity<ImpProducer>().HasIndex(x => x.Code);
        b.Entity<ImpBalance>().HasIndex(x => new { x.BranchCode, x.GoodCode });
        b.Entity<ImpMove>().HasIndex(x => new { x.Kind, x.Date });
        b.Entity<ImpMove>().HasIndex(x => new { x.Kind, x.BranchCode });
        foreach (var t in new[] { typeof(ImpGood), typeof(ImpOrg), typeof(ImpProducer), typeof(ImpBalance), typeof(ImpMove), typeof(ImpDebt) })
            b.Entity(t).Property("Raw").HasColumnType("jsonb");
        foreach (var e in b.Model.GetEntityTypes())
            foreach (var p in e.GetProperties().Where(p => p.ClrType == typeof(decimal) && p.GetPrecision() == null))
                p.SetPrecision(18); // остальным decimal: numeric(18,4)
        foreach (var e in b.Model.GetEntityTypes())
            foreach (var p in e.GetProperties().Where(p => p.ClrType == typeof(decimal) && p.GetScale() == null))
                p.SetScale(4);
    }
}

public static class Seed
{
    /// Предупреждение в лог: у руководителей (уровень 1–4) стандартный или простой пароль. Запускается в фоне после старта.
    public static async Task WarnWeakPasswordsAsync(AppDb db, ILogger log)
    {
        var hasher = new PasswordHasher<Staff>();
        foreach (var s in await db.Staff.AsNoTracking().Where(x => x.IsActive && x.PasswordHash != "" && (int)x.Access <= 4).ToListAsync())
            foreach (var weak in new[] { "admin123", "123456", "12345678", s.Login })
                if (!string.IsNullOrEmpty(weak) && hasher.VerifyHashedPassword(s, s.PasswordHash, weak) != PasswordVerificationResult.Failed)
                {
                    log.LogCritical("БЕЗОПАСНОСТЬ: у пользователя {Login} (id={Id}) простой пароль — смените его в staff_info.php", s.Login, s.Id);
                    break;
                }
    }

    /// Версия схемы. Меняется при несовместимых изменениях модели → тестовая БД пересоздаётся.
    public const string SchemaVersion = "2";

    /// Старая схема (без AppMeta или с другой версией) удаляется целиком и создаётся заново.
    static async Task EnsureSchemaAsync(AppDb db, ILogger log)
    {
        var conn = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        try
        {
            async Task<object?> Scalar(string sql)
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = sql;
                return await cmd.ExecuteScalarAsync();
            }
            var anyTables = Convert.ToInt64(await Scalar("SELECT count(*) FROM information_schema.tables WHERE table_schema='public'")) > 0;
            var hasMeta = Convert.ToInt64(await Scalar("SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_name='Meta'")) > 0;
            string? ver = hasMeta ? (await Scalar("SELECT \"Value\" FROM \"Meta\" WHERE \"Key\"='schema'"))?.ToString() : null;
            if (anyTables && ver != SchemaVersion)
            {
                log.LogWarning("Схема БД версии {Old} устарела (нужна {New}) — база пересоздаётся, данные удаляются", ver ?? "1", SchemaVersion);
                await db.Database.ExecuteSqlRawAsync("DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
            }
        }
        finally { await db.Database.CloseConnectionAsync(); }

        await db.Database.EnsureCreatedAsync();
        // Новые необязательные колонки — добавляем к существующей базе без пересоздания (перенесённые данные сохраняются)
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE \"Tasks\" ADD COLUMN IF NOT EXISTS \"AuthorConfirmedAt\" timestamp without time zone NULL;" +
            "ALTER TABLE \"Tasks\" ADD COLUMN IF NOT EXISTS \"AcceptedAt\" timestamp without time zone NULL;" +
            "ALTER TABLE \"Announcements\" ADD COLUMN IF NOT EXISTS \"TextRu\" text NULL;" +
            "ALTER TABLE \"Announcements\" ADD COLUMN IF NOT EXISTS \"TextUz\" text NULL;" +
            "ALTER TABLE \"CashPlaces\" ADD COLUMN IF NOT EXISTS \"Code\" character varying(30) NULL;" +
            "ALTER TABLE \"CashPlaces\" ADD COLUMN IF NOT EXISTS \"UpdatedById\" integer NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"ViolatorOkAt\" timestamp without time zone NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"HeadId\" integer NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"HeadOkById\" integer NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"HeadOkAt\" timestamp without time zone NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"CuratorId\" integer NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"CuratorOkAt\" timestamp without time zone NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"AdminId\" integer NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"AdminOkAt\" timestamp without time zone NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"Explanation\" text NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"Conclusion\" text NULL;" +
            "ALTER TABLE \"Violations\" ADD COLUMN IF NOT EXISTS \"Fine\" numeric(18,2) NOT NULL DEFAULT 0;" +
            "ALTER TABLE \"StaffLogs\" ADD COLUMN IF NOT EXISTS \"PhotoPath\" character varying(200) NULL;" +
            "ALTER TABLE \"StaffLogs\" ADD COLUMN IF NOT EXISTS \"PhotoHash\" character varying(64) NULL;" +
            "ALTER TABLE \"StaffLogs\" ADD COLUMN IF NOT EXISTS \"DeviceId\" character varying(64) NULL;" +
            "ALTER TABLE \"StaffLogs\" ADD COLUMN IF NOT EXISTS \"Flags\" character varying(300) NULL;" +
            "CREATE INDEX IF NOT EXISTS \"IX_StaffLogs_PhotoHash\" ON \"StaffLogs\" (\"PhotoHash\");" +
            "CREATE INDEX IF NOT EXISTS \"IX_StaffLogs_DeviceId\" ON \"StaffLogs\" (\"DeviceId\");");
        // Разовая правка: раньше мигратор записывал Podotchet наоборот («Расход» как Qaytarish). Меняем тип у перенесённых записей
        // (у них CreatedAt = дата операции 00:00); записи, созданные на нашем сайте (CreatedAt = время создания), не трогаем.
        if (!await db.Meta.AnyAsync(x => x.Key == "fix_subreport_types"))
        {
            var n = await db.Database.ExecuteSqlRawAsync(
                "UPDATE \"SubReports\" SET \"Type\" = 3 - \"Type\" WHERE \"Type\" IN (1, 2) AND \"CreatedAt\" = \"Date\"::timestamp");
            db.Meta.Add(new AppMeta { Key = "fix_subreport_types", Value = n.ToString() });
            await db.SaveChangesAsync();
            log.LogWarning("Podotchet: у {N} перенесённых записей исправлен тип (Расход = Berish)", n);
        }
        if (!await db.Meta.AnyAsync(x => x.Key == "schema"))
        {
            db.Meta.Add(new AppMeta { Key = "schema", Value = SchemaVersion });
            await db.SaveChangesAsync();
        }
    }

    // Справочники перенесены с оригинала (filials.php, fin_new.php) с теми же ID.
    // Code = ORG.I этой аптеки в выгрузках FOM.
    static readonly (int Id, string Name, string? Code, double Lat, double Lng, string? Phone, string? Cat, string? Start, string? End)[] Branches =
    {
        (0, "Офис", null, 41.341357, 69.255317, null, null, "09:00", "18:00"),
        (1, "1-YUNUS OBOD 7", "25", 41.36813, 69.269462, "998630005", "Г", "08:00", "23:59"),
        (3, "BERUNIY-12", "18", 41.342463, 69.205272, "998220005", "А", "08:00", "01:00"),
        (4, "FAROBIY 31", "9", 41.348909, 69.177087, "997885070", "В", "08:00", "23:59"),
        (5, "GASTRANOM", "19", 41.358569, 69.193502, "999704555", "Г", "08:00", "23:00"),
        (6, "KELES YOLI", "4", 41.365801, 69.225183, "997974555", "Г", "08:00", "23:59"),
        (7, "LUTFIY", "3", 41.277216, 69.174982, "991767770", "Б", "08:00", "23:59"),
        (8, "QORA-QAMISH 2/1", "5", 41.35556, 69.224411, "998024555", "В", "08:00", "23:59"),
        (9, "QORA-QAMISH 2/4", "15", 41.365258, 69.204279, "991424555", "В", "08:00", "23:59"),
        (10, "QUSH BOZOR", "12", 41.363206, 69.21505, "998084555", "Б", "08:00", "01:00"),
        (11, "1 TETRA MED", "8", 41.348523, 69.174373, "774984555", "А+", "08:00", "23:00"),
        (12, "5 FARMANI TASHMI", "2", 41.348315, 69.174155, "951983311", "А", "08:00", "01:00"),
        (13, "6 OYBEK", "16", 41.29485, 69.27338, "773104555", "Б", "08:00", "23:59"),
        (14, "7 MANWELL-INVEST TRADE", "17", 41.282753, 69.223433, "712777273", "В", "08:00", "23:59"),
        (15, "8 SAMARQAND", "20", 39.651382, 66.952327, "951980502", "Б", "08:00", "08:00"),
        (16, "8B FARHOD", "21", 41.279457, 69.187662, "777244555", "В", "08:00", "23:59"),
        (17, "9 KADISHEVA", "23", 41.287273, 69.349904, "996747447", "Г", "08:00", "23:59"),
        (18, "9B YUNUSOBOD (A.Donish)", "24", 41.369558, 69.294148, "881980055", "А", "08:00", "01:00"),
        (19, "КЛИЕНТ", null, 0, 0, null, null, null, null),
        (20, "91 LUTFIY_2", "27", 41.277216, 69.174982, "777294555", "В", "08:00", "23:59"),
        (21, "9 KADISHEVA_2", "28", 41.285599, 69.346, "773114555", "Г", "08:00", "23:59"),
        (22, "9C HIGHTOWN", "29", 41.355645, 69.31125, "950364555", "Г", "08:00", "23:59"),
        (23, "8 SAMARQAND_2", "30", 39.653543, 66.92286, "954224555", "Г", "08:00", "23:59"),
        (24, "9D SHOTA RUSTAVELI", "31", 41.27926, 69.247095, "774074555", "Г", "08:00", "23:59"),
    };

    static readonly string DocTypes = """
        -1.ОСТАТОК НА НАЧАЛО|1.ОБМЕН ВАЛЮТЫ|2.ПРИХОД НА СКЛАД|3.ПЕРЕМЕЩЕНИЕ В АПТЕКУ|4.РАСЧЕТ С ПОСТАВЩИКОМ (НАЛ)|5.РАСЧЕТ С ПОСТАВЩИКОМ (ПЕР)|
        6.РАСЧЕТ С ПОКУПАТЕЛЕМ(КАССА)|7.РАСЧЕТ С ПОКУПАТЕЛЕМ(DUET)|8.РАСЧЕТ С ПОКУПАТЕЛЕМ(ONLINE)|9.РАСЧЕТ С ПОКУПАТЕЛЕМ(VISA)|10.ИНКАССАЦИЯ|
        11.ПРИХОД ОС|12.ПРИХОД СУПЕР ТОВАРА|13.РАСЧЕТ С СУПЕР ПОСТОВЩИКОМ|14.ПОД ОТЧЕТ|15.СПИСАНИЕ ТОВАРА|16.ВОЗВРАТ НА СКЛАД|17.ВОЗВРАТ ПОСТАВЩИКУ|
        18.РОЗНЕЧНАЯ ПРОДАЖА|19.КАПИТАЛ|20.ЗАРПЛАТА ВЫДАЧА|21.ЗАРПЛАТА НАЧИСЛЕНИЕ|22.НАЧАЛЬНЫЕ ОСТАТКИ|23.ЛИЧНЫЙ СЧЕТ|24.ДОСТАВКА ТОВАРА|25.ПРОЧИЙ ДОХОД|
        26.РАСХОД|28.САМОСВАЛ|29.ПОСТУПЛЕНИЕ ИНКАСАЦИИ|30.ОПЛАТА НАЛОГОВ|31.КОММИСИЯ БАНКА|32.АРЕНДА АПТЕКИ|33.ФИН ПОМОЩ|34.ИНКАССАЦИЯ КАМАЗА|
        35.ОПТОВАЯ ТОРГОВЛЯ|36.КУРСОВАЯ РАЗНИЦА|37.ШТРАФЫ|38.ПРЕМИЯ НАЧИСЛЕНИЕ|40.ЕЖЕДНЕВНЫЕ РАСХОДЫ|41.АРЕНДА|42.СДАНО В СЕЙФ|43.ИНВЕНТАРИЗАЦИЯ|
        44.ПОГАШЕНИЕ НЕДОСТАЧИ|45.ДЕБИТОР|46.КРЕДИТОР
        """;

    static readonly string Accounts = """
        2010.DUET|2011.ONLINE|2012.VISA|6004.АРЕНДОДАТЕЛИ|6998.БАНК|6040.ДЕБИТОР|4999.ДЕПОЗИТ|8001.ДОХОД|9013.ИНВЕНТАРИЗАЦИЯ|2021.ИНКАССАЦИЯ|
        1001.КАПИТАЛ|2009.КАССА|6050.КРЕДИТОР|9999.КУРСОВАЯ РАЗНИЦА|7001.ЛИЧНЫЙ СЧЕТ|6999.НАЛОГИ|9011.НЕ ПРЕДУСМОТРЕННЫЙ РАСХОД|
        8999.НЕ РАСПРЕДЕЛЕННЫЙ ДОХОД|0.ОБМЕН ВАЛЮТ|3001.ОС|6030.ПОДОТЧЕТ|6001.ПОКУПАТЕЛИ|6003.ПОСТАВЩИКИ|9010.ПРЕДУСМОТРЕННЫЙ РАСХОД|6020.ПРОЧИИ|
        8002.ПРОЧИЙ ДОХОД|2001.СЕЙФ|6010.СОТРУДНИКИ|9012.СПИСАНИЕ|6002.СУПЕР ПОСТАВЩИКИ|2020.СЧЕТ В БАНКЕ|4001.ТОВАР|4002.ТОВАР ФИРМ|
        7000.УЧЕРИДИТЕЛИ|6997.ФИН ПОМОЩЬ|6005.ФОНД ЗП|8998.ШТРАФЫ
        """;

    static readonly string Articles = """
        1.СТРОИТЕЛЬСТВО|2.БЕНЗИН|3.КОМУНАЛЬНЫЕ|4.АРЕНДА|5.ИНТЕРНЕТ|6.ОТКАТ|7.ОРГТЕХНИКА|8.СКИДКИ|9.ДОСТАВКА ТОВАРА|10.ПИТАНИЕ (бозорлик,нон,катик)|
        11.ЗАРПЛАТА|12.ПОДАРКИ|13.РЕКЛАМА|14.ОФИСНЫЕ РАСХОДЫ|15.ДИПЛОМ|16.ПЕНИ|17.ПОСТУПЛЕНИЕ CLICK|18.СПИСАНИЕ ТОВАРА|19.КОМИССИЯ БАНКА|
        20.АРЕНДА ТЕРМИНАЛА|21.НАЛОГИ СОТРУДНИКОВ|22.ПОСТУПЛЕНИЕ ИНКАССАЦИИ|23.РАСЧЕТ ЗА ТОВАР|24.НАЛОГИ ПРОЧИЕ|25.ФИНАНСОВАЯ ПОМОЩ|
        26.ВОЗВРАТ ФИНАНСОВОЙ ПОМОЩИ|27.АРЕНДА ПОЛОЧЕК|28.КУРСОВАЯ РАЗНИЦА|29.ИНКАССАЦИЯ DUET|30.ИНКАССАЦИЯ OnLine|31.ИНКАССАЦИЯ Visa|
        32.ИНКАССАЦИЯ Кассы|33.НАЛОГ С ПРОДАЖ|34.СДАНО В СЕЙФ|35.УСТАВНОЙ ФОНД|36.ЛИЦЕНЗИЯ|37.ПОД ОТЧЕТ|38.СПРАВОЧНАЯ АПТЕК|39.ЛИЧНЫЙ СЧЕТ|
        40.ОХРАНА|41.ДОКТОР %|42.ПОГАШЕНИЕ КРЕДИТА|43.СТРАХОВАНИЕ|44.ПИТАНИЕ (завтрак)|45.ПИТАНИЕ (доп.,обед,ужин)|46.ДЕБИТОР|47.КРЕДИТОР|
        48.ПРЕМИЯ|49.РЕМОНТ|50.name
        """;

    /// "12.NAME|13.NAME" → (12, "12.NAME") — в оригинале номер — часть названия
    static IEnumerable<(int Id, string Name)> Parse(string list) =>
        list.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => (int.Parse(x[..x.IndexOf('.')], System.Globalization.CultureInfo.InvariantCulture), x));

    static TimeOnly? T(string? s) => s == null ? null : TimeOnly.ParseExact(s, "HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public static async Task RunAsync(AppDb db, IConfiguration cfg, ILogger log)
    {
        await EnsureSchemaAsync(db, log);

        if (!await db.Branches.AnyAsync())
            db.Branches.AddRange(Branches.Select(b => new Branch
            {
                Id = b.Id, Name = b.Name, Code = b.Code, IsOffice = b.Id == 0,
                Lat = b.Lat == 0 ? null : b.Lat, Lng = b.Lng == 0 ? null : b.Lng,
                Phone = b.Phone, Category = b.Cat, WorkStart = T(b.Start), WorkEnd = T(b.End)
            }));
        if (!await db.FinDocTypes.AnyAsync())
            db.FinDocTypes.AddRange(Parse(DocTypes).Select(x => new FinDocType { Id = x.Id, Name = x.Name }));
        if (!await db.FinAccounts.AnyAsync())
            db.FinAccounts.AddRange(Parse(Accounts).Select(x => new FinAccount { Id = x.Id, Name = x.Name }));
        if (!await db.FinArticles.AnyAsync())
            db.FinArticles.AddRange(Parse(Articles).Select(x => new FinArticle { Id = x.Id, Name = x.Name }));
        if (!await db.Currencies.AnyAsync())
            db.Currencies.AddRange(new Currency { Id = 1, Name = "СУМ" }, new Currency { Id = 2, Name = "БН" }, new Currency { Id = 3, Name = "УЕ" });
        await db.SaveChangesAsync();

        if (!await db.Staff.AnyAsync())
        {
            // Id 0 не пересекается с ID пользователей оригинала (переносятся импортом users.php)
            var admin = new Staff
            {
                Id = 0,
                FullName = "Administrator",
                Login = cfg["Admin:Login"] ?? "admin",
                Access = AccessLevel.Direktor,
                Position = "Admin",
                Status = "Rasmiy",
                BranchId = 0,
                Extra = 66
            };
            admin.PasswordHash = new PasswordHasher<Staff>().HashPassword(admin, cfg["Admin:Password"] ?? "admin123");
            db.Staff.Add(admin);
            await db.SaveChangesAsync();
        }

        // 495 VITAMINFINAL — служебная учётная запись оригинала (филиал КЛИЕНТ, уровень 99, без пароля):
        // в users.php её нет, но она есть в списках сотрудников (фильтры, исполнители). Добавляем, если её не перенесли.
        if (await db.Staff.AnyAsync(x => x.Id != 0) && !await db.Staff.AnyAsync(x => x.Id == 495)
            && await db.Branches.AnyAsync(x => x.Id == 19))
        {
            db.Staff.Add(new Staff { Id = 495, FullName = "VITAMINFINAL", Login = "vitaminfinal", BranchId = 19, Access = (AccessLevel)99 });
            await db.SaveChangesAsync();
        }
        // «СКЛАД» создавался нашей загрузкой ORG.XML как филиал — у оригинала такого филиала нет (СКЛАД — организация в ORG)
        await db.Database.ExecuteSqlRawAsync("UPDATE \"Branches\" SET \"IsActive\" = false WHERE \"Name\" = 'СКЛАД' AND \"Id\" > 24");

        foreach (var scope in new[] { "doska", "client" })
            if (!await db.Announcements.AnyAsync(x => x.Scope == scope))
                db.Announcements.Add(new Announcement { Scope = scope, Text = "", UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }
}
