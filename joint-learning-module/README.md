# Рецензия и доработка

## Docker Compose и Nginx

**Перед обновлением действующего сервера** учтите, что Production больше не принимает прежние ручные `Sessions`. Существующие профили сохраняются без пароля. Регистрация создаст отдельный профиль без курсов. Заранее проверьте владельцев и ID по [инструкции переноса доступа](#перенос-доступа-к-прежнему-профилю) и запланируйте окно обслуживания.

Команды выполняются из корня репозитория, рядом с `docker-compose.yml`. Нужны Docker Compose v2 или новее и общая с Nginx сеть `galacat_backend`. Это настраиваемая внешняя сеть для прокси. Если сеть называется иначе, укажите её имя в `JOINT_LEARNING_NETWORK`. Для отдельной локальной проверки можно создать сеть командой `docker network create galacat_backend`, если такой сети ещё нет.

1. Создайте `.env` по образцу [.env.example](../.env.example). Задайте два разных случайных пароля для администратора PostgreSQL и роли приложения, например двумя вызовами `openssl rand -hex 32`. Отдельно сгенерируйте ключ подписи командой `openssl rand -base64 32` и укажите в `JOINT_LEARNING_SIGNING_KEY`. При обновлении добавьте его и в уже существующий `.env`. Храните файл только на сервере с правами владельца.
2. Выполните `docker compose config --quiet`, затем `docker compose up -d --build`. Проверьте `docker compose ps` и `docker compose logs --tail=80 joint-learning-service`.
3. Откройте [Scalar](http://galacat.xyz:5017/scalar/) и [OpenAPI](http://galacat.xyz:5017/openapi/v1.json) напрямую, без Nginx. Для локальной проверки используйте [Scalar на хосте Docker](http://127.0.0.1:5017/scalar/). Проверьте ответ командой `curl -fsS -o /dev/null -w '%{http_code}\n' http://127.0.0.1:5017/scalar/`. Ожидается `200`. Ключ `-I` отправляет HEAD, для которого Scalar может вернуть `405`.

Compose публикует только порт документации `5017:8081`. По умолчанию он слушает на всех IPv4-интерфейсах. Для доступа извне сервер должен принимать TCP на порту 5017. Порт хоста задаётся в `JOINT_LEARNING_PORT`. Для доступа только с сервера установите `JOINT_LEARNING_BIND_ADDRESS=127.0.0.1` в `.env`. После обновления выполните `docker compose up -d --build` в корне этого репозитория.

Используйте прямой HTTP-адрес только для просмотра документации. Не вводите туда токены. Для запросов с авторизацией откройте Scalar по HTTPS через Nginx. API слушает порт 8080 в сети Docker. Запросы к `/api/v1/...` на порту документации получают `404`.

Nginx должен быть подключён к той же сети и передавать на `http://joint-learning-service:8080` пути API `/api/v1/...`, документации `/joint-learning/scalar/` со всеми ресурсами и `/joint-learning/openapi/v1.json` без переименования. Расположите правила выше обработки неизвестных API, статики и SPA. Для PDF разрешите тело запроса до 21 МиБ с учётом multipart. В существующем списке маршрутов добавьте `auth|` перед `me`. Сохраните текущий блок прокси и передачу заголовков `Authorization`, `Cookie`, `Set-Cookie`. Не включайте кэширование ответов авторизации.

```nginx
location ~ ^/api/v1/(?:auth|me|assignments|courses|cycles|entries|artifacts|versions|remarks)(?:/|$) {
    proxy_pass http://joint-learning-service:8080;
}
```

После проверки конфигурации откройте [Scalar по HTTPS](https://galacat.xyz/joint-learning/scalar/) и выполните регистрацию. Прямой порт 5017 по-прежнему предназначен только для чтения документации.

В Compose выбрана среда `Production`. Документация включена явно и доступна без авторизации по указанным путям. Чтобы скрыть её, задайте `JOINT_LEARNING_DOCS_ENABLED=false` и повторите `docker compose up -d`. Без настройки `Documentation:Enabled` приложение в Production скрывает документацию. Пустая БД не содержит демонстрационных данных. В Production отключены вход через настроенные вручную `Sessions` и заполнение `SeedDemo`.

Сервис `joint-learning-db` доступен только в частной сети Compose. При первой инициализации тома `database` скрипт `docker/init.sql` создаёт владельца БД `joint_learning` без прав суперпользователя. Смена пароля в `.env` сама по себе не меняет пароль в существующей БД. API применяет миграции перед запуском при `Database__ApplyMigrations=true`. Файлы хранятся в томе `artifacts` по пути `/app/App_Data/artifacts`. Poppler установлен в образе. Перед обновлением сделайте согласованную копию БД и файлов. Команда `docker compose down` сохраняет тома, ключ `-v` удаляет данные.

## Вход в Joint Learning

У Joint Learning собственные учётные записи, пароли и сессии. Сервер не обращается к внешним провайдерам входа. Приложение хранит только хеши паролей (ASP.NET Core Identity PasswordHasher, PBKDF2-HMAC-SHA512, 220 000 итераций) и SHA-256 случайных токенов обновления. Миграция `AddLocalAccounts` сохраняет старые профили, их роли и историю. Она не выдаёт им пароли и не связывает новые регистрации со старыми профилями по имени или адресу почты.

В Production перед запуском задайте `Auth__SigningKey` через окружение процесса. В Compose это значение поступает из `JOINT_LEARNING_SIGNING_KEY`. Нужны ровно 32 случайных байта в Base64. Приложение проверяет ключ при старте. Используйте один секрет на все экземпляры одного окружения, храните его вне репозитория и фронтенда. В Development без ключа приложение генерирует временный ключ при каждом запуске. Замена ключа делает старые JWT недействительными. Сессии в базе сохраняются до истечения срока или выхода.

Откройте Scalar по HTTPS через Nginx либо локально в Development. На публичном HTTP-порту документации вводить пароли и токены нельзя. Все четыре POST принимают `application/json` до 8 КиБ. В примерах Scalar замените почту, пароль и имя на свои. Пароль от 12 до 128 символов, отображаемое имя от 1 до 100, почта до 254. Пробелы по краям почты и регистр игнорируются. Адрес почты служит логином, подтверждения владения почтой нет.

| Запрос | Что передать | Успех |
| --- | --- | --- |
| `POST /api/v1/auth/register` | `email`, `password`, `displayName` | 201, JWT и cookie |
| `POST /api/v1/auth/login` | `email`, `password` | 200, новая сессия, JWT и cookie |
| `POST /api/v1/auth/refresh` | JSON `{}` и актуальная cookie | 200, новый JWT и замена cookie |
| `POST /api/v1/auth/logout` | JSON `{}` и актуальная cookie | 204, отзыв сессии и удаление cookie |

1. После регистрации или входа возьмите `accessToken` из ответа. В Scalar вставьте его в Authentication → LocalSession без префикса Bearer. Поля `tokenType` и `expiresAt` указывают тип и время истечения. JWT действует до 10 минут. Все 42 учебные операции используют заголовок `Authorization: Bearer <accessToken>`.
2. Вызовите `GET /api/v1/me`. Новый пользователь видит свой профиль и пустой список `courses`. Для учебных действий требуются действующие членства и назначения. Регистрация их не выдаёт. Для демонстрации с готовыми курсами используйте отдельные сессии Development ниже.
3. Браузер принимает cookie `jl_refresh` с атрибутами `HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth` и автоматически отправляет её на том же сайте. В Development при локальном HTTP флаг Secure отключён. Срок сессии 14 дней с момента входа. После перезагрузки страницы или 401 выполните один refresh, обновите Bearer и повторите исходный запрос один раз. При гонке только один запрос заменит cookie. В случае 401 от refresh требуется новый вход.
4. После logout очистите токен в клиенте. Запрос с прежним JWT вернёт 401, другие сессии останутся активными. Деактивация пользователя блокирует и JWT, и обновление сессий.

Пример для фронтенда с API на том же origin. Храните accessToken только в памяти. Код не читает HttpOnly cookie. Для учебных запросов передавайте заголовок авторизации только своему API.

```js
let accessToken
async function auth(action, body = {}) {
  const response = await fetch('/api/v1/auth/' + action, {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body)
  })
  if (!response.ok) throw new Error((await response.json()).code)
  accessToken = response.status === 204 ? undefined : (await response.json()).accessToken
}

// email и password берутся из формы
await auth('login', { email, password })
const me = await fetch('/api/v1/me', { headers: { Authorization: 'Bearer ' + accessToken } })
await auth('refresh')
await auth('logout')
```

Ошибки используют общий формат `code`, `message`, `traceId`. Некорректные поля дают 400, занятая почта при регистрации — 409, ошибка входа — 401 без уточнения, существует ли пользователь. На одном экземпляре лимит регистрации и входа составляет 10 попыток в минуту на нормализованный адрес. Регистрация и вход вместе допускают 120 запросов в минуту на экземпляр. У refresh отдельный лимит 120 запросов в минуту. Выход доступен и при исчерпании обоих лимитов. При 429 повторите позже. Лимиты не зависят от IP прокси и не доверяют присланным клиентом заголовкам.

### Перенос доступа к прежнему профилю

Процедура для администратора PostgreSQL при обновлении с ручных сессий. Привязка даёт владельцу нового пароля все права прежнего профиля. Сначала отработайте переход на закрытой копии. Для нового развёртывания этот шаг пропустите.

1. До обновления сверьте личность владельца по доверенному реестру организации и прежнюю авторизацию. В присутствии администратора владелец входит в прежний профиль и вызывает `GET /api/v1/me`. Запишите проверенный `user.id` и ожидаемые курсы. Если доступ уже утрачен, проведите утверждённую в организации процедуру восстановления личности и сверки ID. При сомнениях остановите перенос. Сделайте согласованную резервную копию БД и PDF.
2. После применения `AddLocalAccounts` владелец сам регистрирует новый пустой профиль по HTTPS. В отдельной чистой сессии браузера при администраторе владелец повторно входит через `/api/v1/auth/login` и получает `GET /api/v1/me` с выданным JWT. Проверьте адрес сервера, ответ, новый `user.id` и пустой массив курсов. Пароль, JWT и cookie владелец держит при себе. Присланный скриншот, совпадение имени или почты и знание UUID не доказывают владение. До завершения переноса не выдавайте новому профилю роли.
3. Остановите все экземпляры API и другие записи в БД. Зафиксируйте оба подтверждённых ID, оператора и основание в закрытом журнале администратора. В PostgreSQL 16 подставьте ID вместо двух заполнителей. В транзакции удаляются только временные сессии новой пустой записи, поскольку они привязаны к ключу учётных данных. Сам пустой профиль остаётся неактивным. Старые `users.id`, `subject`, роли, авторство и история сохраняются.

```sql
BEGIN;
LOCK TABLE users, local_accounts, auth_sessions, course_memberships,
           team_memberships, audit_log, artifacts IN SHARE ROW EXCLUSIVE MODE;

DO $transfer$
DECLARE
    legacy_id CONSTANT uuid := '<ID прежнего профиля>';
    fresh_id  CONSTANT uuid := '<ID новой регистрации>';
BEGIN
    IF legacy_id = fresh_id
       OR NOT EXISTS (SELECT 1 FROM users
                      WHERE id = legacy_id AND active AND subject NOT LIKE 'demo:%')
       OR EXISTS (SELECT 1 FROM local_accounts WHERE user_id = legacy_id)
       OR NOT EXISTS (SELECT 1 FROM users u JOIN local_accounts a ON a.user_id = u.id
                      WHERE u.id = fresh_id AND u.active
                        AND u.subject = 'local:' || replace(u.id::text, '-', ''))
       OR EXISTS (SELECT 1 FROM course_memberships WHERE user_id = fresh_id)
       OR EXISTS (SELECT 1 FROM team_memberships WHERE user_id = fresh_id)
       OR EXISTS (SELECT 1 FROM audit_log WHERE actor_id = fresh_id)
       OR EXISTS (SELECT 1 FROM artifacts WHERE owner_id = fresh_id)
    THEN
        RAISE EXCEPTION 'Проверьте ID, активность, привязки и историю профилей';
    END IF;

    DELETE FROM auth_sessions WHERE user_id = fresh_id;
    UPDATE local_accounts SET user_id = legacy_id WHERE user_id = fresh_id;
    UPDATE users SET active = false WHERE id = fresh_id;
END;
$transfer$;

COMMIT;
```

4. При ошибке отмените транзакцию командой `ROLLBACK` и разберите причину до повтора. После успешного переноса запустите API. Владелец входит с новым паролем и проверяет, что `/api/v1/me` вернул прежний ID и ожидаемые курсы. Прежние ручные токены не используются. Если права расходятся, приостановите доступ и сверьте операцию с резервной копией.

## Локальный запуск из чистой копии

Понадобятся SDK .NET 10, PostgreSQL 16 с клиентскими утилитами, Poppler с `pdftoppm` и PowerShell 7.4 или новее. Пример для Windows без Docker. Выполняйте команды в одной новой консоли из папки с `joint-learning-module.slnx`. Замените пути на свои. Выберите свободные порты 55432 и 5042 и закрытую папку вне репозитория.

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$solution = (Get-Location).Path
$web = Join-Path $solution 'joint-learning-module'
$local = 'D:\review-local'
$env:PATH = "C:\Program Files\PostgreSQL\16\bin;$env:PATH"
$env:PdfCheck__Executable = 'C:\poppler\Library\bin\pdftoppm.exe'
$env:PGHOST = '127.0.0.1'
$env:PGPORT = '55432'
$baseUrl = 'http://127.0.0.1:5042'
$null = [IO.Directory]::CreateDirectory($local)
dotnet --version
pg_config --version
& $env:PdfCheck__Executable -v
```

### PostgreSQL и миграции

Для нового локального кластера используйте короткий путь из латинских букв без пробелов. Запускайте `initdb` один раз от обычного пользователя в новом каталоге. Укажите пароль администратора при запросе. Если уже есть отдельный сервер PostgreSQL 16, задайте его локальный порт в `PGPORT` и пропустите этот блок.

```powershell
$pgData = Join-Path $local 'pgdata'
initdb -D $pgData -U postgres --encoding=UTF8 --locale=C --auth=scram-sha-256 --pwprompt
pg_ctl -D $pgData -l "$local\postgres.log" -o "-h 127.0.0.1 -p $env:PGPORT" -w start
```

Создайте роль без административных прав и пустую БД. `createuser` запросит новый пароль роли `review_app` и пароль администратора `postgres`. Для уже существующей роли пропустите `createuser`.

```powershell
createuser -U postgres -W --pwprompt --no-superuser --no-createdb --no-createrole review_app
createdb -U postgres -W --owner=review_app --template=template0 review_demo
$db = [System.Data.Common.DbConnectionStringBuilder]::new()
$db['Host'] = $env:PGHOST
$db['Port'] = $env:PGPORT
$db['Username'] = 'review_app'
$db['Database'] = 'review_demo'
$db['Password'] = Read-Host 'Пароль review_app' -MaskInput
$env:ConnectionStrings__Review = $db.get_ConnectionString()

dotnet restore
dotnet build --no-restore
$tools = Join-Path $local 'tools'
dotnet tool install dotnet-ef --tool-path $tools --version 10.0.12
& "$tools\dotnet-ef.exe" database update --project Data --startup-project joint-learning-module --no-build
& "$tools\dotnet-ef.exe" migrations list --project Data --startup-project joint-learning-module --no-build
```

Последняя миграция — `20261217212535_AddLocalAccounts`. Миграции применяются отдельно от запуска API. При повторном запуске используйте уже установленный инструмент и существующую БД.

### Хранилище и проверка PDF

Путь фиксирован относительно корня веб-проекта — `joint-learning-module/App_Data/artifacts` из каталога решения. Подключите здесь постоянный закрытый том или выделите отдельную папку с доступом только для учётной записи приложения и резервного копирования. Не публикуйте её через веб-сервер. Для локального запуска от текущего пользователя создайте каталог и проверьте его права.

```powershell
$pdfRoot = Join-Path $web 'App_Data\artifacts'
$null = [IO.Directory]::CreateDirectory($pdfRoot)
Get-Acl -LiteralPath $pdfRoot | Format-List Owner, AccessToString
```

На томе хранятся байты под случайными ключами, в БД — связи с работами и SHA-256. Нужны обе части. API сверяет размер и хеш, запускает `pdftoppm` локально для всех страниц с лимитом 15 секунд и допускает к сдаче только `ready`. Для `failed` проверьте путь к исполняемому файлу и повторите запрос статуса. Для `quarantined` загрузите другой PDF. Это проверка читаемости. Антивирусную проверку при необходимости организуйте отдельно.

### Сессии и запуск API

Для демо создайте сессии на два часа в текущем процессе. Открытые токены остаются в таблице `$tokens`. Приложение получает только SHA-256 токена, локальный subject и срок. Не записывайте секреты в файлы проекта, команды, журналы или конфигурацию фронтенда.

```powershell
$tokens = @{}
foreach ($name in 'teacher', 'mila', 'oleg', 'ivan', 'vera') {
    $token = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($token)))
    [Environment]::SetEnvironmentVariable("Sessions__${hash}__Subject", "demo:$name")
    [Environment]::SetEnvironmentVariable("Sessions__${hash}__ExpiresAt", [DateTimeOffset]::UtcNow.AddHours(2).ToString('O'))
    $tokens[$name] = $token
}

function Start-ReviewApi([string]$WebRoot, [string]$Url, [switch]$SeedDemo) {
    Start-Job -WorkingDirectory $WebRoot -ArgumentList $Url, $SeedDemo.IsPresent -ScriptBlock {
        param($address, $seed)
        $env:DOTNET_ENVIRONMENT = 'Development'
        $env:ASPNETCORE_ENVIRONMENT = 'Development'
        dotnet .\bin\Debug\net10.0\joint-learning-module.dll --urls $address "--SeedDemo=$seed"
    }
}

$api = Start-ReviewApi $web $baseUrl -SeedDemo
```

Дождитесь `Now listening` в выводе `Receive-Job $api -Keep`. Проверьте [Scalar](http://127.0.0.1:5042/scalar) и [OpenAPI](http://127.0.0.1:5042/openapi/v1.json). Документация доступна в Development и Testing. Сессии `demo:` и заполнение демоданных работают только в Development. Флаг `-SeedDemo` добавляет задание 03 и пользователей один раз. Для существующей базы опустите его. Для остановки API используйте `Stop-Job $api`. После проверки остановите созданный для неё локальный кластер командой `pg_ctl -D $pgData -w stop`.

### Демонстрационные роли для фронтенда в Development

В локальной сессии без истории и синхронизации буфера обмена выполните `$tokens.teacher | Set-Clipboard`. В Scalar откройте Authentication, вставьте токен Bearer без префикса, очистите буфер и выполните `GET /api/v1/me`. Возьмите ID курса из `courses[0].course.id`. Переключайтесь между сессиями той же командой с соответствующим ключом. Для проверки из интерфейса разработчика передавайте `Authorization: Bearer <токен>` через локальный прокси фронтенда с маршрутом `/api/v1` на `http://127.0.0.1:5042`. Храните токен в памяти. Для отзыва остановите API и запустите его в новой консоли с новыми сессиями. Используйте HTTP только на локальном компьютере, за его пределами нужен HTTPS.

| Ключ | Действия в демо |
| --- | --- |
| `teacher` | Настройка, переходы и итог |
| `mila` | Сдача «Орбиты» |
| `ivan` | Сдача «Вектора» |
| `vera` | Рецензия на работу «Орбиты» |
| `oleg` | Рецензия на работу «Вектора» |

Для одного задания можно создать один цикл. На чистой демобазе выберите ручной путь через Scalar или [сценарий PowerShell](#проверка-через-powershell).

## Пример запуска цикла в Scalar

1. Для преподавателя вызовите `GET /api/v1/cycles?courseId={courseId}`. Возьмите ID из `availableAssignments[].id` и откройте задание через `GET /api/v1/assignments/{assignmentId}`. В демо у задания 03 ID `00000000-0000-4000-8000-000000000003`.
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

3. Сохраните `cycle.id` и `cycle.version` из ответа. В `GET /api/v1/courses/{courseId}/teams` возьмите `teams[].id` и повторите запрос с `?authorTeamId={teamId}` для каждой команды. Выберите кандидатов с `eligible: true` из `coordinators[].user` и `reviewers[].user`. В шаблоне замените названия и имена на реальные ID, `expectedVersion` на версию цикла и отправьте оба назначения в `PUT /api/v1/cycles/{cycleId}/entries`.

```json
{
  "expectedVersion": 1,
  "entries": [
    { "teamId": "Орбита", "coordinatorId": "Мила Юдина", "reviewerId": "Вера Смирнова", "reason": "Взаимная проверка" },
    { "teamId": "Вектор", "coordinatorId": "Иван Орлов", "reviewerId": "Олег Ким", "reason": "Взаимная проверка" }
  ]
}
```

4. Вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=start`. При `canProceed: true` отправьте `POST /api/v1/cycles/{cycleId}/start` с телом `{"expectedVersion":2}`, заменив 2 на последнюю `cycle.version` из проверки готовности.
5. Для сессии координатора откройте `GET /api/v1/cycles/{cycleId}`. У работы с действием `uploadFile` возьмите `entries[].id`. До срока сдачи передайте один PDF до 20 МиБ с типом `application/pdf` в поле `file` формы `POST /api/v1/entries/{entryId}/artifacts`. Ответ 202 со статусом `checking` содержит `id`. Запустите проверку через `GET /api/v1/artifacts/{artifactId}` и дождитесь `ready`.

6. Для сдачи вызовите `POST /api/v1/entries/{entryId}/versions`. В заголовке `Idempotency-Key` передайте новый UUID. В теле укажите `expectedVersion` из версии работы и `artifactId` из загрузки со статусом `ready`. Ответ 201 содержит карточку работы и v1. Если ответ потерялся, повторите запрос с тем же ключом и тем же телом. Для одной работы на сдаче доступна одна исходная версия.

7. Откройте `GET /api/v1/entries/{entryId}`. Возьмите ID из `versions[0].id` и запросите `GET /api/v1/versions/{versionId}/file` с тем же заголовком авторизации. Ответ содержит PDF для встроенного просмотра. Перед выдачей сервер повторно проверяет права и контрольную сумму файла.

8. Повторите сдачу под учётной записью второго координатора. Затем от имени преподавателя вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=openReview`. Проверьте `counts.submitted` и `blockers`. Для каждой несданной работы возвращаются `MISSING_WORK`, ID и команда.

9. Когда `canProceed` равно `true`, передайте `cycle.version` в поле `expectedVersion` запроса `POST /api/v1/cycles/{cycleId}/open-review`. Этап изменится на `review`. У каждой работы появится `reviewVersionId`, а у исходного PDF — `isReviewVersion: true`. Теперь назначенный рецензент может открыть работу и файл через запросы из пункта 7.

10. Войдите под учётной записью назначенного рецензента. В обзоре цикла найдите работу с действием `completeReview` и откройте `GET /api/v1/entries/{entryId}/review`. Сверьте PDF по `reviewVersion.id` с критериями `criteria`. Для рецензии без замечаний передайте `entry.version` в поле `expectedVersion` и `noRemarks: true` в теле запроса `POST /api/v1/entries/{entryId}/review/complete` до срока рецензирования. Проверьте `noRemarks: true` и `completedAt`. Повторите проверку под учётной записью второго рецензента.

11. От имени преподавателя вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=openRework`. Пока хотя бы одна рецензия не завершена, в `blockers` будет `MISSING_REVIEW`. При `canProceed: true` передайте `cycle.version` в поле `expectedVersion` запроса `POST /api/v1/cycles/{cycleId}/open-rework`.

12. На этапе доработки преподаватель видит предварительную сводку в `GET /api/v1/cycles/{cycleId}/result`. Вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=close`. Используйте полученную `cycle.version` как `expectedVersion` в `POST /api/v1/cycles/{cycleId}/close`. Повторите запрос сводки. После закрытия заполнено `closedAt`, участникам доступны итоги по видимым им работам. При двух рецензиях без замечаний у преподавателя `counts.reviewsCompleted` равно 2, `counts.remarks` равно 0.

### Проверка через PowerShell

Для автоматической проверки того же сценария запустите [Invoke-ReviewDemo.ps1](scripts/Invoke-ReviewDemo.ps1) в консоли с сессиями. Нужен уже запущенный локальный API с чистой демобазой. Подставьте путь к небольшому читаемому PDF. Сценарий сдаёт его от обеих команд, завершает обе рецензии, закрывает цикл и сверяет итог и оба файла через HTTP.

```powershell
$demo = Join-Path $solution 'scripts\Invoke-ReviewDemo.ps1'
$receipt = & $demo -BaseUrl $baseUrl -Tokens $tokens -PdfPath 'D:\samples\report.pdf'
$receipt | ConvertTo-Json -Depth 4
```

В результате остаются только ID цикла, ID обеих работ и закреплённых версий, SHA-256 полученных PDF. Сценарий принимает только локальный адрес без пути, редиректы и прокси отключены. Он не очищает данные. Если цикл уже создан, продолжите в Scalar. Для проверки восстановления после ручного прохождения сохраните в `$receipt` объект с полями `CycleId` и `Versions`. В `Versions` нужны два объекта с `EntryId` и `VersionId` из `entries[].id` и `entries[].reviewVersionId` итоговой сводки и `Sha256` из `(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash` для исходного файла каждой команды.

### Очередь работ и замечаний

`GET /api/v1/cycles/{cycleId}/queue` возвращает работы, карточки которых сейчас доступны пользователю. В `entries[].entry` указаны команда, роли и действия. В `remarks` для каждой работы есть номер замечания, проблема, состояние, исполнитель и срок. По `remarks[].id` откройте `GET /api/v1/remarks/{remarkId}`. Пустой список замечаний сам по себе не означает завершения проверки. После явного завершения заполнено `completedAt`, а `noRemarks` показывает, были ли замечания. До этого оба поля равны `null`.

Фильтры `teamId` и `reviewState` выбирают команду авторов и состояние рецензии. Например, `?reviewState=completedWithoutRemarks` показывает завершённые проверки без замечаний. Фильтры `state` и `overdue` оставляют только подходящие замечания и работы с совпадениями. Нумерация внутри работы и полное число замечаний `entry.remarkCount` сохраняются.

Запрос `?state=accepted&overdue=true` выбирает принятые замечания, у которых истёк срок исполнителя `dueAt`. При этом этап `cycle.state` может ещё идти. Его срок возвращается в `nextDueAt`. Прекращённые задачи сохраняют сведения об исполнителе и сроке с `taskActive=false` и `isOverdue=false`.

### Журнал цикла

Вызовите `GET /api/v1/cycles/{cycleId}/history`. Преподаватель видит журнал с черновика, участник — события своей работы с запуска, рецензент — события назначенной работы после закрепления версии. При каждом чтении, в том числе после завершения или отмены, проверяются действующие права.

Для истории работы с замечаниями передайте `entryId` из `entries[].entry.id` очереди. Для одного замечания укажите `remarkId` из `remarks[].id`. Если переданы оба фильтра, замечание должно принадлежать указанной работе. При нарушении связи или отсутствии доступа к объекту сервер вернёт `404`.

События в `items` упорядочены по возрастанию `createdAt` и `id`. Поле `actor` показывает автора, `action` — действие. Для публикации и уточнения доступен `text`, для переназначения задачи — прежние и новые исполнитель и срок в `previousUser`, `currentUser`, `previousDueAt` и `dueAt`. Решения по исправлениям связаны с `attemptId` и `workVersionId`. Причины замены ролей и продления этапов видит преподаватель. Пропуски работ и рецензий отображаются в истории соответствующей работы. В журнал не попадают несданные загрузки и внутренние данные хранилища.

### Входящие уведомления

`GET /api/v1/cycles/{cycleId}/notifications` формирует `items` из доступных событий в порядке убывания `createdAt` и `id`. Каждое чтение учитывает действующее членство, назначения и доступ к карточкам. Свои действия исключены. Одно событие даёт одно сообщение, даже если получатель совмещает роли. В `target` указан переход к циклу (`cycle`), работе (`entry`, `entryId`), замечанию (`remark`, `remarkId`) или итогу (`result`).

| Событие | Получатели |
| --- | --- |
| Открытие этапа, продление, завершение или отмена | Все с доступом к циклу |
| Сдача версии, пропуск, исключение или отзыв замечания | Преподаватель, команда авторов и действующий рецензент после закрепления версии |
| Завершение рецензии, публикация или уточнение замечания | Преподаватель и команда авторов |
| Замена координатора или рецензента | Новый обладатель роли, пока назначение действует и доступна работа |
| Принятие замечания, смена исполнителя или срока | Адресат назначения, пока задача закреплена за ним |
| Возражение | Преподаватель и рецензент |
| Решение спора | Координатор, рецензент и назначенный этим решением исполнитель, если он ещё ведёт задачу |
| Предъявление исправления | Преподаватель, рецензент и координатор |
| Возврат или подтверждение исправления | Преподаватель, координатор и исполнитель этой задачи |

После замены роли бывшему координатору или исполнителю остаются сообщения, доступные по его другим ролям. Причины замены, тексты споров и внутренние сведения аудита в ленту не входят.

### Пропуск работы или рецензии

До или после окончания срока текущего этапа преподаватель может оформить пропуск. При проверке готовности `openReview` выберите препятствие `MISSING_WORK` с типом `work`, при `openRework` — `MISSING_REVIEW` с типом `review`. В `POST /api/v1/cycles/{cycleId}/exceptions` передайте `cycle.version` в `expectedVersion`, поля `targetType` и `targetId` из препятствия и основание в `reason`. Для обоих типов `targetId` равен ID работы. Ответ содержит актуальную готовность. Каждый этап преподаватель открывает отдельной командой с обновлённой версией цикла.

После пропуска работы сдача недоступна, `workExcluded` равно `true`, а `reviewVersionId` остаётся пустым. Для пропуска рецензии по этой же работе укажите второе основание. После него `reviewState` равно `excluded`, публиковать замечания и завершать эту рецензию нельзя. Ранее опубликованные замечания остаются в работе.

В `exceptions` проверки готовности и сводки видны оба основания. `counts.exceptions` учитывает каждый пропуск отдельно. Счётчики `submitted` и `reviewsCompleted` включают только реальные сдачи и завершения. Обычное закрытие цикла с исключениями блокируется с кодом `EXCEPTIONS_EXIST`.

### Завершение с исключениями

Если проверка `readiness?action=close` предлагает `closeWithExceptions`, от имени преподавателя вызовите `GET /api/v1/cycles/{cycleId}/readiness?action=closeWithExceptions`. На этапе доработки проверьте `canProceed`, прежние исключения в `exceptions` и список `openRemarks`. Для каждого замечания указаны команда, номер в работе, формулировка, состояние и версия. Отсутствующий или повреждённый закреплённый PDF блокирует оба способа закрытия.

Для `POST /api/v1/cycles/{cycleId}/close-with-exceptions` передайте `cycle.version` в `expectedVersion`. Соберите массив `exceptions` только по `openRemarks`. Для каждого замечания один раз передайте `remarkId`, его `version` в `expectedVersion` и отдельное основание в `reason`. Если оформлены только прежние пропуски, передайте пустой массив. При конфликте версии перечитайте готовность и проверьте основания. Если исключений нет, используйте обычное закрытие.

После сохранения `state` равно `completedWithExceptions`. Открытые замечания переходят в `excluded`, их задачи прекращаются. В `GET /api/v1/cycles/{cycleId}/result` доступны основания с `entryId`, командой и `remarkNumber` для замечаний. Счётчик `counts.exceptions` объединяет пропуски и исключённые замечания. Подтверждения и отклонения считаются отдельно. Права чтения и история попыток сохраняются.

### Отмена цикла

На сдаче, рецензировании или доработке преподаватель может отменить цикл, в том числе после истечения срока. Если в обзоре доступно действие `cancel`, вызовите `POST /api/v1/cycles/{cycleId}/cancel`. В `expectedVersion` передайте версию цикла, в `reason` — общую причину отмены от 1 до 2000 символов. Повтор с прежней версией вернёт `409 VERSION_CONFLICT`, с текущей — `409 TRANSITION_BLOCKED`. События и исключения не дублируются.

В `GET /api/v1/cycles/{cycleId}/result` проверьте `cycle.state=cancelled`, время отмены в `closedAt` и основание в `cancellationReason`. Открытые замечания получают статус `excluded` с этой причиной, задачи прекращаются. Прежние исключения, авторы, версии работ и решения сохраняются. Прерванная проверка закреплённой версии получает `reviewState=cancelled`. При отмене на сдаче рецензент не получает доступ к чужой работе. После отмены участникам доступно только чтение в пределах своих ролей.

### Продление срока этапа

Преподаватель может продлить текущий этап `submission`, `review` или `rework`, даже если его срок уже истёк. В `GET /api/v1/cycles/{cycleId}` проверьте `state` и `nextDueAt`. Для `POST /api/v1/cycles/{cycleId}/extensions` передайте `version` обзора в `expectedVersion`, основание в `reason` и новый срок с часовым смещением в `dueAt`. Дата должна быть в будущем и строго позже прежней. Сдача заканчивается раньше рецензирования, рецензирование — раньше доработки.

В ответе обновятся `deadlines`, `nextDueAt` и `version`. Преподаватель видит в `extensions` этап, прежний и новый сроки, автора, время и основание каждого продления. Сроки отдельных задач сохраняются. Этапы по-прежнему переключаются отдельной командой. При конфликте версий перечитайте обзор и проверьте текущий этап.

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

## Пробное восстановление и возврат к afc64b6

Сборка `afc64b6` поддерживает состояния цикла до отмены включительно. У неё последняя миграция `AddReviewExceptions`. Она не читает новые таблицы `local_accounts` и `auth_sessions`, не поддерживает локальные пароли, JWT, очередь, журнал и входящие. Этот сценарий проверяет только доступность учебных данных и PDF через демонстрационные сессии на отдельной копии. Для возврата авторизации старая сборка не подходит. Не понижайте схему рабочей БД, удаление новых таблиц приведёт к потере учётных данных.

### Согласованная копия

Сохраните `$receipt` из предыдущего сценария. Остановите API, дождитесь завершения запросов и убедитесь, что никто больше не меняет БД и каталог PDF. Держите запись остановленной до окончания обеих операций копирования. PostgreSQL должен продолжать работать. Каталог резервной копии должен быть закрыт для посторонних.

```powershell
Stop-Job $api
$backup = Join-Path $local ("backup-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $backup
$dump = Join-Path $backup 'review.dump'
$files = Join-Path $backup 'artifacts'
$proof = Join-Path $backup 'receipt.json'
pg_dump -U review_app -W -Fc -f $dump review_demo
Copy-Item -LiteralPath $pdfRoot -Destination $files -Recurse -Force
$receipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $proof -Encoding utf8
```

Для демонстрации ниже используется новая БД `review_restore` в этом же локальном кластере и отдельная копия файлов. Если имя занято, выберите другое во всех командах. При любой ошибке прервите проверку, не заменяя рабочие данные. Утилиты запрашивают пароль роли, указанной после `-U`.

```powershell
createdb -U postgres -W --owner=review_app --template=template0 review_restore
pg_restore -U review_app -W --single-transaction --no-owner --no-acl --dbname=review_restore $dump
```

### Проверка старой сборки

Понадобится Git и локальная история с коммитом `afc64b6`. Распакуйте его в новый закрытый каталог, соберите решение, скопируйте дерево файлов с сохранением ключей. Исходная рабочая копия останется на месте.

```powershell
$repo = Split-Path -Parent $solution
$archive = Join-Path $backup 'afc64b6.zip'
$prior = Join-Path $local ("check-" + [guid]::NewGuid().ToString('N'))
git -C $repo archive --format=zip --output=$archive afc64b6
Expand-Archive -LiteralPath $archive -DestinationPath $prior
$oldSolution = Join-Path $prior 'joint-learning-module'
$oldWeb = Join-Path $oldSolution 'joint-learning-module'
$oldSln = Join-Path $oldSolution 'joint-learning-module.slnx'
dotnet restore $oldSln
dotnet build $oldSln --no-restore
$oldFiles = Join-Path $oldWeb 'App_Data\artifacts'
if (Test-Path -LiteralPath $oldFiles) { throw 'Нужен новый каталог для проверки.' }
$null = [IO.Directory]::CreateDirectory((Split-Path -Parent $oldFiles))
Copy-Item -LiteralPath $files -Destination $oldFiles -Recurse -Force

$db['Database'] = 'review_restore'
$env:ConnectionStrings__Review = $db.get_ConnectionString()
$oldUrl = 'http://127.0.0.1:5043'
$oldApi = Start-ReviewApi $oldWeb $oldUrl
```

Проверьте `Receive-Job $oldApi -Keep`. Когда появится `Now listening`, запустите сценарий из текущего решения в режиме чтения. Используйте действующую сессию преподавателя. Если срок истёк, перед запуском старой сборки повторите блок генерации сессий без запуска основной.

```powershell
$demo = Join-Path $solution 'scripts\Invoke-ReviewDemo.ps1'
$saved = Get-Content -LiteralPath $proof -Raw -Encoding utf8 | ConvertFrom-Json
& $demo -BaseUrl $oldUrl -Tokens $tokens -Receipt $saved
```

Проверка вызывает только `GET /api/v1/cycles/{cycleId}/result` и `GET /api/v1/versions/{versionId}/file`. Успешный ответ подтверждает состояние `completed`, две работы, две завершённые рецензии без замечаний и совпадение ID закреплённых версий. SHA-256 рассчитывается по реально полученным байтам каждого PDF и сравнивается с сохранённым значением. При расхождении проверьте соответствие дампа и тома, права чтения и выбранную БД. До устранения расхождений возврат небезопасен.

Завершите проверку и верните в консоли исходное подключение. Для продолжения работы можно снова выполнить `$api = Start-ReviewApi $web $baseUrl` без заполнения демоданных. По окончании локальной работы остановите API и созданный для демо кластер, закройте консоль с временными сессиями.

```powershell
Stop-Job $oldApi
$db['Database'] = 'review_demo'
$env:ConnectionStrings__Review = $db.get_ConnectionString()
```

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

`dotnet test --no-build` после сборки решения по умолчанию создаёт изолированные SQLite в памяти и поднимает Kestrel на случайных локальных портах. Для прогона на PostgreSQL используйте отдельную роль `review_test` с правом CREATEDB и строку подключения к служебной базе тестового сервера. Каждый тест создаёт БД со случайным именем `review_test_*`, применяет миграции и удаляет только эту БД. Строка подключения приложения в тестах не используется.

```powershell
# Один раз в локальном тестовом кластере
createuser -U postgres -W --pwprompt --no-superuser --createdb --no-createrole review_test
$testDb = [System.Data.Common.DbConnectionStringBuilder]::new()
$testDb['Host'] = $env:PGHOST
$testDb['Port'] = $env:PGPORT
$testDb['Database'] = 'postgres'
$testDb['Username'] = 'review_test'
$testDb['Password'] = Read-Host 'Пароль review_test' -MaskInput
$env:REVIEW_TEST_POSTGRES = $testDb.get_ConnectionString()
try { dotnet test --no-build } finally { $env:REVIEW_TEST_POSTGRES = $null }
```
