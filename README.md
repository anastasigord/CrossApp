# CrossApp

Наскрізний проєкт з крос-платформного програмування.

## Архітектура

```
Core            нічого з наших проєктів не використовує (домен, інтерфейси, DomainException)
Infrastructure  -> Core                 (EF Core, SQLite, міграції, EfOrderStore)
Api             -> Core, Infrastructure, Contracts (Minimal API, DTO, мапінг, помилки, DI)
Cli             -> Core
Contracts       спільні DTO HTTP-контракту (без залежностей)
Web             -> Contracts + HTTP-контракт Api
Core.Tests      -> Core
Api.Tests       -> Api
```

Залежності спрямовані всередину. Інверсія залежностей: `IOrderStore` оголошено в `Core`,
реалізацію `EfOrderStore` — в `Infrastructure`, а `Api` зв'язує їх у DI.

Помилки Api — завжди `ProblemDetails` (RFC 9457): 400 (з `errors`), 404, 409 (`DomainException`),
500 без stack trace. JSON — camelCase.

Стиль: `.editorconfig` + `Directory.Build.props`.
```
dotnet format CrossApp.slnx --verify-no-changes
dotnet build CrossApp.slnx -warnaserror
dotnet test CrossApp.slnx
```

### Версіонування API (ЛР 13, додаткове 3)

