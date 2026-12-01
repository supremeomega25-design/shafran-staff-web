using System.Text;

namespace Shafran.Web.Services;

/// Языки как на оригинале: 1 = Рус, 2 = Ўзб (кириллица), 3 = O'zb (латиница).
/// Ключ перевода — латинский узбекский текст. Кириллица получается транслитерацией,
/// русский берётся из словаря (если перевода нет — показывается узбекский).
public static class Lang
{
    public const string Cookie = "lang";

    public static string T(int lang, string uzLatin) => lang switch
    {
        1 => Ru.TryGetValue(uzLatin, out var ru) ? ru : uzLatin,
        2 => ToCyrillic(uzLatin),
        _ => uzLatin
    };

    static readonly Dictionary<string, string> Ru = new()
    {
        ["Doska"] = "Доска",
        ["Vazifalar"] = "Задачи",
        ["Kiritish"] = "Ввод",
        ["Statistika"] = "Статистика",
        ["Ijrochi tomondan tasdiqlanmagan"] = "Не подтверждено исполнителем",
        ["Yakunlangan"] = "Завершённые",
        ["Muddati o'tgan"] = "Просроченные",
        ["E'lon"] = "Объявление",
        ["Loyihalar"] = "Проекты",
        ["Murojaatlar"] = "Заявки",
        ["Moliya"] = "Финансы",
        ["Orderlar ruyxati"] = "Список ордеров",
        ["Murojaatlar ruyxati"] = "Список заявок",
        ["Yangi murojaat"] = "Новая заявка",
        ["Mijoz"] = "Клиент",
        ["Yuklash"] = "Загрузка",
        ["Yuklash holati"] = "Статус загрузки",
        ["Ruxsat"] = "Доступ",
        ["Mijozlar"] = "Клиенты",
        ["Jadval"] = "Таблица",
        ["Savdo"] = "Продажи",
        ["Aptekalar bo'yicha (oydan boshlab)"] = "По аптекам (с начала месяца)",
        ["Aptekalar bo'yicha (Ohirgi 12 oy)"] = "По аптекам (последние 12 мес.)",
        ["Xodimlar bo'yicha (kunlaro)"] = "По сотрудникам (по дням)",
        ["Xodimlar bo'yicha (oy boshidan)"] = "По сотрудникам (с начала месяца)",
        ["Info"] = "Инфо",
        ["Davomat jurnali"] = "Журнал посещаемости",
        ["Timesheet"] = "Табель",
        ["Xodimlar"] = "Сотрудники",
        ["Qoidabuzarliklar"] = "Нарушения",
        ["Ortiqcha tovarlar"] = "Излишки",
        ["Xarita"] = "Карта",
        ["Xamma xodimlar"] = "Все сотрудники",
        ["Xamma filiallar"] = "Все филиалы",
        ["Xamma dorixonalar"] = "Все аптеки",
        ["Filtrlash"] = "Фильтровать",
        ["Xodimlar tashrifi jurnali"] = "Журнал посещений сотрудников",
        ["Dushanba"] = "Понедельник",
        ["Seshanba"] = "Вторник",
        ["Chorshanba"] = "Среда",
        ["Payshanba"] = "Четверг",
        ["Juma"] = "Пятница",
        ["Shanba"] = "Суббота",
        ["Yakshanba"] = "Воскресенье",
        ["Ijrochi tomonidan yakunlangan"] = "Завершено исполнителем",
        ["O'zgartirish"] = "Изменить",
        ["BARCHASI"] = "ВСЕ",
        ["Ofis"] = "Офис",
        ["Dorixona"] = "Аптека",
        ["Ijrochi"] = "Исполнитель",
        ["Muddat"] = "Срок",
        ["Kiritildi"] = "Создано",
        ["Muallif"] = "Автор",
        ["Auditor"] = "Аудитор",
        ["Uqidim"] = "Прочитал",
        ["Bajardim"] = "Выполнил",
        ["TASDIQLANDI"] = "ПОДТВЕРЖДЕНО",
        ["Tasdiqlash"] = "Подтвердить",
        ["Qaytarish"] = "Вернуть",
        ["Ustuvorlik"] = "Приоритет",
        ["Faylni biriktirish"] = "Прикрепить файл",
        ["Yuqori"] = "Высокий",
        ["O'rta"] = "Средний",
        ["Past"] = "Низкий",
        ["Saqlash"] = "Сохранить",
        ["Yuborish"] = "Отправить",
        ["Filtr"] = "Фильтр",
        ["Matn"] = "Текст",
        ["Kategoriya"] = "Категория",
        ["Loyiha"] = "Проект",
        ["Filial"] = "Филиал",
        ["Foyda"] = "Прибыль",
        ["Nacenka"] = "Наценка",
        ["Xodim"] = "Сотрудник",
        ["Harakat"] = "Действие",
        ["Joylashuv"] = "Локация",
        ["Vaqt"] = "Время",
        ["Keldi"] = "Пришёл",
        ["Ketdi"] = "Ушёл",
        ["Fayl"] = "Файл",
        ["Sana"] = "Дата",
        ["Qator"] = "Строк",
        ["Miqdori"] = "Сумма",
        ["Status"] = "Статус",
        ["Yangi"] = "Новая",
        ["Tasdiqlandi"] = "Одобрено",
        ["Rad etildi"] = "Отклонено",
        ["To'landi"] = "Оплачено",
        ["Bajarilgan"] = "Выполнено",
        ["Bajarilmoqda"] = "В работе",
        ["Ijrochi uqidi"] = "Исполнитель прочитал",
        ["Ijrochi uqimadi"] = "Исполнитель не прочитал",
        ["Ijrochi bajardi"] = "Исполнитель выполнил",
        ["Faol vazifalar"] = "Активные задачи",
        ["Yopildi"] = "Закрыто",
        ["Nomi"] = "Название",
        ["Bajarildi"] = "Выполнено",
        ["Ism va familiya"] = "Имя и фамилия",
        ["Lavozim"] = "Должность",
        ["Ish rejimi"] = "Режим работы",
        ["Reyting"] = "Рейтинг",
        ["Maosh"] = "Зарплата",
        ["Mobil telefon"] = "Мобильный телефон",
        ["Tug'ilgan kuni"] = "День рождения",
        ["Jinsi"] = "Пол",
        ["Kirish darajasi"] = "Уровень доступа",
        ["Mahsulotlar bo'yicha"] = "По товарам",
        ["Ishlab chiqaruvchilar bo'yicha"] = "По производителям",
        ["Ta'minotchilar bo'yicha"] = "По поставщикам",
        ["Login"] = "Логин",
        ["Parol"] = "Пароль",
        ["Kirish"] = "Войти",
        ["Chiqish"] = "Выйти",
        ["Selfi"] = "Селфи",
        ["Suratga olish"] = "Сфотографировать",
        ["Bekor qilish"] = "Отмена",
        ["Shubhali belgilar"] = "Подозрительные отметки",
        ["Barcha belgilar"] = "Все отметки",
        ["Sozlamalar"] = "Настройки",
        ["Ko'rinish"] = "Оформление",
        ["Sayt dizayni"] = "Дизайн сайта",
        ["Klassik (eski)"] = "Классический (старый)",
        ["Zamonaviy"] = "Современный",
        ["Davomat — selfi"] = "Посещаемость — селфи",
        ["Belgida selfi"] = "Селфи при отметке",
        ["O'chiq"] = "Выключено",
        ["Har safar"] = "Каждый раз",
        ["Tasodifiy (N tadan 1)"] = "Случайно (1 из N)",
        ["Tasodifiy rejimda N"] = "N для случайного режима",
        ["Suratlarni saqlash muddati"] = "Срок хранения фото",
        ["Suratlarni kim ko'radi"] = "Кто видит фото",
        ["Faqat ofis (1–3)"] = "Только офис (1–3)",
        ["Ofis + filial mudiri"] = "Офис + заведующий филиала",
        ["standart"] = "по умолчанию",
        ["Keldi/Ketdi radiusi"] = "Радиус Keldi/Ketdi",
        ["GPS aniqligi chegarasi"] = "Предел точности GPS",
        ["Takroriy belgi oralig'i"] = "Интервал повторной отметки",
        ["Login yoki parol noto'g'ri"] = "Неверный логин или пароль",
        ["Vazifa yaratish"] = "Создать задачу",
        ["Chat"] = "Чат",
        ["Fayllar"] = "Файлы",
        ["Qoldiq"] = "Остаток",
        ["Soni"] = "Кол-во",
        ["Summa"] = "Сумма",
        ["Qayerdan"] = "Откуда",
        ["Qayerga"] = "Куда",
        ["Turi"] = "Тип",
        ["Hammasi"] = "Все",
        ["Qo'shish"] = "Добавить",
        ["O'chirish"] = "Удалить",
        ["Yozuvlar yo'q"] = "Нет записей",
        ["Ruxsat yo'q"] = "Нет доступа",
    };

