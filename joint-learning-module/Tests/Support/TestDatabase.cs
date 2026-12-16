using Data;
using Data.Seeding;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Tests.Support;

internal sealed class TestDatabase : IAsyncDisposable
{
    private readonly string name = $"review_test_{Guid.NewGuid():N}";
    private readonly string? admin = Environment.GetEnvironmentVariable("REVIEW_TEST_POSTGRES");
    private readonly SqliteConnection sqlite = new(
        $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False");

    public void Configure(DbContextOptionsBuilder options)
    {
        if (string.IsNullOrEmpty(admin))
            options.UseSqlite(sqlite.ConnectionString);
        else
            options.UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name, Pooling = false }.ToString());
    }

    public ReviewDb Open()
    {
        var builder = new DbContextOptionsBuilder<ReviewDb>();
        Configure(builder);
        return new ReviewDb(builder.Options);
    }

    public static async Task<TestDatabase> CreateAsync()
    {
        var database = new TestDatabase();
        if (string.IsNullOrEmpty(database.admin))
            await database.sqlite.OpenAsync();
        else
            await database.ExecuteAdminAsync($"CREATE DATABASE {database.name}");

        try
        {
            await using var db = database.Open();
            if (db.Database.IsNpgsql())
                await db.Database.MigrateAsync();
            else
                await db.Database.EnsureCreatedAsync();

            await DemoData.SeedAsync(db);
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    private async Task ExecuteAdminAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(admin);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await sqlite.DisposeAsync();
        if (!string.IsNullOrEmpty(admin))
            await ExecuteAdminAsync($"DROP DATABASE {name}");
    }
}
