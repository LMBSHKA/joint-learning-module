# Рецензия и доработка

Для запуска нужны SDK .NET 10, PostgreSQL, dotnet-ef 10 и утилита `pdftoppm` из Poppler. Добавьте её в PATH или задайте полный путь к ней через `PdfCheck__Executable`. Выполняйте команды из папки с файлом .slnx. Создайте пустую локальную БД и задайте строку подключения в переменной окружения `ConnectionStrings__Review`. Не добавляйте пароль в Git.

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

Загрузка принимает PDF до 20 МиБ включительно, проверяет имя, MIME-тип и сигнатуру, записывает SHA-256 и сохраняет файл под случайным ключом в закрытой папке `App_Data/artifacts` веб-проекта. Папка должна быть доступна на запись только приложению. Не подключайте её к статическим файлам. Ответ 202 со статусом `checking` означает приём файла. Получите статус по `GET /api/v1/artifacts/{artifactId}`. Первый запрос проверяет размер и SHA-256, затем локально читает все страницы через Poppler с лимитом времени 15 секунд. При `failed` повторите запрос, при `quarantined` замените файл. Отправить можно только `ready`. Проверка читаемости не заменяет антивирус.

6. Для сдачи вызовите `POST /api/v1/entries/{entryId}/versions`. В заголовке `Idempotency-Key` передайте новый UUID. В теле укажите `expectedVersion` из версии работы и `artifactId` из загрузки со статусом `ready`. Ответ 201 содержит карточку работы и v1. Если ответ потерялся, повторите запрос с тем же ключом и тем же телом. Для одной работы на сдаче доступна одна исходная версия.

7. Откройте `GET /api/v1/entries/{entryId}`. Возьмите ID из `versions[0].id` и запросите `GET /api/v1/versions/{versionId}/file` с тем же заголовком авторизации. Ответ содержит PDF для встроенного просмотра. Перед выдачей сервер повторно проверяет права и контрольную сумму файла.

8. Повторите сдачу под учётной записью второго координатора. Затем от имени преподавателя вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=openReview`. Проверьте `counts.submitted` и `blockers`. Для каждой несданной работы возвращаются `MISSING_WORK`, ID и команда.

9. Когда `canProceed` равно `true`, передайте `cycle.version` в поле `expectedVersion` запроса `POST /api/v1/cycles/{cycleId}/open-review`. Этап изменится на `review`. У каждой работы появится `reviewVersionId`, а у исходного PDF — `isReviewVersion: true`. Теперь назначенный рецензент может открыть работу и файл через запросы из пункта 7.

10. Войдите под учётной записью назначенного рецензента. В обзоре цикла найдите работу с действием `completeReview` и откройте `GET /api/v1/entries/{entryId}/review`. Сверьте PDF по `reviewVersion.id` с критериями `criteria`. Для рецензии без замечаний передайте `entry.version` в поле `expectedVersion` запроса `POST /api/v1/entries/{entryId}/review/complete` до срока рецензирования. Проверьте `noRemarks: true` и `completedAt`. Повторите проверку под учётной записью второго рецензента.

11. От имени преподавателя вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=openRework`. Пока хотя бы одна рецензия не завершена, в `blockers` будет `MISSING_REVIEW`. При `canProceed: true` передайте `cycle.version` в поле `expectedVersion` запроса `POST /api/v1/cycles/{cycleId}/open-rework`.

