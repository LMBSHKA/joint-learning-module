# Рецензия и доработка

Для запуска нужны SDK .NET 10, PostgreSQL и dotnet-ef 10. Выполняйте команды из папки с файлом .slnx. Создайте пустую локальную БД и задайте строку подключения в переменной окружения `ConnectionStrings__Review`. Не добавляйте пароль в Git.

```powershell
dotnet restore
dotnet ef database update --project Data --startup-project joint-learning-module
# PowerShell 7. Создаём сессии на два часа в текущем процессе.
$tokens = @{}
foreach ($name in 'teacher', 'mila', 'oleg', 'ivan', 'vera') {
    $token = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($token)))
    [Environment]::SetEnvironmentVariable("Sessions__${hash}__Subject", "demo:$name")
    [Environment]::SetEnvironmentVariable("Sessions__${hash}__ExpiresAt", [DateTimeOffset]::UtcNow.AddHours(2).ToString('O'))
    $tokens[$name] = $token
}
$tokens.teacher | Set-Clipboard
dotnet run --project joint-learning-module --launch-profile http -- --SeedDemo=true
```

В Development флаг `SeedDemo` один раз добавляет преподавателя, «Орбиту», «Вектор» и задание 03. Для обычного запуска опустите флаг. Миграции применяются отдельно. Документация доступна в Development и на закрытом стенде Testing по адресам [Scalar](http://localhost:5042/scalar) и [OpenAPI](http://localhost:5042/openapi/v1.json).

В Scalar откройте Authentication, вставьте значение из буфера обмена как токен Bearer и выполните `GET /api/v1/me`. Возьмите ID курса из `courses[0].course.id`. ID задания 03 — `00000000-0000-4000-8000-000000000003`. У «Орбиты» учётные записи mila и oleg, у «Вектора» ivan и vera. Для проверки с другой сессией скопируйте нужное значение из `$tokens` в той же консоли до запуска. Не публикуйте токены.

Сервер принимает заголовок `Authorization: Bearer <токен>` и ищет в настройках SHA-256 от строки токена, локальный subject и срок. Имя пользователя или UUID не заменяют токен. Для отзыва уберите запись из конфигурации и перезапустите приложение. Сессии с префиксом `demo:` действуют только в Development. Используйте HTTP только на localhost, вне локальной разработки нужен HTTPS.

## Пример запуска цикла в Scalar

1. Для преподавателя вызовите `GET /api/v1/cycles?courseId={courseId}`. Возьмите ID из `availableAssignments[].id` и откройте задание через `GET /api/v1/assignments/{assignmentId}`.
2. В `POST /api/v1/assignments/{assignmentId}/cycles` укажите три будущих срока по возрастанию с часовым смещением и хотя бы один критерий. Пример тела (замените даты при необходимости) —

```json
{
  "deadlines": {
    "submissionDueAt": "2030-10-12T18:00:00+05:00",
    "reviewDueAt": "2030-10-15T18:00:00+05:00",
    "reworkDueAt": "2030-10-19T18:00:00+05:00"
  },
  "criteria": [{ "position": 1, "title": "Обоснованность выводов" }]
}
```

3. В `GET /api/v1/courses/{courseId}/teams` выберите команду и повторите запрос с `authorTeamId`. Для каждой работы назначьте координатора из авторов и рецензента из другой команды. Отправьте оба назначения вместе в `PUT /api/v1/cycles/{cycleId}/entries`. Используйте `cycle.id` и `cycle.version` из предыдущего ответа.
4. Вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=start`. После устранения всех препятствий передайте последнюю версию в `POST /api/v1/cycles/{cycleId}/start` как `expectedVersion`.
5. Для сессии координатора откройте `GET /api/v1/cycles/{cycleId}`. У работы с действием `uploadFile` возьмите `entries[].id`. Передайте один PDF в поле `file` формы `POST /api/v1/entries/{entryId}/artifacts` до срока сдачи.

На шаге 10 доступны 12 операций. Загрузка принимает PDF до 20 МиБ включительно, проверяет имя, MIME-тип и сигнатуру, записывает SHA-256 и сохраняет файл под случайным ключом в закрытой папке `App_Data/artifacts` веб-проекта. Папка должна быть доступна на запись только приложению. Не подключайте её к статическим файлам. Ответ 202 со статусом `checking` означает приём файла. Проверка читаемости, выдача и подтверждение сдачи относятся к следующим шагам.

## Структура решения

| Проект | Где искать код |
| --- | --- |
| `Models` | Сущности в `Entities`, перечисления в `Enums`, общие интерфейсы в `Interfaces`, ошибки предметной области в `Exceptions`. |
| `Application` | Сценарии в `Services`, контракты в `Interfaces`, запросы и ответы API в `DTO`, внутренние типы данных в `Records`. Проверки входных данных, правила и преобразования вынесены в `Validation`, `Rules` и `Mapping`. |
| `Data` | Контекст EF Core и Unit of Work в `Persistence`, реализация запросов в `Repositories`, работа с PDF в `Storage`, демоданные в `Seeding`. |
| `joint-learning-module` | HTTP-контроллеры в `Controllers`, регистрация зависимостей в `DependencyInjection`, описание OpenAPI в `Documentation`. |
| `Tests` | Проверки API, архитектуры и работы с БД в `Api`, `Architecture` и `Persistence`. Общие средства тестирования в `Support`. |

### Работа с данными

Сервис получает `IUnitOfWork` через конструктор. Все его репозитории используют один `ReviewDb` в рамках HTTP-запроса. Для общих операций есть `IRepository<TEntity>`. Метод `GetByIdAsync` читает без отслеживания, а `FindForUpdateAsync` возвращает сущность, изменения которой EF Core запишет при вызове `SaveChangesAsync`.

Специализированный запрос добавляйте в соответствующий интерфейс в `Application/Interfaces/Repositories` и реализуйте в `Data/Repositories`. Например, `IReviewEntryRepository.ListForCycleAsync` загружает работы с командами, координаторами и действующими назначениями. Сервис получает готовый массив и определяет, какие работы доступны пользователю.

Если сценарий требует нескольких сохранений, объединяйте их через `BeginTransactionAsync` и `CommitAsync`. Пример есть в `AssignmentService.ReplaceAsync`. Там сначала закрывается старое назначение, затем сохраняются новое назначение и запись аудита.

## Проверка

`dotnet test` по умолчанию создаёт изолированные SQLite в памяти и поднимает Kestrel на случайных локальных портах. Для прогона на PostgreSQL задайте `REVIEW_TEST_POSTGRES` строкой подключения к служебной базе тестового сервера, например `Host=localhost;Database=postgres;Username=review_test`. Нужны права CREATEDB. Каждый тест создаёт БД со случайным именем review_test_*, применяет миграции и удаляет только эту БД. Строка подключения приложения в тестах не используется.
