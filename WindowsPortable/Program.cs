using Microsoft.AspNetCore.Components.WebAssembly.Server;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;

namespace Pallamano.WindowsPortable;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var root = AppContext.BaseDirectory;
        var archiveDirectory = Path.Combine(root, "Archivi");
        var backupDirectory = Path.Combine(root, "Backup");
        Directory.CreateDirectory(archiveDirectory);
        Directory.CreateDirectory(backupDirectory);

        var databasePath = Path.Combine(archiveDirectory, "Archivio_Pallamano.db");
        InitializeDatabaseAsync(databasePath).GetAwaiter().GetResult();
        CreateStartupBackupAsync(databasePath, backupDirectory).GetAwaiter().GetResult();

        // Il server ASP.NET viene creato e avviato su un thread MTA separato.
        // Il thread principale resta STA per tutta la vita di WinForms/WebView2.
        var host = Task.Run(() => StartLocalServerAsync(root, databasePath)).GetAwaiter().GetResult();

        try
        {
            Application.Run(new MainForm(host.Address));
        }
        finally
        {
            // Crea una copia anche alla chiusura: conserva le ultime modifiche
            // effettuate durante la sessione, senza impedire l'uscita in caso di errore.
            try
            {
                CreateStartupBackupAsync(databasePath, backupDirectory).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(
                        Path.Combine(root, "backup-chiusura.log"),
                        $"Backup finale non riuscito: {DateTimeOffset.Now:O}{Environment.NewLine}{ex}");
                }
                catch { }
            }

            Task.Run(async () =>
            {
                await host.App.StopAsync();
                await host.App.DisposeAsync();
            }).GetAwaiter().GetResult();
        }
    }

    private static async Task<(WebApplication App, string Address)> StartLocalServerAsync(string root, string databasePath)
    {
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
        await app.StartAsync();

        var server = app.Services.GetRequiredService<IServer>();
        var address = server.Features.Get<IServerAddressesFeature>()?.Addresses
            .FirstOrDefault(x => x.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Impossibile avviare il server locale.");

        return (app, address);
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

    private static async Task CreateStartupBackupAsync(string databasePath, string backupDirectory)
    {
        if (!File.Exists(databasePath)) return;

        // Non copiare direttamente il file .db: con WAL attivo parte dei dati
        // potrebbe trovarsi ancora nel file -wal. BackupDatabase produce una
        // copia SQLite coerente anche quando il database è in modalità WAL.
        await using var source = new SqliteConnection($"Data Source={databasePath}");
        await source.OpenAsync();

        await using (var check = source.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM ArchiveValues";
            var count = Convert.ToInt64(await check.ExecuteScalarAsync());
            if (count == 0) return;
        }

        var name = $"Archivio_Pallamano_{DateTime.Now:yyyyMMdd_HHmmss}.db";
        var backupPath = Path.Combine(backupDirectory, name);
        await using var destination = new SqliteConnection($"Data Source={backupPath}");
        await destination.OpenAsync();
        source.BackupDatabase(destination);
    }
}
