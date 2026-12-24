using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using XboxMetroLauncher.Models;
using XboxMetroLauncher.Services;
using Xunit;

namespace DashX360.Tests;

public sealed class GameLibraryPersistenceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "DashX360.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task LibraryLoaderKeepsValidRowsWhenOneEntryIsMalformed()
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, "library.json");
        const string original = """
        {
          "Games": [
            { "Title": "Valid Game", "Genre": "Action", "LaunchType": "Exe" },
            { "Title": "Broken Game", "ReviewCount": "not-a-number" }
          ],
          "LibraryPaths": ["C:\\Games"]
        }
        """;
        await File.WriteAllTextAsync(path, original);

        JsonGameLibraryService service = new JsonGameLibraryService(
            new JsonStore(_root), _root);

        GameLibrary library = await service.LoadAsync();

        Assert.Single(library.Games);
        Assert.Equal("Valid Game", library.Games[0].Title);
        Assert.Equal("Action", library.Games[0].Genre);
        Assert.Single(library.LibraryPaths);
        Assert.Equal(original, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task JsonStoreKeepsPreviousValidFileAsBackupAndPreservesItOnRecoverySave()
    {
        Directory.CreateDirectory(_root);
        JsonStore store = new JsonStore(_root);

        await store.WriteAsync("settings.json", new TestSettings { Value = 1 });
        await store.WriteAsync("settings.json", new TestSettings { Value = 2 });

        TestSettings? current = await store.ReadAsync<TestSettings>("settings.json");
        TestSettings? backup = JsonSerializer.Deserialize<TestSettings>(
            await File.ReadAllTextAsync(Path.Combine(_root, "settings.json.bak")));

        Assert.NotNull(current);
        Assert.NotNull(backup);
        Assert.Equal(2, current.Value);
        Assert.Equal(1, backup.Value);

        await File.WriteAllTextAsync(Path.Combine(_root, "settings.json"), "{ invalid");
        TestSettings? recovered = await store.ReadAsync<TestSettings>("settings.json");
        Assert.NotNull(recovered);
        Assert.Equal(1, recovered.Value);

        // Saving after recovery must not replace the known-good backup with the
        // corrupted primary file that existed before the save.
        await store.WriteAsync("settings.json", new TestSettings { Value = 3 });
        TestSettings? retainedBackup = JsonSerializer.Deserialize<TestSettings>(
            await File.ReadAllTextAsync(Path.Combine(_root, "settings.json.bak")));
        Assert.NotNull(retainedBackup);
        Assert.Equal(1, retainedBackup.Value);

        TestSettings? latest = await store.ReadAsync<TestSettings>("settings.json");
        Assert.NotNull(latest);
        Assert.Equal(3, latest.Value);
    }

    [Fact]
    public async Task LibraryLoaderFallsBackToLastKnownGoodBackupWhenPrimaryJsonIsBroken()
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, "library.json");
        await File.WriteAllTextAsync(path, "{ invalid");
        await File.WriteAllTextAsync(
            path + ".bak",
            """{"Games":[{"Title":"Recovered game","Genre":"RPG"}]}""");

        JsonGameLibraryService service = new JsonGameLibraryService(
            new JsonStore(_root), _root);

        GameLibrary library = await service.LoadAsync();

        Assert.Single(library.Games);
        Assert.Equal("Recovered game", library.Games[0].Title);
        Assert.Equal("RPG", library.Games[0].Genre);
    }

    [Fact]
    public async Task JsonStoreRejectsPathsOutsideItsRoot()
    {
        Directory.CreateDirectory(_root);
        JsonStore store = new JsonStore(_root);

        await Assert.ThrowsAsync<ArgumentException>(
            () => store.WriteAsync("../outside.json", new TestSettings { Value = 1 }));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of isolated test data.
        }
    }

    public sealed class TestSettings
    {
        public int Value { get; set; }
    }
}
