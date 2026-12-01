using System.ComponentModel.DataAnnotations;

namespace Shafran.Web.Data;

/// Kirish darajasi как в оригинале: чем МЕНЬШЕ число, тем больше прав.
/// 1 учредитель · 2 директор / IT (админ) · 3 офис (менеджер) · 4 заведующий · 5 помощник · 6 фармацевт
public enum AccessLevel { Uchreditel = 1, Direktor = 2, Ofis = 3, Zaveduyushiy = 4, Pomoshnik = 5, Farmatsevt = 6, Mijoz = 7 }

/// Kategoriya vazifa: 1 = Ofis, 2 = Dorixona
public enum TaskCategory { Ofis = 1, Dorixona = 2 }

/// Служебная таблица: версия схемы БД
public class AppMeta
{
    [Key, MaxLength(50)] public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// Filial (filials.php). Id = ID филиала в оригинале (0 = Офис).
public class Branch
{
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Id { get; set; }
    [MaxLength(200)] public string Name { get; set; } = "";
    /// Код аптеки в выгрузках FOM (ORG.I), напр. 24 = 9B "YUNUSOBOD"
    [MaxLength(50)] public string? Code { get; set; }
    public bool IsOffice { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    [MaxLength(30)] public string? Phone { get; set; }
    /// Toifa: А+, А, Б, В, Г
    [MaxLength(10)] public string? Category { get; set; }
    public TimeOnly? WorkStart { get; set; }
    public TimeOnly? WorkEnd { get; set; }
    public bool IsActive { get; set; } = true;

    public string WorkMode => WorkStart == null ? "" : $"{WorkStart:HH\\:mm} - {WorkEnd:HH\\:mm}";
}

/// Foydalanuvchi (users.php). Id = ID в оригинале = U в SALE.XML
public class Staff
{
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Id { get; set; }
    [MaxLength(200)] public string FullName { get; set; } = "";
    [MaxLength(100)] public string Login { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    /// Locatsiya — филиал
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    [MaxLength(100)] public string? Position { get; set; }      // Lavozim
    [MaxLength(30)] public string? Status { get; set; }         // Rasmiy / Norasmiy
    public TimeOnly? WorkStart { get; set; }                    // Ish rejimi
    public TimeOnly? WorkEnd { get; set; }
    public decimal Rating { get; set; }
    public decimal Salary { get; set; }
    [MaxLength(50)] public string? Phone { get; set; }
    public AccessLevel Access { get; set; } = AccessLevel.Farmatsevt;
    /// Faol: актив. / уволен
    public bool IsActive { get; set; } = true;
    public DateOnly? BirthDate { get; set; }
    [MaxLength(5)] public string? Gender { get; set; }          // М / Ж
    [MaxLength(30)] public string? TelegramId { get; set; }
    [MaxLength(30)] public string? NailId { get; set; }
    /// Extra — особые права (66 = загрузка продаж и т.п.)
    public int Extra { get; set; }
    /// Код сотрудника в выгрузках, если отличается от Id
    [MaxLength(50)] public string? Code { get; set; }

    public string WorkMode => WorkStart == null ? "-" : $"{WorkStart:HH\\:mm} - {WorkEnd:HH\\:mm}";
}

public class DoskaTask
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public int PerformerId { get; set; }
    public Staff? Performer { get; set; }
    public int AuditorId { get; set; }
    public Staff? Auditor { get; set; }
    /// Кто подал заявку (murojaat), показывается внизу карточки
    public int? RequesterId { get; set; }
    public Staff? Requester { get; set; }
    public DateOnly Deadline { get; set; }
    public DateTime CreatedAt { get; set; }
    /// Ustuvorlik: 1 красный, 2 жёлтый, 3 синий
    public int Priority { get; set; } = 2;
    public TaskCategory Category { get; set; } = TaskCategory.Ofis;
    public int? ZayavkaId { get; set; }
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    /// Uqidim — исполнитель прочитал
    public DateTime? ReadAt { get; set; }
    /// Ijrochi tomonidan yakunlangan — исполнитель выполнил
    public DateTime? DoneAt { get; set; }
    /// Аудитор подтвердил (check.png «TASDIQLANDI» после «Auditor:»)
    public DateTime? AuditedAt { get; set; }
    /// Автор подтвердил (check.png «TASDIQLANDI» после «Muallif:»)
    public DateTime? AuthorConfirmedAt { get; set; }
    /// Заявитель (заведующий) принял работу (check_zav.png «Qabul qildim»)
    public DateTime? AcceptedAt { get; set; }
    /// Bajarildi — закрыта (Yakunlangan)
    public DateTime? ClosedAt { get; set; }
    /// O'chirish — удалена
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
    public List<TaskMessage> Messages { get; set; } = new();
    public List<TaskFile> Files { get; set; } = new();
}

public class TaskMessage
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class TaskFile
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    [MaxLength(255)] public string FileName { get; set; } = "";
    [MaxLength(255)] public string StoredName { get; set; } = "";
    public int UploadedById { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// Murojaat — заявка из аптеки. Status: 0 yangi, 1 rad etildi (как ?status=1 в оригинале), 2 tasdiqlandi (создана задача)
public class Zayavka
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int Status { get; set; }
    public int? TaskId { get; set; }
    public int? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
}

public class Project
{
    public int Id { get; set; }
    [MaxLength(300)] public string Name { get; set; } = "";
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public DateTime CreatedAt { get; set; }
    /// Закрыт (автор или уровень ≤ 2)
    public DateTime? ClosedAt { get; set; }
}

/// E'lon — бегущая строка (scope: "doska" или "client")
public class Announcement
{
    public int Id { get; set; }
    [MaxLength(20)] public string Scope { get; set; } = "doska";
    /// Matn UZB (латиница) — основной текст
    public string Text { get; set; } = "";
    /// Текст RUS / Матн УЗБ (кириллица) — как три поля line_edit.php оригинала
    public string? TextRu { get; set; }
    public string? TextUz { get; set; }
    /// Текст для языка интерфейса: 1 Рус, 2 Ўзб, 3 O'zb (пустой — латиница)
    public string For(int lang) => (lang == 1 ? TextRu : lang == 2 ? TextUz : null) is { Length: > 0 } t && t.Trim().Length > 0 ? t : Text;
    public DateTime UpdatedAt { get; set; }
}

// ================= МОЛИЯ (финансы) =================

/// Документ (тип операции): 4.РАСЧЕТ С ПОСТАВЩИКОМ (НАЛ), 20.ЗАРПЛАТА ВЫДАЧА …
public class FinDocType
{
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Id { get; set; }
    [MaxLength(200)] public string Name { get; set; } = "";
}

/// Счёт: 2001.СЕЙФ, 6003.ПОСТАВЩИКИ …
public class FinAccount
{
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Id { get; set; }
    [MaxLength(200)] public string Name { get; set; } = "";
}

/// Статья: 23.РАСЧЕТ ЗА ТОВАР, 11.ЗАРПЛАТА …
public class FinArticle
{
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Id { get; set; }
    [MaxLength(200)] public string Name { get; set; } = "";
}

/// Валюта: 1 СУМ, 2 БН, 3 УЕ
public class Currency
{
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Id { get; set; }
    [MaxLength(20)] public string Name { get; set; } = "";
}

/// Tashkilot (fin_org.php). Id совпадает с ORG.I из FOM (1 = СКЛАД, 2…31 аптеки, поставщики…)
public class FinOrg
{
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Id { get; set; }
    [MaxLength(300)] public string Name { get; set; } = "";
    public bool IsDeleted { get; set; }
}

/// Order (fin.php / fin_new.php) — проводка: откуда (счёт+организация) → куда (счёт+организация)
public class FinOrder
{
    public int Id { get; set; }
    public int DocTypeId { get; set; }
    public FinDocType? DocType { get; set; }
    public DateOnly Date { get; set; }
    public int? FromAccountId { get; set; }
    public FinAccount? FromAccount { get; set; }
    public int? FromOrgId { get; set; }
    public FinOrg? FromOrg { get; set; }
    public int? ToAccountId { get; set; }
    public FinAccount? ToAccount { get; set; }
    public int? ToOrgId { get; set; }
    public FinOrg? ToOrg { get; set; }
    public int CurrencyId { get; set; } = 1;
    public Currency? Currency { get; set; }
    public decimal Amount { get; set; }
    public string? Comment { get; set; }
    public int? ArticleId { get; set; }
    public FinArticle? Article { get; set; }
    /// 1, 2, 3 — заказы с приоритетом 3 может утверждать фин. директор
    public int Priority { get; set; } = 1;
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public DateTime CreatedAt { get; set; }
    /// Tasdiqlayman — подтвердил аудитор
    public int? AuditorId { get; set; }
    public Staff? Auditor { get; set; }
    public DateTime? AuditedAt { get; set; }
    /// Кассир выдал / принял деньги
    public int? CashierId { get; set; }
    public Staff? Cashier { get; set; }
    public DateTime? CashedAt { get; set; }
    /// Заявка, из которой создан ордер
    public int? RequestId { get; set; }
    public DateTime? DeletedAt { get; set; }
}

/// Moliya murojaati — заявка на деньги. Status: 0 yangi, 1 tasdiqlandi, 2 rad etildi
public class FinRequest
{
    public int Id { get; set; }
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public string Text { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly Deadline { get; set; }
    public DateTime CreatedAt { get; set; }
    public int Status { get; set; }
    public int? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    /// Ордер, созданный по заявке («ордер № …»)
    public int? OrderId { get; set; }
}

/// Podotchet (subreport.php): выдача (1 Berish) и возврат (2 Qaytarish) подотчётных денег
public class SubReport
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public int Type { get; set; } = 1;
    public int OrgId { get; set; }
    public FinOrg? Org { get; set; }
    public decimal Amount { get; set; }
    public string? Comment { get; set; }
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// «Прочие» в итоговом чеке: наличные по местам (Сейф, Самарканд, Кадышева …), обновляются в fin_cash_updater.php
/// «Прочие» (fin_cash_updater.php): наличные вне сейфа. Code — имя поля формы оригинала (samar1…4, podotchet, plastik, kass_depoz)
public class CashPlace
{
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public int Sort { get; set; }
    public DateTime UpdatedAt { get; set; }
    [MaxLength(30)] public string? Code { get; set; }
    public int? UpdatedById { get; set; }
}

public class ImportLog
{
    public int Id { get; set; }
    [MaxLength(50)] public string FileType { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int Rows { get; set; }
    public int? UploadedById { get; set; }
    public string? Error { get; set; }
}

// ---------- Данные из XML учётной программы (FOM) ----------

public class ImpGood
{
    public long Id { get; set; }
    [MaxLength(100)] public string Code { get; set; } = "";
    [MaxLength(500)] public string Name { get; set; } = "";
    [MaxLength(100)] public string? ProducerCode { get; set; }
    [MaxLength(100)] public string? Type { get; set; }
    public string? Raw { get; set; }
}

public class ImpOrg
{
    public long Id { get; set; }
    [MaxLength(100)] public string Code { get; set; } = "";
    [MaxLength(500)] public string Name { get; set; } = "";
    public string? Raw { get; set; }
}

public class ImpProducer
{
    public long Id { get; set; }
    [MaxLength(100)] public string Code { get; set; } = "";
    [MaxLength(500)] public string Name { get; set; } = "";
    public string? Raw { get; set; }
}

public class ImpBalance
{
    public long Id { get; set; }
    [MaxLength(100)] public string BranchCode { get; set; } = "";
    [MaxLength(100)] public string GoodCode { get; set; } = "";
    /// Поставщик партии (ORG)
    [MaxLength(100)] public string? OrgCode { get; set; }
    public decimal Qty { get; set; }
    public decimal CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    public DateOnly? Expiry { get; set; }
    public string? Raw { get; set; }
}

/// Общая структура движения: PRIHOD / RASHOD / SALE
public class ImpMove
{
    public long Id { get; set; }
    [MaxLength(20)] public string Kind { get; set; } = "";
    public DateTime Date { get; set; }
    [MaxLength(100)] public string BranchCode { get; set; } = "";
    [MaxLength(100)] public string GoodCode { get; set; } = "";
    [MaxLength(100)] public string? OrgCode { get; set; }
    [MaxLength(100)] public string? StaffCode { get; set; }
    [MaxLength(100)] public string? DocNo { get; set; }
    public decimal Qty { get; set; }
    public decimal Sum { get; set; }
    public decimal CostSum { get; set; }
    public string? Raw { get; set; }
}

public class ImpDebt
{
    public long Id { get; set; }
    [MaxLength(500)] public string OrgName { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly? Date { get; set; }
    public string? Raw { get; set; }
}

/// Ruxsat — доступ к разделу Mijoz.
/// Type: "producer" (Code = код производителя), "supplier" (Code = код поставщика), "upload" (право загружать XML)
public class ClientAccess
{
    public int Id { get; set; }
    public int StaffId { get; set; }
    public Staff? Staff { get; set; }
    [MaxLength(30)] public string Type { get; set; } = "producer";
    [MaxLength(100)] public string? Code { get; set; }
}

/// Davomat jurnali: отметка через сайт с геолокацией
public class StaffLog
{
    public long Id { get; set; }
    public int StaffId { get; set; }
    public Staff? Staff { get; set; }
    /// 1 keldi, 2 ketdi
    public int Action { get; set; }
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public DateTime Time { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    /// Точность геолокации, м
    public double? Accuracy { get; set; }
    /// Расстояние до филиала, м
    public double? Distance { get; set; }
    [MaxLength(64)] public string? Ip { get; set; }
    [MaxLength(300)] public string? UserAgent { get; set; }
    /// Селфи при отметке: путь в uploads/selfie (null — без фото или уже удалено по сроку)
    [MaxLength(200)] public string? PhotoPath { get; set; }
    /// SHA-256 фото — повторно присланное то же фото отклоняется
    [MaxLength(64)] public string? PhotoHash { get; set; }
    /// Метка устройства (cookie shafran.dev)
    [MaxLength(64)] public string? DeviceId { get; set; }
    /// Подозрения через «; » (новый телефон, чужой телефон, у края радиуса…)
    [MaxLength(300)] public string? Flags { get; set; }
}

/// Qoidabuzarlik — нарушение
public class Violation
{
    public int Id { get; set; }
    public int ViolatorId { get; set; }
    public Staff? Violator { get; set; }
    public DateOnly Date { get; set; }
    public string Text { get; set; } = "";
    public int AuthorId { get; set; }
    public Staff? Author { get; set; }
    public DateTime CreatedAt { get; set; }
    // как в карточке оригинала (viola.php): участники и их подтверждения (check.png), пояснение, вывод, штраф
    public DateTime? ViolatorOkAt { get; set; }        // Qoida buzarchi ✓
    public int? HeadId { get; set; }                   // Zaveduyushiy (заведующий филиала нарушителя)
    public int? HeadOkById { get; set; }               // кто подтвердил за заведующего
    public DateTime? HeadOkAt { get; set; }
    public int? CuratorId { get; set; }                // Kurator
    public DateTime? CuratorOkAt { get; set; }
    public int? AdminId { get; set; }                  // Administratsiya
    public DateTime? AdminOkAt { get; set; }
    public string? Explanation { get; set; }           // Tushuntirish
    public string? Conclusion { get; set; }            // Xulosa
    public decimal Fine { get; set; }                  // Jarima
}

/// Ortiqcha / muhimliklar (izlish.php) — строки загруженного CSV излишков/потребностей
public class SurplusRow
{
    public long Id { get; set; }
    public int UploadId { get; set; }
    /// JSON: колонка → значение
    public string Data { get; set; } = "";
}

/// Входящий запрос от внешнего сервера (аптечной программы), сохранённый целиком — см. InboxService
public class InboundRequest
{
    public long Id { get; set; }
    public DateTime ReceivedAt { get; set; }
    [MaxLength(10)] public string Method { get; set; } = "";
    public string Path { get; set; } = "";
    public string? Query { get; set; }
    public string? Headers { get; set; }
    public string? ContentType { get; set; }
    public string? BodyFile { get; set; }
    public long BodySize { get; set; }
    [MaxLength(64)] public string? RemoteIp { get; set; }
    public string? Result { get; set; }
    public bool Processed { get; set; }
}
