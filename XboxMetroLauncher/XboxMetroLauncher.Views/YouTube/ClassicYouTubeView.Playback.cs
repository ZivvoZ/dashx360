using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows;
using System;
using XboxMetroLauncher.Input;
using XboxMetroLauncher.Services;

namespace XboxMetroLauncher.Views;

public partial class ClassicYouTubeView
{
    private async Task PlayVideoAsync(YouTubeVideo video)
    {
        if (_disposed || _player != null)
            return;

        if (video.MadeForKids != false)
        {
            _dashboard.ShowDashboardToast("YouTube", "Playback unavailable for this video");
            return;
        }

        var player = new WebView2CompositionControl
        {
            CreationProperties = new CoreWebView2CreationProperties
            {
                ProfileName = "ClassicYouTube"
            }
        };
        _player = player;

        try
        {
            SetPlayerControls(false);
            _playingVideo = video;
            PlayingTitle.Text = video.Title;
            PlayerInfo.Text = $"{video.ChannelTitle} | {video.PublishedAt:yyyy-MM-dd} | {video.DurationText}";
            PlayerProgress.Value = 0;
            PlayerProgress.Maximum = 1;
            PlayerTime.Text = "0:00";
            PlayerDuration.Text = video.DurationText;
            PlayerStatus.Text = "Loading...";

            BrowserCanvas.Visibility = Visibility.Collapsed;
            PlayerPanel.Visibility = Visibility.Visible;
            PlayerHost.Content = player;

            await player.EnsureCoreWebView2Async();

            if (_disposed || !ReferenceEquals(_player, player))
                return;

            CoreWebView2 core = player.CoreWebView2
                ?? throw new InvalidOperationException("Player initialization failed.");

            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;

            string playerFolder = Path.Combine(
                AppContext.BaseDirectory, "Assets", "YouTube", "Player");

            core.SetVirtualHostNameToFolderMapping(
                "dashx360.test", playerFolder,
                CoreWebView2HostResourceAccessKind.Deny);

            core.WebMessageReceived += Player_OnWebMessageReceived;
            await core.Profile.SetPermissionStateAsync(
                CoreWebView2PermissionKind.Autoplay,
                "https://dashx360.test",
                CoreWebView2PermissionState.Allow);

            if (_disposed || !ReferenceEquals(_player, player))
                return;

            await core.Profile.SetPermissionStateAsync(
                CoreWebView2PermissionKind.Autoplay,
                "https://www.youtube.com",
                CoreWebView2PermissionState.Allow);

            if (_disposed || !ReferenceEquals(_player, player))
                return;

            core.Navigate("https://dashx360.test/index.html?v=" +
                Uri.EscapeDataString(video.Id));
        }
        catch (Exception exception)
        {
            if (!ReferenceEquals(_player, player))
                return;

            App.LogException(exception, nameof(PlayVideoAsync));
            ClosePlayer();
            _dashboard.ShowDashboardToast("YouTube", "Could not open video");
        }
    }

    private void SetPlayerControls(bool visible)
    {
        PlayerChrome.Visibility = visible
            ? Visibility.Visible
            : Visibility.Collapsed;

        PlayerHost.Width = visible ? 640 : 1280;
        PlayerHost.Height = visible ? 360 : 720;

        PlayerInfo.Visibility = Visibility.Collapsed;

        if (visible)
        {
            PlayerMenu.SelectedIndex = 0;
            Focus();
        }
        PlayerHost.Margin = visible
            ? new Thickness(0, 88, 0, 0)
            : new Thickness(0);
    }

    private void HandlePlaybackInput(DashboardInputAction action)
    {
        switch (action)
        {
            case DashboardInputAction.Back:
                _audio.Play("back");

                if (PlayerChrome.Visibility == Visibility.Visible)
                    SetPlayerControls(false);
                else
                    ClosePlayer();

                break;
            case DashboardInputAction.Activate:
                if (PlayerStatus.Text == "Press A to play")
                    SendPlayerCommand("toggle");
                else if (PlayerChrome.Visibility == Visibility.Collapsed)
                    SetPlayerControls(true);
                else
                    ActivatePlayerMenu();

                break;
            case DashboardInputAction.MoveLeft:
            case DashboardInputAction.MoveRight:
                int direction = action == DashboardInputAction.MoveLeft ? -1 : 1;

                if (PlayerChrome.Visibility == Visibility.Visible)
                {
                    int target = PlayerMenu.SelectedIndex + direction;

                    if (target >= 0 && target < PlayerMenu.Items.Count)
                    {
                        PlayerMenu.SelectedIndex = target;
                        _audio.Play("focus");
                    }
                }
                else
                {
                    SendPlayerCommand(direction < 0 ? "rewind" : "forward");
                }

                break;
            case DashboardInputAction.Details:
                SendPlayerCommand("toggle");
                break;
            case DashboardInputAction.MoveUp:
                SendPlayerCommand("volumeUp");
                break;
            case DashboardInputAction.MoveDown:
                SendPlayerCommand("volumeDown");
                break;
            case DashboardInputAction.Search:
                SendPlayerCommand("controls");
                break;
        }
    }

