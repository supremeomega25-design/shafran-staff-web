# Shafran — копия shafran.fdash.uz на ASP.NET Core 8

Логика, структура меню и адреса страниц те же, что у оригинала (`index.php`, `doska_new.php`, `fin.php`, `client.php` …).
Стек: **ASP.NET Core 8 Razor Pages + EF Core + PostgreSQL**. Страницы рендерятся на сервере, формы отправляются обычным POST, как в PHP-оригинале.
Для будущего KMP-приложения есть JSON API `/api/*`.

## Запуск (Mac)

```bash
# 1. PostgreSQL (через Docker или Postgres.app)
docker compose up -d db

# 2. сайт
cd src/Shafran.Web
dotnet run
# → http://localhost:5080   логин: admin / admin123 (поменять в appsettings.json → Admin)
```

Таблицы создаются при первом запуске сами (`EnsureCreated`), филиалы и администратор тоже.
Строка подключения: `appsettings.json` → `ConnectionStrings:Db`.

Всё в Docker (БД + сайт): `docker compose up -d --build` → http://localhost:8080

## Модули и страницы

| Меню | Страница | Что делает |
|---|---|---|
| Doska | `index.php` | Доска задач. `?mode=2` не подтверждено исполнителем, `3` завершённые, `4` просроченные; `?cat=0/1/2` все/офис/аптека; POST `filtr_id` — фильтр по сотруднику |
| Vazifalar → Kiritish | `doska_new.php` | Новая задача `{perfomer_id, deadline, text, created, prioritet}` (+ категория, аудитор, проект, файл). `?zayavka=N` — задача из заявки |
| Statistika | `stat.php?fil=` | Счётчики по сотрудникам, ссылки на `index.php?stat_author / stat_perfomer / stat_perfomer_ready / stat_perfomer_noready` |
| E'lon / Loyihalar | `line_edit.php`, `project.php` | Бегущая строка на доске; проекты (`index.php?mode=0&project_id=`) |
| — | `chat.php?id=`, `upload.php?id=&lang=`, `file.php?id=` | Чат по задаче, вложения (popup как на оригинале) |
| Murojaatlar | `zayavka.php`, `?id_zay=` | Заявки аптек → задача («ФИЛИАЛ:: текст (murojaat N)») или отказ |
| Moliya | `fin.php`, `download_csv.php`, `download_xml.php` | Платёжные ордера, фильтр по датам, сортировка, экспорт |
| | `fin_zayavka.php`, `fin_zayavka_new.php` | Заявки на деньги `{author_id, text, summa, deadline}`, статусы: yangi / tasdiqlandi / rad etildi / to'landi |
| Mijoz | `client.php` | Загрузка BALANCE / GOOD / ORG / PRIHOD / PRODUCER / RASHOD / SALE.XML и Excel по долгам (те же имена полей `fileToUpload_*`) |
| | `client_dwl_status.php` | Статус загрузки (файл, дата, строк) |
| | `client_admin.php`, `client_list.php`, `client_tab.php` | Доступ клиентов (производитель/поставщик) к продажам и остаткам своих товаров |
| Savdo | `sales.php`, `sales_monthly.php`, `sales_by_staff.php`, `sales_by_staff_month.php` | Продажа / прибыль / наценка по аптекам и сотрудникам (`?sort_mode=`) |
| Info | `staff_log.php`, `timesheet.php` | Приход/уход (кнопки Keldi/Ketdi с геолокацией), табель за месяц |
| | `staff_apteka.php`, `staff_info.php` | Сотрудники по аптекам, карточка сотрудника (логин, пароль, доступ) |
| | `viola.php`, `viola_new.php` | Нарушения |
| | `izlish_apt.php` | Излишки: что не продаётся в одной аптеке и продаётся в другой `{filtr_fil, filtr_type, filtr_fil2}` |
| | `map.php`, `branches.php` | Карта филиалов (Leaflet); справочник филиалов (код в XML, координаты) |

Языки как на оригинале: `?lang=1` рус, `2` ўзб (кириллица), `3` o'zb (латиница). Запоминаются в cookie.

