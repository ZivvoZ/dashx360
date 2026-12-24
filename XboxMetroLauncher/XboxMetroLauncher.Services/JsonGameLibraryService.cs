using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using XboxMetroLauncher.Models;
using XboxMetroLauncher.Utilities;

namespace XboxMetroLauncher.Services;

public sealed class JsonGameLibraryService : IGameLibraryService
{
    private const string LibraryFileName = "library.json";

    private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly IJsonStore _store;
    private readonly string _libraryPath;

    public JsonGameLibraryService(IJsonStore store, string? userDataFolder = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        string root = string.IsNullOrWhiteSpace(userDataFolder)
            ? AppPaths.UserDataFolder
            : Path.GetFullPath(userDataFolder);
        _libraryPath = Path.Combine(root, LibraryFileName);
    }

    public async Task<GameLibrary> LoadAsync(CancellationToken cancellationToken = default)
    {
        GameLibrary? gameLibrary;
        try
        {
            gameLibrary = await ReadLibraryFileAsync(_libraryPath, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            Trace.TraceWarning($"DashX360 library JSON is invalid: {exception.Message}");
            string backupPath = _libraryPath + ".bak";
            if (File.Exists(backupPath))
            {
                try
                {
                    gameLibrary = await ReadLibraryFileAsync(backupPath, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (JsonException backupException)
                {
                    Trace.TraceWarning($"DashX360 library backup is invalid: {backupException.Message}");
                    gameLibrary = null;
                }
            }
            else
            {
                gameLibrary = null;
            }

            if (gameLibrary == null)
            {
                // Keep the damaged source file in place; a later user save will first
                // preserve it as .bak through JsonStore before replacing it.
                return new GameLibrary();
            }
        }

        if (gameLibrary != null)
        {
            NormalizeLibrary(gameLibrary);
            return gameLibrary;
        }

        string seedPath = AppPaths.FindFile(Path.Combine("Data", "library.seed.json"));
        if (File.Exists(seedPath))
        {
            GameLibrary? seeded = await ReadLibraryFileAsync(seedPath, cancellationToken)
                .ConfigureAwait(false);

            if (seeded != null)
            {
                NormalizeLibrary(seeded);
                await SaveAsync(seeded, cancellationToken).ConfigureAwait(false);
                return seeded;
            }
        }

        return new GameLibrary();
    }

    public Task SaveAsync(GameLibrary library, CancellationToken cancellationToken = default)
    {
        if (library == null)
        {
            throw new ArgumentNullException(nameof(library));
        }

        NormalizeLibrary(library);
        return _store.WriteAsync(LibraryFileName, library, cancellationToken);
    }

    private static async Task<GameLibrary?> ReadLibraryFileAsync(
        string path,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        await using FileStream stream = File.OpenRead(path);
        using JsonDocument document = await JsonDocument.ParseAsync(
            stream,
            new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            },
            cancellationToken).ConfigureAwait(false);

        JsonElement root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Array)
        {
            List<GameMetadata>? games = ReadGamesArray(root);
            if (games == null)
            {
                throw new JsonException("The game library array contains no readable entries.");
            }
            return new GameLibrary { Games = games };
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The game library root must be an object or array.");
        }

        if (!TryGetPropertyIgnoreCase(root, "Games", out JsonElement gamesElement))
        {
            return new GameLibrary();
        }

        if (gamesElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The game library Games property must be an array.");
        }

        List<GameMetadata>? parsedGames = ReadGamesArray(gamesElement);
        if (parsedGames == null)
        {
            throw new JsonException("The game library contains no readable game entries.");
        }

        return new GameLibrary
        {
            Games = parsedGames,
            LibraryPaths = TryGetPropertyIgnoreCase(root, "LibraryPaths", out JsonElement pathsElement)
                ? ReadStringArray(pathsElement)
                : new List<string>()
        };
    }

    private static List<GameMetadata>? ReadGamesArray(JsonElement array)
    {
        List<GameMetadata> games = new List<GameMetadata>();
        int entryCount = 0;

        foreach (JsonElement entry in array.EnumerateArray())
        {
            entryCount++;
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }
            try
            {
                GameMetadata? game = entry.Deserialize<GameMetadata>(SerializerOptions);
                if (game == null || string.IsNullOrWhiteSpace(game.Title))
                {
                    continue;
                }

                game.Normalize();
                games.Add(game);
            }
            catch (Exception exception) when (
                exception is JsonException ||
                exception is NotSupportedException ||
                exception is FormatException ||
                exception is OverflowException ||
                exception is ArgumentException)
            {
                Trace.TraceWarning(
                    $"Skipped malformed DashX360 game-library entry {objectEntries}: {exception.Message}");
            }
        }

        return entryCount > 0 && games.Count == 0 ? null : games;
    }

    private static List<string> ReadStringArray(JsonElement element)
    {
        List<string> values = new List<string>();
        if (element.ValueKind != JsonValueKind.Array)
        {
            return values;
        }

        foreach (JsonElement item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                string? value = item.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    values.Add(value);
                }
            }
        }

        return values;
    }

    private static bool TryGetPropertyIgnoreCase(
        JsonElement element,
        string propertyName,
        out JsonElement value)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static void NormalizeLibrary(GameLibrary library)
    {
        library.LibraryPaths ??= new List<string>();
        library.Games ??= new List<GameMetadata>();

        for (int index = library.Games.Count - 1; index >= 0; index--)
        {
            GameMetadata? game = library.Games[index];
            if (game == null)
            {
                library.Games.RemoveAt(index);
                continue;
            }

            game.Normalize();
        }
    }

    public Task<IReadOnlyList<GameMetadata>> ScanFolderAsync(
        string folderPath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!Directory.Exists(folderPath))
        {
            return Task.FromResult((IReadOnlyList<GameMetadata>)Array.Empty<GameMetadata>());
        }

        HashSet<string> ignoredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "UnityCrashHandler64",
            "UnityCrashHandler32",
            "CrashReportClient",
            "unins000",
            "uninstall"
        };

        List<GameMetadata> results = new List<GameMetadata>();
        foreach (string path in Directory.EnumerateFiles(folderPath, "*.exe", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();

            string name = Path.GetFileNameWithoutExtension(path);
            if (ignoredNames.Contains(name))
            {
                continue;
            }

            GameMetadata game = new GameMetadata
            {
                Title = CleanTitle(name),
                LaunchType = "Exe",
                ExecutablePath = path,
                WorkingDirectory = Path.GetDirectoryName(path) ?? folderPath,
                Platform = "PC",
                Source = "Folder"
            };
            game.Normalize();
            results.Add(game);
        }

        return Task.FromResult((IReadOnlyList<GameMetadata>)results
            .OrderBy(game => game.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }

    private static string CleanTitle(string value)
    {
        return value.Replace("_", " ").Replace("-", " ").Trim();
    }
}
