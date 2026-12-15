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

## Проверка

`dotnet test` по умолчанию создаёт изолированные SQLite в памяти и поднимает Kestrel на случайных локальных портах. Для прогона на PostgreSQL задайте `REVIEW_TEST_POSTGRES` строкой подключения к служебной базе тестового сервера, например `Host=localhost;Database=postgres;Username=review_test`. Нужны права CREATEDB. Каждый тест создаёт БД со случайным именем review_test_*, применяет миграции и удаляет только эту БД. Строка подключения приложения в тестах не используется.