## Роли (Kirish darajasi)

1 — Xodim (видит свои задачи), 2 — Menejer (видит всё, отчёты, финансы), 3 — Admin (сотрудники, филиалы, доступы).
Права на задачу: исполнитель — «Uqidim» / «Bajardim»; автор или аудитор — «Tasdiqlash» (закрыть), «Qaytarish» (вернуть), приоритет.

## Импорт XML (важно)

Структура XML оригинальной учётной программы пока **неизвестна**. Импорт сделан так, чтобы работать с любой:
- строки находятся автоматически (`<ROW A="1"/>` или `<ROW><A>1</A></ROW>`), кодировка (в т.ч. windows-1251) берётся из заголовка XML;
- имена полей берутся из списков кандидатов в `appsettings.json → Import` (регистр не важен);
- вся строка целиком сохраняется в колонку `Raw` (jsonb), поэтому данные не теряются.

Когда будут образцы файлов, нужно только поправить списки полей в `Import`.
PRIHOD / RASHOD / SALE заменяют данные только за период, который есть в файле; BALANCE / GOOD / ORG / PRODUCER заменяются целиком.
Коды аптек и сотрудников из XML сопоставляются с полем «Kod (XML)» в `branches.php` и `staff_info.php`.

### Приёмник данных от аптечной программы (Inbox)

Аптечную программу перенастроить нельзя, поэтому сайт принимает её запросы **в том виде, в каком они приходят сейчас**, без ключа и без входа:
- `POST /client.php` без входа;
- `POST`/`PUT` на **любой неизвестный адрес** (например, `/api/...`, `/upload.php`);
- `POST` на любую страницу сайта не из браузера (User-Agent без `Mozilla`); у `login.php` сохраняются только имена полей, без пароля.

Каждый запрос сохраняется целиком (метод, путь, заголовки, тело в `uploads/inbox/`) и разбирается автоматически:
multipart с файлами, ZIP, голый XML (тип по имени поля/файла, по адресу, по `?type=` или по корневому тегу), XML в поле формы, Excel.
Ответ — `OK`.

Смотреть: **Mijoz → Inbox** (`/inbox.php`, только админ): время, IP, адрес, формат, результат, скачать тело, «Qayta ishlash» (разобрать заново).
Ограничить по IP: `appsettings.json → Inbox:AllowedIps` (за Cloudflare берётся `CF-Connecting-IP`). Выключить: `Inbox:Enabled = false`.

### Если ваш сервер сам отправляет файлы

Задайте ключ `Upload:ImportApiKey` и отправляйте на тот же адрес:
```bash
curl -H "X-Api-Key: <ключ>" -F "fileToUpload_sale=@SALE.XML" https://<домен>/client.php
# или
curl -H "X-Api-Key: <ключ>" -F "file=@SALE.XML" https://<домен>/api/import/SALE
```
Ордера (Moliya): `POST /api/fin/orders` с тем же ключом, тело — JSON-массив `{docNo, date, fromAccount, fromOrg, toAccount, toOrg, currency, amount, comment, article, author, status}`.

## API для KMP

`POST /api/login {login, password}` (cookie) · `GET /api/me` · `GET /api/staff` · `GET /api/branches`
`GET /api/tasks?mode=&cat=&filtr_id=` · `POST /api/tasks/{id}/read|done|confirm|return`
`GET/POST /api/tasks/{id}/chat` · `POST /api/staff_log {action, branchId, lat, lng}`

## Что ещё нужно сверить с оригиналом

- образцы XML (BALANCE, GOOD, ORG, PRIHOD, PRODUCER, RASHOD, SALE) и Excel по долгам → списки полей в `Import`;
- страницы, которые под текущим аккаунтом были пустые: `zayavka.php`, `line_edit.php`, `client_line_edit.php`, `timesheet.php` (логика сделана по смыслу);
- откуда в оригинал попадают ордера `fin.php` и отметки `staff_log.php` (сейчас: API + кнопки на странице).