Усі маршрути мають префікс версії: `/api/v1/orders`. Що буде з v1 після змін контракту:
- сумісні зміни (нове необов'язкове поле, новий маршрут) додаються у v1 без зміни префікса;
- несумісні (перейменування чи видалення поля, зміна типу, інші коди відповідей) — лише в новій групі `/api/v2/...`;
- `/api/v1` працює без змін, доки ним користується хоч один клієнт (Web, Cli, сторонні); після переходу всіх
  клієнтів на v2 його позначають застарілим у README/OpenAPI і видаляють в окремому релізі.
`/health` і `/openapi/v1.json` версійного префікса не мають: це службові маршрути.

## Предметна область

Замовлення.

Сутності:
- Customer — клієнт
- Product — товар
- Order — замовлення
- OrderLine — рядок замовлення

Призначення: оформлення замовлень і підрахунок сум.

## Додаткове завдання
Порівняння розмірів self-contained публікації:
win-x64: 76,66 MB
linux-x64: 78,79 MB

## Команди

Build:
```
dotnet build
dotnet build src/Core/Core.csproj
```

Run:
```
dotnet run --project src/Cli
```

Publish:
```
dotnet publish src/Cli -c Release -r win-x64 --self-contained true
dotnet publish src/Cli -c Release -r win-x64 --self-contained false
```

## Порівняння режимів публікації

| RID | Режим | Розмір publish | Потрібен runtime |
|---|---|---|---|
| win-x64 | self-contained | 76,68 МБ | ні |
| win-x64 | framework-dependent | 0,19 МБ | так (.NET 10) |

## Self-contained vs framework-dependent

Self-contained публікація містить код застосунку, залежності та копію .NET Runtime для конкретного RID, тому працює без встановленого .NET, але займає значно більше місця. Framework-dependent публікація містить лише код і залежності, тому невелика, але на машині користувача має бути встановлений сумісний .NET 10.

## Лабораторна робота 4: доменна модель Order / OrderLine

Сутності `Order` і `OrderLine` розміщені в `src/Core/Domain`. Record-типи з лаб. 3
(`src/Core/Dto`) збережені як DTO: вони лише переносять дані, а бізнес-правила
захищають сутності. Зв'язок між ними: `ToDto()` і `FromDto()`.

### Інваріанти замовлення

1. Ідентифікатор замовлення не порожній: `ArgumentException` (`Order.Create`).
2. Ідентифікатор клієнта не порожній: `ArgumentException` (`Order.Create`).
3. Ідентифікатор товару і назва в рядку не порожні: `ArgumentException` (`OrderLine.Create`).
4. Кількість у рядку більша за нуль: `ArgumentOutOfRangeException` (`OrderLine.Create`).
5. Ціна не від'ємна: `ArgumentOutOfRangeException` (`OrderLine.Create`).
6. До підтвердженого замовлення не можна додавати рядки: `InvalidOperationException` (`Order.AddLine`).
7. Порожнє замовлення не можна підтвердити: `InvalidOperationException` (`Order.Confirm`).
8. Підтверджене замовлення не можна підтвердити повторно: `InvalidOperationException` (`Order.Confirm`).
9. Загальна сума обчислюється з рядків і не може бути змінена ззовні (`Order.Total`).
10. Колекція рядків назовні доступна лише для читання (`IReadOnlyList<OrderLine>`).
11. `FromDto` відновлює сутність через `Create`, `AddLine` і `Confirm`, тобто з тими самими перевірками.
12. Товар з імпорту, що порушує інваріанти, не потрапляє в замовлення, а додається до переліку помилок (`OrderImportMapper.ToOrder`).

### Запуск

```
dotnet run --project src/Cli
```

Програма показує три сценарії: успішне створення й підтвердження замовлення, порушення
інваріантів (з виводом `Message` без stack trace) та імпорт товарів у замовлення.


## Лабораторна робота 6: доменні події, делегати, лямбди

`OrderService` піднімає подію `Changed` (`EventHandler<OrderChangedEventArgs>`) після успішних
`CreateOrder`, `AddLine`, `ConfirmOrder`. Подію піднімає один приватний метод `OnChanged`
(`Changed?.Invoke(...)`) лише після `Add`/`Update` у сховищі: якщо інваріант кинув виняток,
події немає. Дані події: `OrderId`, `Kind` (`OrderChangeKind`), `LinesCount`, `Total`, `At`.

Core не містить `Console.WriteLine` і не працює з файлом логу. У Cli два підписники:
локальний метод `OnOrderChanged` (консоль + `logs/app.log`, його можна зняти через `-=`)
і лямбда-лічильник `(_, _) => changes++` із замиканням. Лог:
`Path.Combine(AppContext.BaseDirectory, "logs", "app.log")`, каталог створюється кодом.
`OrderService.FindAll(Func<Order, bool>)` повертає замовлення за умовою.

Запуск:
```
dotnet run --project src/Cli
dotnet run --project src/Cli -- --file


## Лабораторна робота 7: звіти через LINQ

Уся логіка звітів у `src/Core/Reports/ReportService.cs`. Звіти приймають `IEnumerable<Order>`
і повертають `IReadOnlyList<DTO>` (`OrderReportLine`, `GroupSummary`, `CustomerOrdersSummary`).
У Cli (`ReportCommands.cs`) лише виклики й форматований вивід. Додано статус замовлення
(`OrderStatus`: Draft, Confirmed, Cancelled) і розширено `SampleData` до 18 замовлень та 6 клієнтів.

| Команда | Питання | Оператори |
|---|---|---|
| `report-top` | Топ-5 замовлень за сумою | OrderByDescending, ThenBy, Take (через `TopBy`), Select |
| `report-low` | Замовлення дешевші за 1000 грн | Where, OrderBy, ThenBy, Select |
| `report-groups` | Розподіл за статусом | GroupBy, Count, Sum, OrderByDescending |
| `report-sum` | Кількість, сума, середнє, максимум | Sum, Average, Max |
| `demo-deferred` | Відкладене виконання | Where, Count(), ToList() |
| `report-join` | Клієнти та їхні замовлення | GroupJoin |
| `report-customers` | Топ-3 клієнти | GroupJoin + `TopBy` |
| `benchmark` | Stopwatch: ToList усередині ланцюжка чи ні | Where, OrderBy, Take, ToList |
| `events` | Сценарій ЛР 6 (події) | |

Запуск: `dotnet run --project src/Cli -f net10.0 -- report-top`.

### Коли виконується запит і чому два `Count()` дали різні числа

Рядок `source.Where(ord => ord.Total < 1000m)` лише описує запит і нічого не обчислює.
Реальна обробка джерела починається під час перебору результату: у `Count()`, `ToList()`, `foreach`.
У демо перший `query.Count()` порахував 6 малих замовлень. Потім у `source` додали замовлення на 300 грн,
і другий `query.Count()` повернув 7, бо запит виконався заново над зміненим джерелом.
`ToList()` зафіксував результат: `snapshot.Count` лишився 7 навіть після `source.Clear()`.

### Методний синтаксис і синтаксис запитів

**Method Syntax (`ByStatus`):**

```csharp
source
    .GroupBy(o => o.Status.ToString(), StringComparer.OrdinalIgnoreCase)
    .Select(g => new GroupSummary(g.Key, g.Count(), g.Sum(o => o.Total)))
    .OrderByDescending(s => s.TotalAmount)
    .ToList();
```

**Query Syntax (`ByStatusQuerySyntax`):**

```csharp
(from o in source
 group o by o.Status.ToString() into g
 orderby g.Sum(x => x.Total) descending
 select new GroupSummary(g.Key, g.Count(), g.Sum(x => x.Total)))
.ToList();
```

Результат однаковий: компілятор переводить синтаксис запитів на виклики методів. Для групування
запис `group ... into g` читається природніше, а для `Where`, `ThenBy`, `Take` ланцюжок методів
компактніший. Тому в проєкті основний варіант методний, а запит у синтаксисі `from` зроблено як порівняння.


## Лабораторна робота 8: async/await, скасування, винятки, тести

**Імпорт.** `OrderService.ImportAsync(importer, path, ct, progress)` читає замовлення з JSON через
`IOrderImporter` (`JsonOrderImporter`: `FileStream(useAsync: true)` + `DeserializeAsync`).
Токен скасування передається Cli → `ImportAsync` → `LoadAsync` і перевіряється в циклі.
Імпорт ідемпотентний: замовлення, яке вже є в сховищі, пропускається. Для кожного доданого
піднімається подія `Changed`.

**Помилки.** `DomainException`: порушення бізнес-правил (змінити підтверджене замовлення,
підтвердити порожнє, зіпсований запис у файлі з номером запису). `ArgumentException`: некоректні
аргументи. `StorageException`: технічні помилки формату файлу, початковий виняток у `InnerException`.
`OperationCanceledException` обробляється окремим першим `catch` і не вважається помилкою.

**Запуск імпорту:**
```
dotnet run --project src/Cli -f net10.0 -- import
dotnet run --project src/Cli -f net10.0 -- import --stream
dotnet run --project src/Cli -f net10.0 -- import data/orders-broken.json
dotnet run --project src/Cli -f net10.0 -- import non_existent.json
```

**Як перевірити скасування:**
- Ctrl+C: `dotnet .\src\Cli\bin\Debug\net10.0\Cli.dll import --slow`, натиснути Ctrl+C через 1-2 с.
- Таймаут: `dotnet run --project src/Cli -f net10.0 -- import --timeout` (скасування через 1 с).

**Тести:**
```
dotnet test
dotnet test --collect:"XPlat Code Coverage"
```
Проєкт `tests/Core.Tests` посилається лише на Core, використовує `InMemoryOrderStore`, `TestData.Items()`
і `FakeImporter`; диск потрібен лише одному тесту (тимчасовий файл у `Path.GetTempPath()`, який
видаляється у `finally`).


## Лабораторна робота 9: шляхи, JSON, конфігурація, secrets

**Порядок джерел конфігурації** (пізніше перекриває раніше):
`appsettings.json` → `appsettings.{Environment}.json` → user-secrets → змінні середовища `CROSSAPP_*` → аргументи командного рядка.
Проста змінна `CROSSAPP_DATA_PATH` перекриває шлях даних із файлу.

| Ключ | Значення за замовчуванням | Змінна середовища |
|---|---|---|
| `Storage:DataPath` | `data` | `CROSSAPP_Storage__DataPath` або `CROSSAPP_DATA_PATH` |
| `Storage:FileName` | `orders.json` | `CROSSAPP_Storage__FileName` |
| `Orders:Currency` | `UAH` | `CROSSAPP_Orders__Currency` |
| `Logging:MinimumLevel` | `Information` | `CROSSAPP_Logging__MinimumLevel` |
| `Integration:ApiKey` | (секрет, не в Git) | `CROSSAPP_Integration__ApiKey` |
| профіль | `Development` | `CROSSAPP_ENVIRONMENT` |

Відносний `DataPath` відраховується від `AppContext.BaseDirectory`, тому файл даних один і той самий
із будь-якого робочого каталогу.

| Профіль | Рівень логу | Каталог даних |
|---|---|---|
| Development | Debug | `data` |
| Production | Warning | `data-prod` |

**Секрет** зберігається поза репозиторієм:
```
dotnet user-secrets init --project src/Cli
dotnet user-secrets set "Integration:ApiKey" "local-dev-key" --project src/Cli
dotnet user-secrets list --project src/Cli
```
Windows: `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`.
Linux/macOS: `~/.microsoft/usersecrets/<UserSecretsId>/secrets.json`.

**Перевизначення.**
PowerShell:
```
$env:CROSSAPP_DATA_PATH = "$env:TEMP\crossapp-data"
$env:CROSSAPP_Orders__Currency = "USD"
$env:CROSSAPP_ENVIRONMENT = "Production"
```
bash:
```
CROSSAPP_DATA_PATH=/tmp/data dotnet run --project src/Cli -- config
CROSSAPP_Orders__Currency=USD dotnet run --project src/Cli -- config
```

**Команди:** `config` (параметри), `export [файл]` (уся колекція в JSON), `import [файл]` (ЛР 8).
Запис JSON атомарний: спочатку `orders.json.tmp`, потім `File.Move(..., overwrite: true)`.
Кирилиця зберігається без екранування (`UnsafeRelaxedJsonEscaping`).

## Лабораторна робота 10: Minimal API, CRUD над Core, валідація, OpenAPI (Scalar)

Друга точка входу `src/Api` поряд із `src/Cli`. Обидві використовують той самий `Core`;
Core не залежить від ASP.NET Core. Сховище — `IOrderStore` з DI (Singleton), за замовчуванням
`InMemoryOrderStore` з `SampleData` (18 замовлень). `Storage:Provider = File` вмикає `FileOrderStore`.

**Порт: `http://localhost:5080`** (зафіксовано в `src/Api/Properties/launchSettings.json`).

```
dotnet run --project src/Api --urls http://localhost:5080
```

- Scalar UI: http://localhost:5080/scalar/v1 (лише Development)
- OpenAPI: http://localhost:5080/openapi/v1.json (лише Development)
- Запити для IDE: `src/Api/Api.http`

### Маршрути

| Метод | Шлях | Тіло | Коди відповідей |
|---|---|---|---|
| GET | `/api/v1/orders?page=1&pageSize=20&search=&status=` | — | 200 `{items,total,page,pageSize}`, 400 |
| GET | `/api/v1/orders/{id}` | — | 200, 404 |
| GET | `/api/v1/orders/{id}/total` | — | 200, 404 |
| POST | `/api/v1/orders` | `SaveOrderRequest` | 201 + Location, 400 |
| PUT | `/api/v1/orders/{id}` | `SaveOrderRequest` | 200, 400, 404, 409 (не чернетка) |
| DELETE | `/api/v1/orders/{id}` | — | 204, 404 |
| POST | `/api/v1/orders/{id}/confirm` | — | 200, 404, 409 |
| POST | `/api/v1/orders/{id}/cancel` | — | 200, 404, 409 |
| GET | `/health` | — | 200 |

`SaveOrderRequest`: `{ "customerId": "C-001", "createdAt": "2026-11-20T10:00:00+02:00", "lines": [ { "productId", "name", "price", "quantity" } ] }`
(`createdAt` необов'язковий). Відповідь `OrderResponse`: `id, customerId, createdAt, status, total, lines[] (+subtotal)`.

### Приклади curl (macOS / Linux)

```bash
# створити -> 201 Created, Location: /api/v1/orders/<id>
curl -i -X POST http://localhost:5080/api/v1/orders -H "Content-Type: application/json" \
  -d '{"customerId":"C-001","lines":[{"productId":"P-101","name":"Ноутбук Lenovo IdeaPad","price":18500,"quantity":1}]}'

# прочитати / сума
curl -i http://localhost:5080/api/v1/orders/<id>
curl -i http://localhost:5080/api/v1/orders/<id>/total

# замінити -> 200
curl -i -X PUT http://localhost:5080/api/v1/orders/<id> -H "Content-Type: application/json" \
  -d '{"customerId":"C-002","lines":[{"productId":"P-104","name":"USB-C хаб","price":320,"quantity":3}]}'

# невалідні дані -> 400 ValidationProblem
curl -i -X POST http://localhost:5080/api/v1/orders -H "Content-Type: application/json" \
  -d '{"customerId":"","lines":[{"productId":"","name":"","price":-5,"quantity":0}]}'

# підтвердити двічі -> 200, потім 409 Conflict
curl -i -X POST http://localhost:5080/api/v1/orders/<id>/confirm

# видалити -> 204, потім GET -> 404
curl -i -X DELETE http://localhost:5080/api/v1/orders/<id>
curl -i http://localhost:5080/api/v1/orders/<id>

# пагінація і пошук (кирилицю кодуємо через -G --data-urlencode)
curl -G http://localhost:5080/api/v1/orders --data-urlencode "search=роутер" --data-urlencode "pageSize=5"
```

### Помилки

- Валідація (FluentValidation, `ValidationFilter<T>` через `AddEndpointFilter`): 400 з `errors`
  (`CustomerId`, `Lines`, `Lines[0].Quantity`, ...).
- Тіло не розібралося (порожнє, кривий JSON, `"quantity":"abc"`): 400 ProblemDetails, не 500.
- `DomainException` (повторне підтвердження, PUT підтвердженого): 409 через `ApiExceptionHandler`.
- Решта винятків: 500 ProblemDetails без stack trace (`AddProblemDetails` + `UseExceptionHandler`).

### Тести

```
dotnet test
```
`tests/Api.Tests` — інтеграційні тести на `WebApplicationFactory<Program>`: POST -> 201, GET за Location -> 200,
повний цикл CRUD, 400/404/409, пагінація.

## Лабораторна робота 11: EF Core + SQLite

Сховище Api замінено на `EfOrderStore` (проєкт `src/Infrastructure`). Маршрути, DTO та формат JSON не змінилися.
`Core` не залежить від Entity Framework Core. Таблиці: `Orders` 1:N `OrderLines` (каскадне видалення).

Рядок підключення — ключ `ConnectionStrings:AppDb` (`src/Api/appsettings.json`, змінна середовища
`ConnectionStrings__AppDb`). Відносний шлях відраховується від каталогу застосунку: `src/Api/data/app.db`.

```
dotnet tool restore
dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Api
dotnet ef database update --project src/Infrastructure --startup-project src/Api
dotnet ef migrations list --project src/Infrastructure --startup-project src/Api
```

Скинути БД: `dotnet ef database drop --project src/Infrastructure --startup-project src/Api`,
потім `database update`. Файли `*.db` не комітяться, каталог `Migrations` комітиться.

## Лабораторна робота 12: Blazor-клієнт

`src/Web` — Blazor Web App, режим **Interactive Server** (глобально): C#-код компонентів і `HttpClient`
виконуються на сервері Web, браузер отримує зміни DOM через SignalR. Web не посилається на
`Core`/`Infrastructure` і не знає рядка підключення — лише HTTP-контракт Api.

Запуск (два термінали):
```
dotnet run --project src/Api --urls http://localhost:5080
dotnet run --project src/Web --urls http://localhost:5090
```
Список замовлень: http://localhost:5090/orders

| Проєкт | Ключ | Значення |
|---|---|---|
| Web | `Api:BaseUrl` | `http://localhost:5080` |
| Api | `Cors:WebOrigin` | `http://localhost:5090` |

CORS потрібен браузерним клієнтам (WebAssembly, JS) з іншим origin; у режимі Interactive Server
запит до Api робить сервер, тому браузерна перевірка не застосовується.

| Сторінка | Маршрут UI | Виклик Api | Коди |
|---|---|---|---|
| Список | `/orders` | `GET /api/v1/orders` | 200, 400 |
| Створення | `/orders/new` | `POST /api/v1/orders` | 201, 400 |
| Редагування | `/orders/{id}` | `GET`, `PUT /api/v1/orders/{id}` | 200, 400, 404, 409 |
| Дії в списку | `/orders` | `POST .../confirm`, `.../cancel`, `DELETE` | 200/204, 404, 409 |

![Список замовлень](docs/orders-list.png)

### Додаткове завдання ЛР 11: async-контракт

`IOrderStore` повністю асинхронний (`ListAsync`, `GetByIdAsync`, `AddAsync`, `UpdateAsync`, `RemoveAsync`),
`CancellationToken` передається від HTTP-запиту через маршрути до EF Core (`ToListAsync`, `SaveChangesAsync`).
Асинхронними стали також `OrderService`, виклики в Cli та тести. Маршрути й JSON не змінилися.

### Додаткові завдання ЛР 12

1. Видалення з підтвердженням і оновленням списку без перезавантаження сторінки (`Orders.razor`).
2. Пошук і сортування на боці Api: `GET /api/v1/orders?search=&status=&sort=createdAt|total|customer&dir=asc|desc`
   (невідоме значення — 400).
3. Спільний проєкт `src/Contracts` з DTO для Api та Web. Плюси: один опис контракту, невідповідність полів
   видно під час компіляції. Мінуси: клієнт і сервер зв'язані спільною збіркою та версіюються разом;
   не-.NET клієнтам вона не допомагає. Web, як і раніше, не посилається на Core та Infrastructure.
4. Скасування запитів: сторінки тримають `CancellationTokenSource` і скасовують попередній запит
   при новому пошуку або переході (`IDisposable`).

## Запуск у Docker (ЛР 14)

```
docker compose up --build        # запуск (з -d — у фоні)
docker compose ps                # стан
docker compose logs -f api       # логи
docker compose down              # зупинка (дані в ./data лишаються)
docker compose down -v           # зупинка з видаленням named volumes
```

- Api: http://localhost:8080/health, http://localhost:8080/api/v1/orders (Scalar у Production вимкнений)
- Web: http://localhost:8090/orders (у контейнері звертається до `http://api:8080`)
- Дані: bind mount `./data:/app/data`, файл `./data/app.db` на хості.
- Порт зайнятий: змініть `API_PORT` / `WEB_PORT` у файлі `.env` (приклад — `.env.example`), код не змінюється.
- Web, запущений локально, може працювати з контейнерним Api: `$env:Api__BaseUrl="http://localhost:8080"`.
- Міграції застосовуються при старті Api (`Database.Migrate()`), бо в runtime-образі немає SDK та `dotnet ef`.
- Паролів і секретів у compose немає: SQLite не потребує облікових даних.

### Багатоплатформна збірка (ЛР 14, додаткове 2)

Один тег образу може містити варіанти для кількох архітектур: Docker сам підтягне потрібний
(`linux/amd64` — звичайні ПК і сервери, `linux/arm64` — Apple Silicon, Raspberry Pi, ARM-сервери AWS Graviton).
```
docker buildx create --name crossapp --use
docker buildx build --platform linux/amd64,linux/arm64 -t crossapp-api:multi .
docker buildx imagetools inspect ghcr.io/<github-user>/crossapp-api:latest   # перелік платформ у маніфесті
```
Багатоплатформний результат зберігається лише в реєстрі (`--push`), локально `--load` приймає одну платформу.

### Публікація образу в GitHub Container Registry (ЛР 14, додаткове 4)

Вручну, як підготовка до CI (ЛР 16). Потрібен Personal Access Token з правом `write:packages`
(токен не комітиться і не вписується в compose).
```
echo <TOKEN> | docker login ghcr.io -u <github-user> --password-stdin
docker tag crossapp-api:latest ghcr.io/<github-user>/crossapp-api:lab14
docker push ghcr.io/<github-user>/crossapp-api:lab14
# або одразу дві платформи:
docker buildx build --platform linux/amd64,linux/arm64 -t ghcr.io/<github-user>/crossapp-api:lab14 --push .
```
Запуск без збирання на іншій машині: `docker run -p 8080:8080 -v ./data:/app/data ghcr.io/<github-user>/crossapp-api:lab14`.
У CI ці ж кроки виконає workflow з `GITHUB_TOKEN` замість особистого токена.