    private void ActivatePlayerMenu()
    {
        if (_playingVideo is not YouTubeVideo video)
            return;

        _audio.Play("select");

        switch (PlayerMenu.SelectedIndex)
        {
            case 0:
                _dashboard.ShowDashboardToast("Related Videos", "Unavailable");
                break;
            case 1:
                if (_loading)
                    return;

                ClosePlayer();

                if (_activeCategory?.ChannelId != video.ChannelId)
                {
                    _ = OpenCategoryAsync(new VideoCategory(
                        video.ChannelTitle,
                        null,
                        Query: string.Empty,
                        Order: "date",
                        ChannelId: video.ChannelId));
                }

                break;
            case 2:
            case 3:
            case 4:
            case 5:
                if (PlayerMenu.SelectedItem is ListBoxItem item)
                {
                    _dashboard.ShowDashboardToast(
                        item.Tag as string ?? "YouTube",
                        "Sign-in unavailable");
                }

                break;
            case 6:
                PlayerInfo.Visibility = PlayerInfo.Visibility == Visibility.Visible
                    ? Visibility.Collapsed
                    : Visibility.Visible;
                break;
        }
    }

    private void PlayerMenu_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(PlayerMenu, source) is ListBoxItem item)
        {
            PlayerMenu.SelectedItem = item;
            ActivatePlayerMenu();
            e.Handled = true;
        }
    }

    private void SendPlayerCommand(string command)
    {
        if (_player?.CoreWebView2 is not CoreWebView2 core)
            return;

        if (!core.Source.StartsWith("https://dashx360.test/index.html?", StringComparison.Ordinal))
            return;

        try
        {
            core.PostWebMessageAsString(command);
        }
        catch (InvalidOperationException exception)
        {
            App.LogException(exception, nameof(SendPlayerCommand));
        }
    }

    private void Player_OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_disposed || _player == null ||
            !ReferenceEquals(sender, _player.CoreWebView2) ||
            !Uri.TryCreate(e.Source, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host != "dashx360.test" ||
            !uri.IsDefaultPort ||
            uri.AbsolutePath != "/index.html")
            return;

        try
        {
            using JsonDocument document = JsonDocument.Parse(e.WebMessageAsJson);
            JsonElement state = document.RootElement;

            double current = state.GetProperty("current").GetDouble();
            double duration = state.GetProperty("duration").GetDouble();

            if (!double.IsFinite(current) || !double.IsFinite(duration) ||
                current < 0 || duration < 0 ||
                current >= TimeSpan.MaxValue.TotalSeconds ||
                duration >= TimeSpan.MaxValue.TotalSeconds)
                return;

            PlayerProgress.Maximum = Math.Max(1, duration);
            PlayerProgress.Value = Math.Clamp(current, 0, PlayerProgress.Maximum);

            PlayerTime.Text = YouTubeVideo.FormatDuration(TimeSpan.FromSeconds(current));
            PlayerDuration.Text = YouTubeVideo.FormatDuration(TimeSpan.FromSeconds(duration));

            string status = state.GetProperty("status").GetString() ?? string.Empty;

            if (status != PlayerStatus.Text &&
                (status.StartsWith("Playback error ", StringComparison.Ordinal) ||
                 status == "Could not initialize playback"))
            {
                _dashboard.ShowDashboardToast("YouTube", status);
            }

            PlayerStatus.Text = status;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            App.LogException(exception, nameof(Player_OnWebMessageReceived));
        }
    }

    private void ClosePlayer()
    {
        WebView2CompositionControl? player = _player;
        _player = null;
        _playingVideo = null;

        if (player?.CoreWebView2 is CoreWebView2 core)
        {
            core.WebMessageReceived -= Player_OnWebMessageReceived;

        }

        PlayerHost.Content = null;
        player?.Dispose();

        PlayerPanel.Visibility = Visibility.Collapsed;
        BrowserCanvas.Visibility = Visibility.Visible;

        if (!_disposed)
            Focus();
    }
}