12. На этапе доработки преподаватель видит предварительную сводку в `GET /api/v1/cycles/{cycleId}/result`. Вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=close`. Используйте полученную `cycle.version` как `expectedVersion` в `POST /api/v1/cycles/{cycleId}/close`. Повторите запрос сводки. После закрытия заполнено `closedAt`, участникам доступны итоги по видимым им работам. При двух рецензиях без замечаний у преподавателя `counts.reviewsCompleted` равно 2, `counts.remarks` равно 0.

### Замена назначения

Преподаватель может заменить координатора или рецензента работы до окончания текущего этапа `submission`, `review` или `rework`. Откройте `GET /api/v1/entries/{entryId}`. Для выбора кандидата вызовите `GET /api/v1/courses/{courseId}/teams?authorTeamId={teamId}` с `entry.team.id`. Для роли `coordinator` выберите другого участника команды авторов из `coordinators`, для `reviewer` — участника другой команды из `reviewers` с `eligible: true`.

В `POST /api/v1/entries/{entryId}/replacements` передайте `entry.version` в `expectedVersion`, роль в `role`, выбранный `user.id` в `userId` и причину в `reason`. С этого момента роль действует у нового участника. Прежний координатор сохраняет доступ участника команды. Новый координатор сдаёт только собственные загрузки. Уточнять опубликованное замечание может только его автор с действующим назначением.

В ответе и карточке работы преподавателю доступна история `replacements` с прежним и новым участником, временем, причиной и автором замены. Уже завершённая рецензия остаётся зачтённой за `entry.reviewCompletedBy`. Проверять последующие исправления будет действующий рецензент из `entry.reviewer`.

### Публикация замечания

Если при проверке в пункте 10 обнаружена проблема, до завершения рецензии вызовите `POST /api/v1/entries/{entryId}/remarks` от имени рецензента. В `Idempotency-Key` отправьте новый UUID. Возьмите `entry.version` и `criteria[].id` из рецензии, заполните `expectedVersion`, `criterionId`, `problem` и `justification`. При потере ответа повторите запрос с тем же ключом и телом. Для следующего замечания используйте новый ключ и обновлённую версию работы.

Команда сразу увидит замечание в `remarks` карточки работы. Его текст и обоснование доступны по `GET /api/v1/remarks/{remarkId}`. Для завершения проверки передайте текущую `entry.version`. Сервер подсчитает замечания и установит `noRemarks` в ответе. После завершения рецензий доработку можно открыть, но каждое незакрытое замечание вернётся в `readiness?action=close` как `OPEN_REMARK` и заблокирует закрытие.

Автор замечания может добавить уточнение через `POST /api/v1/remarks/{remarkId}/clarifications`, даже если рецензия завершена. Пока действует назначение, замечание открыто и срок текущего этапа рецензирования или доработки не истёк, передайте `version` карточки в `expectedVersion` и текст в `text`. Уточнения отображаются в `clarifications` в порядке добавления. Исходные проблема и обоснование остаются прежними.

### Возражение координатора

Координатор может оспорить новое замечание до срока рецензирования или доработки, в том числе пока проверка продолжается. Вызовите `POST /api/v1/remarks/{remarkId}/dispute`, передайте `version` карточки в `expectedVersion` и причину в `reason`. В `GET /api/v1/remarks/{remarkId}` преподаватель увидит проблему в `remark.problem`, обоснование рецензента в `justification`, уточнения и возражение в `dispute`. Задача при оспаривании не создаётся. Если принятие и оспаривание отправлены одновременно, один запрос вернёт 409. Перечитайте карточку с сохранённым решением.

### Разрешение спора

Преподаватель до срока рецензирования или доработки читает обе позиции в карточке и вызывает `POST /api/v1/remarks/{remarkId}/resolve`. Передайте `version` карточки в `expectedVersion` и обоснование решения в `reason`.

- Для `decision: accept` выберите исполнителя через `GET /api/v1/remarks/{remarkId}/assignees`, передайте `assigneeId` и будущий `dueAt` не позже `reworkDueAt`. Задача и решение сохраняются вместе.
- Для `decision: reject` опустите `assigneeId` и `dueAt`. Отклонённое замечание попадёт в `counts.rejected` и не помешает закрытию.

В карточке остаются первоначальная формулировка рецензента, возражение координатора в `dispute` и решение преподавателя в `resolution`.

### Принятие замечания

Координатор может принять новое замечание сразу после публикации, а также на этапе доработки до истечения срока. Вызовите `GET /api/v1/remarks/{remarkId}/assignees`. В запрос `POST /api/v1/remarks/{remarkId}/accept` передайте `version` ответа как `expectedVersion`, `assignees[].id` как `assigneeId` и будущий срок `dueAt` с часовым смещением не позже `reworkDueAt` включительно. В карточке появится локальная задача `task`, в списках замечаний — исполнитель, срок и признак просрочки.

### Изменение задачи

На этапе `rework` координатор может изменить задачу замечания в состоянии `accepted`. Из `GET /api/v1/remarks/{remarkId}/assignees` возьмите `version` и список активных участников. В `POST /api/v1/remarks/{remarkId}/reassign` передайте `expectedVersion`, причину в `reason` и новый `assigneeId`, новый `dueAt` или оба поля. Итоговый срок должен быть в будущем и не позже `reworkDueAt` включительно. У просроченной задачи обновите срок до окончания этапа.

После переназначения предъявить исправление может только текущий исполнитель. В карточке задачи `task.originalAssignee`, `task.originalDueAt` и `task.createdBy` сохраняют исходное назначение, в том числе по решению преподавателя. В `taskChanges` видны автор, время, причина и значения до и после каждого изменения. При конфликте с отправкой исправления перечитайте карточку. Пока попытка на проверке, изменение задачи недоступно.

### Отзыв принятого замечания

Преподаватель до окончания `rework` может отозвать замечание в состоянии `accepted`, даже если срок задачи истёк. Для `POST /api/v1/remarks/{remarkId}/withdraw` передайте `version` карточки в `expectedVersion` и основание в `reason`. Пока исправление на проверке, отзыв недоступен.

Замечание переходит в `rejected`, увеличивает `counts.rejected` и больше не мешает закрытию цикла. Признаки `task.isActive` в карточке и `taskActive` в сводке становятся ложными. Первое назначение, изменения задачи, попытки и решение по спору сохраняются. Поле `withdrawal` содержит преподавателя, основание и время отзыва. При отклонении спора `withdrawal` и `task` остаются пустыми.

### Новая версия на доработке

После перехода в `rework` координатор может добавить v2 и последующие версии до `reworkDueAt`. Откройте карточку работы и повторите пункты 5–7 с новой загрузкой PDF, актуальной `entry.version` и новым `Idempotency-Key`. Для повтора одной сдачи сохраните прежние ключ и тело. Каждый загруженный файл можно сдать один раз. В `versions` первой идёт последняя версия, а `reviewVersionId`, рецензия и опубликованные замечания по-прежнему указывают на v1.

### Предъявление исправления

От имени назначенного исполнителя на этапе `rework` откройте `GET /api/v1/remarks/{remarkId}`. До окончания срока задачи и этапа в `availableVersions` доступны сданные версии этой работы новее исходной. Если их нет, сначала координатор должен сдать новую версию. Для `POST /api/v1/remarks/{remarkId}/attempts` передайте `version` карточки в `expectedVersion`, `availableVersions[].id` в `workVersionId`, место исправления в `location` и новый UUID в заголовке `Idempotency-Key`. Повтор с исходным ключом и телом возвращает ту же отправку. В карточке замечание перейдёт в `inReview`, а история в `attempts` пополнится попыткой.

### Возврат и повторная отправка

Если место исправления указано неточно, назначенный рецензент до конца доработки может вызвать `POST /api/v1/remarks/{remarkId}/attempts/{attemptId}/return`. Выберите `attempts[].id` со статусом `pending`, передайте `version` карточки в `expectedVersion` и опишите причину в `reason`. В истории попытка получит статус `returned` и поле `returnReason`, замечание вернётся в `accepted`.

Исполнитель до срока задачи и доработки может предъявить ту же v2 с уточнённым `location`. Обновите карточку замечания, возьмите новую `version` и передайте новый `Idempotency-Key`. Для проверки повторной отправки рецензенту нужен ID новой попытки. В `attempts` останутся обе записи с отдельными решениями.

### Подтверждение исправления

Назначенный рецензент проверяет версию из `attempts[].workVersionId` и указанное место исправления. Для попытки со статусом `pending` до окончания доработки вызовите `POST /api/v1/remarks/{remarkId}/attempts/{attemptId}/confirm`. Возьмите `attempts[].id` и передайте актуальную `version` карточки в `expectedVersion`. Исполнитель не может подтвердить собственную попытку. В сводке преподавателя увеличится `counts.confirmed`. Когда открытых замечаний не останется, снова проверьте готовность к закрытию и завершите цикл отдельным запросом.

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
