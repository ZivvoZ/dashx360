using System;
using System.Text.Json;
using XboxMetroLauncher.Models;
using Xunit;

namespace DashX360.Tests;

public sealed class GameMetadataTests
{
    [Fact]
    public void LegacyAppGenreMigratesToEntryTypeWithoutPollutingGenre()
    {
        GameMetadata game = JsonSerializer.Deserialize<GameMetadata>(
            """{"Title":"Calculator","Genre":"App"}""")!;

        game.Normalize();

        Assert.Equal("App", game.EntryType);
        Assert.Equal(string.Empty, game.Genre);
        Assert.True(game.IsApplicationEntry);
    }

    [Fact]
    public void RealGenreRemainsSeparateFromEntryType()
    {
        GameMetadata game = new GameMetadata
        {
            Title = "A game",
            EntryType = "Game",
            Genre = "Action"
        };

        game.Normalize();

        Assert.Equal("Game", game.EntryType);
        Assert.Equal("Action", game.Genre);
        Assert.False(game.IsApplicationEntry);
    }

    [Fact]
    public void SteamSourceIsIndependentFromGenre()
    {
        GameMetadata game = new GameMetadata
        {
            Title = "A game",
            LaunchType = "Steam",
            Genre = "Action"
        };

        game.Normalize();

        Assert.Equal("Steam", game.Source);
        Assert.True(game.IsSteamImported);
        Assert.Equal("Action", game.Genre);
    }

    [Fact]
    public void LegacyFolderImportMarkerMigratesOutOfGenre()
    {
        GameMetadata game = JsonSerializer.Deserialize<GameMetadata>(
            """{"Title":"Folder game","Genre":"Imported","LaunchType":"Exe"}""")!;

        game.Normalize();

        Assert.Equal("Folder", game.Source);
        Assert.Equal(string.Empty, game.Genre);
        Assert.Equal("Folder", game.EffectiveSource);
    }

    [Fact]
    public void LegacySteamImportMarkerTakesPrecedenceOverGenericImportedGenre()
    {
        GameMetadata game = JsonSerializer.Deserialize<GameMetadata>(
            """{"Title":"Steam game","Genre":"Imported","LaunchType":"Steam"}""")!;

        game.Normalize();

        Assert.Equal("Steam", game.Source);
        Assert.Equal(string.Empty, game.Genre);
    }

    [Fact]
    public void LegacySteamLaunchTypeProvidesSourceFallback()
    {
        GameMetadata game = new GameMetadata { LaunchType = "Steam" };

        Assert.Equal("Steam", game.EffectiveSource);
    }

    [Fact]
    public void NormalizeRepairsMissingStringsAndInvalidPresentationValues()
    {
        GameMetadata game = JsonSerializer.Deserialize<GameMetadata>(
            """{"Title":null,"ExecutablePath":null,"CoverZoom":-5,"CoverOffsetX":999,"ReviewStarRating":12,"ReviewCount":-4}""")!;

        game.Normalize();

        Assert.Equal(string.Empty, game.Title);
        Assert.Equal(string.Empty, game.ExecutablePath);
        Assert.Equal(1.0, game.CoverZoom);
        Assert.Equal(5.0, game.CoverOffsetX);
        Assert.Equal(5.0, game.ReviewStarRating);
        Assert.Equal(0, game.ReviewCount);
        Assert.False(string.IsNullOrWhiteSpace(game.Id));
    }

    [Fact]
    public void ComputedPropertiesAreNotSerialized()
    {
        GameMetadata game = new GameMetadata { Title = "Serialization test" };
        string json = JsonSerializer.Serialize(game);

        Assert.DoesNotContain("IsApplicationEntry", json);
        Assert.DoesNotContain("IsSteamImported", json);
        Assert.DoesNotContain("EffectiveSource", json);
    }
}
