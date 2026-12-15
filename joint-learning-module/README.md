# Рецензия и доработка

Для запуска нужны SDK .NET 10, PostgreSQL и dotnet-ef 10. Выполняйте команды из папки с файлом .slnx. Создайте пустую локальную БД и задайте строку подключения в переменной окружения `ConnectionStrings__Review`. Не добавляйте пароль в Git.

```powershell
dotnet restore
dotnet ef database update --project Data --startup-project joint-learning-module
dotnet run --project joint-learning-module --launch-profile http -- --SeedDemo=true
```

В Development флаг `SeedDemo` один раз добавляет преподавателя, «Орбиту», «Вектор» и задание 03. Для обычного запуска опустите флаг. Миграции применяются отдельно. Документация доступна в Development и на закрытом стенде Testing по адресам [Scalar](http://localhost:5042/scalar) и [OpenAPI](http://localhost:5042/openapi/v1.json).

## Проверка

`dotnet test` по умолчанию создаёт изолированные SQLite в памяти и поднимает Kestrel на случайных локальных портах. Для прогона на PostgreSQL задайте `REVIEW_TEST_POSTGRES` строкой подключения к служебной базе тестового сервера, например `Host=localhost;Database=postgres;Username=review_test`. Нужны права CREATEDB. Каждый тест создаёт БД со случайным именем review_test_*, применяет миграции и удаляет только эту БД. Строка подключения приложения в тестах не используется.