## Версия 2 (схема БД v2)

**При первом запуске старая тестовая база удаляется и создаётся заново** (в логе: «Схема БД версии 1 устарела…»). Снова заливаются справочники с оригинала: 24 филиала с теми же ID (0 = Офис) и кодами ORG из FOM, 45 документов, 37 счетов, 50 статей, 3 валюты. Вход: `admin` / `admin123` (ID 0).

### Права доступа (Kirish darajasi, как в оригинале: меньше число — больше прав)
| Уровень | Кто | Что видит |
|---|---|---|
| 1–2 | учредитель, директор / IT | всё + Admin (users.php, filials.php, about.php, логи) |
| 3 | офис | все аптеки, Moliya, решения по заявкам |
| 4 | заведующий | только своя аптека (Savdo, Davomat, Xodimlar, Timesheet) |
| 5–6 | помощник, фармацевт | только своя аптека в Savdo, в Davomat — только себя |

Загружать SALE.XML на sales.php: уровень ≤ 2 или Extra = 66.

### Перенос пользователей (с теми же ID и паролями)
1. На оригинале откройте users.php, F12 → Console, вставьте код со страницы `/users_import.php` нашего сайта → скачается `users.json` (на оригинале ничего не меняется).
2. Загрузите `users.json` на `/users_import.php`. Пароли сразу хэшируются. Потом удалите `users.json`.

### Отметка прихода/ухода без бота
`/staff_log.php` → «Keldim» / «Ketdim». Браузер отдаёт геолокацию, отметка принимается в радиусе филиала (`Attendance:RadiusM`, по умолчанию 150 м + погрешность GPS). Геолокация работает только по HTTPS (Cloudflare-туннель подходит) или на localhost.

### Moliya
- fin.php — ордера за период (по умолчанию сегодня), сортировка, «Tasdiqlayman» (уровень ≤ 3), остаток сейфа 2001 и «Прочие»; CSV/XML — только подтверждённые.
- fin_new.php — новый ордер (те же поля, что в оригинале); из заявки: `fin_new.php?id_zav=&summa_zay=`.
- fin_org.php — организации; ID = ORG.I из FOM, пополняются автоматически при загрузке ORG.XML.
- fin_zayavka.php — заявки по датам: Tasdiqlash / Rad etish → Order tuzish → «ордер №».
- fin_cash_updater.php — места «Прочие» (вводятся вручную).
- subreport.php / subreport_new.php — подотчёт (Berish / Qaytarish).
- `/api/fin/orders` удалён.

## Безопасность (когда сайт открыт в интернет)

- **Запуск только в Production:** `cd src/Shafran.Web && dotnet run --launch-profile Production` (слушает только 127.0.0.1:5080, без страницы с кодом при ошибке). Потом `cloudflared tunnel --url http://localhost:5080`.
- **Секреты** — в `src/Shafran.Web/appsettings.Production.json` (в git не попадает): пароль БД, `Upload:ImportApiKey`, `Inbox:ImportIps`.
- **Пароль `admin` / `admin123` сменить** в staff_info.php. При запуске в логе будет `БЕЗОПАСНОСТЬ: ... простой пароль`, пока у руководителей (уровень 1–4) пароль простой.
- **Вход:** не больше 10 попыток за 10 минут с одного IP (дальше 429). После смены пароля старые входы на других устройствах сбрасываются.
- **Приёмник (Inbox):** запросы без входа сохраняются всегда, но **в базу загружаются автоматически только с IP из `Inbox:ImportIps`**. Остальные админ разбирает вручную на inbox.php («Qayta ishlash»). Когда станет известен IP аптечной программы, добавь его в `ImportIps`.
- IP клиента из `CF-Connecting-IP` / `X-Forwarded-For` берётся только если запрос пришёл от прокси на этом же компьютере (cloudflared).
- Заголовки: `X-Frame-Options`, `X-Content-Type-Options`, `Referrer-Policy`, `Permissions-Policy`, HSTS; cookie входа `HttpOnly`, `SameSite=Lax`, `Secure` по HTTPS.
