using Microsoft.AspNetCore.Components.WebAssembly.Server;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;

namespace Pallamano.WindowsPortable;

internal static class Program
{
    [STAThread]
    private static async Task Main()
    {
        ApplicationConfiguration.Initialize();

        var root = AppContext.BaseDirectory;
        var archiveDirectory = Path.Combine(root, "Archivi");
        var backupDirectory = Path.Combine(root, "Backup");
        Directory.CreateDirectory(archiveDirectory);
        Directory.CreateDirectory(backupDirectory);

        var databasePath = Path.Combine(archiveDirectory, "Archivio_Pallamano.db");
        CreateStartupBackup(databasePath, backupDirectory);
        await InitializeDatabaseAsync(databasePath);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [],
            ContentRootPath = root,
            WebRootPath = "wwwroot"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        var app = builder.Build();
        app.UseBlazorFrameworkFiles();
        app.UseStaticFiles();

        app.MapGet("/api/archive/{key}", async (string key) =>
        {
            if (!IsAllowedArchiveKey(key)) return Results.BadRequest();
            await using var connection = new SqliteConnection($"Data Source={databasePath}");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT value FROM ArchiveValues WHERE key = $key";
            command.Parameters.AddWithValue("$key", key);
            var value = await command.ExecuteScalarAsync();
            return value is string json ? Results.Text(json, "application/json") : Results.NoContent();
        });

        app.MapPut("/api/archive/{key}", async (string key, HttpRequest request) =>
        {
            if (!IsAllowedArchiveKey(key)) return Results.BadRequest();
            using var reader = new StreamReader(request.Body);
            var value = await reader.ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(value)) return Results.BadRequest();
            await using var connection = new SqliteConnection($"Data Source={databasePath}");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO ArchiveValues(key, value, updated_utc)
                VALUES($key, $value, $updated)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_utc = excluded.updated_utc;
                """;
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$value", value);
            command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O"));
            await command.ExecuteNonQueryAsync();
            return Results.Ok();
        });

        app.MapFallbackToFile("index.html");

        try
        {
            await app.StartAsync();
            var server = app.Services.GetRequiredService<IServer>();
            var address = server.Features.Get<IServerAddressesFeature>()?.Addresses
                .FirstOrDefault(x => x.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("Impossibile avviare il server locale.");
            Application.Run(new MainForm(address));
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static bool IsAllowedArchiveKey(string key) =>
        key is "refertoPallamanoArchiveV1" or "refertoPallamanoArchiveBackupV1";

    private static async Task InitializeDatabaseAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA foreign_keys=ON;
            CREATE TABLE IF NOT EXISTS ArchiveValues (
                key TEXT PRIMARY KEY NOT NULL,
                value TEXT NOT NULL,
                updated_utc TEXT NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync();
    }

    private static void CreateStartupBackup(string databasePath, string backupDirectory)
    {
        if (!File.Exists(databasePath)) return;
        var name = $"Archivio_Pallamano_{DateTime.Now:yyyyMMdd_HHmmss}.db";
        File.Copy(databasePath, Path.Combine(backupDirectory, name), overwrite: false);
    }
}
