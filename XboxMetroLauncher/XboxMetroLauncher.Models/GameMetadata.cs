using System;
using System.Text.Json.Serialization;

namespace XboxMetroLauncher.Models;

public sealed class GameMetadata
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Title { get; set; } = string.Empty;

    public string EntryType { get; set; } = "Game";

    public string Source { get; set; } = string.Empty;

    public string LaunchType { get; set; } = "Exe";

    public string ExecutablePath { get; set; } = string.Empty;

    public string SteamAppId { get; set; } = string.Empty;

    public string InstallPath { get; set; } = string.Empty;

    public string LaunchCommand { get; set; } = string.Empty;

    public string Arguments { get; set; } = string.Empty;

    public string WorkingDirectory { get; set; } = string.Empty;

    public string CoverArtPath { get; set; } = string.Empty;

    public string HeaderImagePath { get; set; } = string.Empty;

    public string StoreScreenshotPath { get; set; } = string.Empty;

    public string BackgroundArtPath { get; set; } = string.Empty;

    public string LogoImagePath { get; set; } = string.Empty;

    public double CoverZoom { get; set; } = 1.0;

    public double CoverOffsetX { get; set; }

    public double CoverOffsetY { get; set; }

    public string Genre { get; set; } = string.Empty;

    public string Rating { get; set; } = string.Empty;

    public string MultiplayerInfo { get; set; } = string.Empty;

    public string CoOpInfo { get; set; } = string.Empty;

    public string StoreDescription { get; set; } = string.Empty;

    public double ReviewStarRating { get; set; }

    public int ReviewCount { get; set; }

    public string Platform { get; set; } = "PC";

    public bool IsFavorite { get; set; }

    public DateTimeOffset? LastPlayed { get; set; }

    public TimeSpan Playtime { get; set; }

    [JsonIgnore]
    public bool IsApplicationEntry =>
        string.Equals(EntryType, "App", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Genre, "App", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsSteamImported =>
        string.Equals(Source, "Steam", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(LaunchType, "Steam", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string EffectiveSource =>
        !string.IsNullOrWhiteSpace(Source)
            ? Source.Trim()
            : IsSteamImported ? "Steam" : "Manual";

    /// <summary>
    /// Normalizes persisted metadata and upgrades the legacy Genre="App" marker.
    /// Safe to call after deserialization, before serialization, and after import.
    /// </summary>
    public void Normalize()
    {
        Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id.Trim();
        Title ??= string.Empty;
        EntryType ??= string.Empty;
        Source ??= string.Empty;
        LaunchType = string.IsNullOrWhiteSpace(LaunchType) ? "Exe" : LaunchType.Trim();
        ExecutablePath ??= string.Empty;
        SteamAppId ??= string.Empty;
        InstallPath ??= string.Empty;
        LaunchCommand ??= string.Empty;
        Arguments ??= string.Empty;
        WorkingDirectory ??= string.Empty;
        CoverArtPath ??= string.Empty;
        HeaderImagePath ??= string.Empty;
        StoreScreenshotPath ??= string.Empty;
        BackgroundArtPath ??= string.Empty;
        LogoImagePath ??= string.Empty;
        Genre ??= string.Empty;
        Rating ??= string.Empty;
        MultiplayerInfo ??= string.Empty;
        CoOpInfo ??= string.Empty;
        StoreDescription ??= string.Empty;
        Platform = string.IsNullOrWhiteSpace(Platform) ? "PC" : Platform.Trim();

        // Older DashX360 builds stored the app/game classification in Genre.
        if (string.Equals(Genre, "App", StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(EntryType) ||
             string.Equals(EntryType, "Game", StringComparison.OrdinalIgnoreCase)))
        {
            EntryType = "App";
            Genre = string.Empty;
        }
        else if (string.IsNullOrWhiteSpace(EntryType))
        {
            EntryType = "Game";
        }

        EntryType = string.Equals(EntryType, "App", StringComparison.OrdinalIgnoreCase)
            ? "App"
            : "Game";

        if (string.IsNullOrWhiteSpace(Source))
        {
            if (IsSteamImported)
            {
                Source = "Steam";
            }
            else if (string.Equals(Genre, "Imported", StringComparison.OrdinalIgnoreCase))
            {
                Source = "Folder";
            }
            else
            {
                Source = "Manual";
            }
        }
        else
        {
            Source = Source.Trim();
        }

        // Older folder scans also used Genre as a source marker.
        if (string.Equals(Genre, "Imported", StringComparison.OrdinalIgnoreCase))
        {
            Genre = string.Empty;
        }

        CoverZoom = double.IsFinite(CoverZoom) && CoverZoom > 0
            ? Math.Clamp(CoverZoom, 0.1, 10.0)
            : 1.0;
        CoverOffsetX = double.IsFinite(CoverOffsetX) ? Math.Clamp(CoverOffsetX, -5.0, 5.0) : 0.0;
        CoverOffsetY = double.IsFinite(CoverOffsetY) ? Math.Clamp(CoverOffsetY, -5.0, 5.0) : 0.0;
        ReviewStarRating = double.IsFinite(ReviewStarRating)
            ? Math.Clamp(ReviewStarRating, 0.0, 5.0)
            : 0.0;
        ReviewCount = Math.Max(0, ReviewCount);

        if (Playtime < TimeSpan.Zero)
        {
            Playtime = TimeSpan.Zero;
        }
    }
}