    // --- Латиница -> кириллица (узбекский) ---
    static readonly (string lat, string cyr)[] Pairs =
    {
        ("O'", "Ў"), ("o'", "ў"), ("G'", "Ғ"), ("g'", "ғ"), ("O‘", "Ў"), ("o‘", "ў"), ("G‘", "Ғ"), ("g‘", "ғ"),
        ("SH", "Ш"), ("Sh", "Ш"), ("sh", "ш"), ("CH", "Ч"), ("Ch", "Ч"), ("ch", "ч"),
        ("YO", "Ё"), ("Yo", "Ё"), ("yo", "ё"), ("YU", "Ю"), ("Yu", "Ю"), ("yu", "ю"),
        ("YA", "Я"), ("Ya", "Я"), ("ya", "я"), ("YE", "Е"), ("Ye", "Е"), ("ye", "е"),
    };

    static readonly Dictionary<char, string> Single = new()
    {
        ['A'] = "А", ['a'] = "а", ['B'] = "Б", ['b'] = "б", ['D'] = "Д", ['d'] = "д", ['E'] = "Е", ['e'] = "е",
        ['F'] = "Ф", ['f'] = "ф", ['G'] = "Г", ['g'] = "г", ['H'] = "Ҳ", ['h'] = "ҳ", ['I'] = "И", ['i'] = "и",
        ['J'] = "Ж", ['j'] = "ж", ['K'] = "К", ['k'] = "к", ['L'] = "Л", ['l'] = "л", ['M'] = "М", ['m'] = "м",
        ['N'] = "Н", ['n'] = "н", ['O'] = "О", ['o'] = "о", ['P'] = "П", ['p'] = "п", ['Q'] = "Қ", ['q'] = "қ",
        ['R'] = "Р", ['r'] = "р", ['S'] = "С", ['s'] = "с", ['T'] = "Т", ['t'] = "т", ['U'] = "У", ['u'] = "у",
        ['V'] = "В", ['v'] = "в", ['X'] = "Х", ['x'] = "х", ['Y'] = "Й", ['y'] = "й", ['Z'] = "З", ['z'] = "з",
        ['C'] = "Ц", ['c'] = "ц", ['\''] = "ъ", ['’'] = "ъ",
    };

    public static string ToCyrillic(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length;)
        {
            bool matched = false;
            foreach (var (lat, cyr) in Pairs)
            {
                if (string.CompareOrdinal(s, i, lat, 0, lat.Length) == 0)
                {
                    // "E" в начале слова -> "Э"
                    sb.Append(cyr);
                    i += lat.Length;
                    matched = true;
                    break;
                }
            }
            if (matched) continue;
            char c = s[i];
            bool wordStart = i == 0 || !char.IsLetter(s[i - 1]);
            if (wordStart && (c == 'E' || c == 'e')) sb.Append(c == 'E' ? "Э" : "э");
            else sb.Append(Single.TryGetValue(c, out var r) ? r : c.ToString());
            i++;
        }
        return sb.ToString();
    }
}
