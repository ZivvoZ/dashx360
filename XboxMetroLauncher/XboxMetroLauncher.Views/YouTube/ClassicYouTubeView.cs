using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Wpf;
using XboxMetroLauncher.Input;
using XboxMetroLauncher.Services;
using XboxMetroLauncher.ViewModels;

namespace XboxMetroLauncher.Views;

public partial class ClassicYouTubeView : UserControl, IDisposable
{
    private readonly YouTubeService _service;
    private readonly IAudioService _audio;
    private readonly DashboardViewModel _dashboard;
    private readonly CancellationTokenSource _lifetime = new();
    private string? _nextPageToken;
    private bool _loading;
    private bool _disposed;

    private WebView2CompositionControl? _player;
    private YouTubeVideo? _playingVideo;

    internal ClassicYouTubeView(YouTubeService service, IAudioService audio, DashboardViewModel dashboard)
    {
        InitializeComponent();

        if (File.Exists(Path.Combine(AppContext.BaseDirectory,
            "Assets", "YouTube", "Local", "Fonts", "SegoeXbox-Light.ttf")))
        {
            FontFamily = new System.Windows.Media.FontFamily(
                new Uri(AppContext.BaseDirectory),
                "./Assets/YouTube/Local/Fonts/#Segoe Xbox Light, Segoe UI");
        }
        _service = service;
        _audio = audio;
        _dashboard = dashboard;
    }

    private void Artwork_OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Image image ||
            image.Source != null ||
            image.Tag is not string relativePath)
            return;

        string path = Path.Combine(
            AppContext.BaseDirectory, "Assets", "YouTube", relativePath);

        if (!File.Exists(path))
            return;

        try
        {
            using var stream = File.OpenRead(path);

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();

            image.Source = bitmap;
        }
        catch (Exception exception) when (
            exception is IOException or FormatException or
            NotSupportedException or UnauthorizedAccessException)
        {
            App.LogException(exception, nameof(Artwork_OnLoaded));
        }
    }

    internal async Task LoadAsync()
    {
        if (_disposed)
            return;

        CancellationToken token = _lifetime.Token;
        bool showSplash = File.Exists(Path.Combine(AppContext.BaseDirectory,
            "Assets", "YouTube", "Local", "Splash",
            "YouTubeSplashScreen720P.jpg"));

        try
        {
            if (showSplash)
            {
                SplashPanel.Visibility = Visibility.Visible;

                await System.Windows.Threading.Dispatcher.Yield();

                token.ThrowIfCancellationRequested();

                SplashArtwork.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500)));
            }

            ShowHome();

            await Task.WhenAll(
                LoadHomeArtworkAsync(),
                showSplash ? Task.Delay(2500, token) : Task.CompletedTask);

            token.ThrowIfCancellationRequested();

            if (showSplash)
            {
                SplashPanel.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300)));

                await Task.Delay(300, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            SplashPanel.Visibility = Visibility.Collapsed;
            SplashPanel.BeginAnimation(OpacityProperty, null);
            SplashArtwork.BeginAnimation(OpacityProperty, null);
        }
    }

    private async Task LoadPageAsync(string query, string? pageToken)
    {
        if (_loading || _disposed)
            return;

        _loading = true;
        StatusText.Text = "Loading...";

        try
        {
            YouTubeSearchResult result;

            if (_activeCategory?.VideoIds is { } ids)
            {
                result = new YouTubeSearchResult(
                    await _service.GetVideosAsync(ids, _lifetime.Token), null);
            }
            else
            {
                result = await _service.SearchAsync(
                    query, pageToken,
                    categoryId: _activeCategory?.CategoryId,
                    order: _activeCategory?.Order,
                    channelId: _activeCategory?.ChannelId,
                    cancellationToken: _lifetime.Token);
            }

            if (_disposed)
                return;

            var existingIds = VideoList.Items.Cast<YouTubeVideo>()
                .Select(video => video.Id)
                .ToHashSet(StringComparer.Ordinal);

            foreach (YouTubeVideo video in result.Videos)
            {
                if (existingIds.Add(video.Id))
                    VideoList.Items.Add(video);
            }

            _nextPageToken = result.NextPageToken;

            if (VideoList.SelectedIndex < 0 && VideoList.Items.Count > 0)
                VideoList.SelectedIndex = 0;

            UpdatePosition();
            StatusText.Text = VideoList.Items.Count == 0 ? "No videos found" : string.Empty;
        }
        catch (OperationCanceledException) when (_disposed)
        {
        }
        catch (Exception exception)
        {
            App.LogException(exception, nameof(ClassicYouTubeView));

            if (!_disposed)
            {
                StatusText.Text = GetLoadError(exception, "Could not load videos");
                _dashboard.ShowDashboardToast("YouTube", StatusText.Text);
            }
        }
        finally
        {
            _loading = false;
        }
    }

    internal void HandleInput(DashboardInputAction action)
    {
        if (SplashPanel.Visibility == Visibility.Visible)
        {
            if (action == DashboardInputAction.Back)
                _dashboard.CloseYouTubeTvCommand.Execute(null);

            return;
        }
        if (SearchCanvas.Visibility == Visibility.Visible)
        {
            switch (action)
            {
                case DashboardInputAction.Back:
                    CloseSearch();
                    break;
                case DashboardInputAction.Activate:
                    _ = SubmitSearchAsync();
                    break;
            }

            return;
        }

        if (ChannelBrowserCanvas.Visibility == Visibility.Visible)
        {
            HandleChannelBrowserInput(action);
            return;
        }

        if (HomeCanvas.Visibility == Visibility.Visible)
        {
            HandleHomeInput(action);
            return;
        }

        if (_player != null)
        {
            HandlePlaybackInput(action);
            return;
        }

        switch (action)
        {
            case DashboardInputAction.MoveLeft:
                _ = MoveAsync(-1);
                break;
            case DashboardInputAction.MoveRight:
                _ = MoveAsync(1);
                break;
            case DashboardInputAction.Activate:
                ActivateVideo();
                break;
            case DashboardInputAction.Back:
                _audio.Play("back");

                if (_returnToChannelBrowser)
                    ShowChannelBrowser();
                else
                    ShowHome();

                break;
            case DashboardInputAction.Details:
                _audio.Play("back");
                ShowHome();
                break;
            case DashboardInputAction.Search:
                OpenSearch();
                break;
        }
    }

    private async Task MoveAsync(int direction)
    {
        if (_loading || _disposed)
            return;

        int target = VideoList.SelectedIndex + direction;

        if (target >= VideoList.Items.Count && _nextPageToken != null)
            await LoadPageAsync(_activeCategory?.Query ?? string.Empty, _nextPageToken);

        if (!_disposed && target >= 0 && target < VideoList.Items.Count)
            VideoList.SelectedIndex = target;
    }

    private void ActivateVideo()
    {
        if (VideoList.SelectedItem is YouTubeVideo video)
        {
            _audio.Play("select");
            _ = PlayVideoAsync(video);
        }
        else if (!_loading)
        {
            _ = LoadPageAsync(_activeCategory?.Query ?? string.Empty, _nextPageToken);
        }
    }

    private void VideoList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VideoList.SelectedIndex < 0)
            return;

        AnimateCarousel(CarouselOffset, -367.0 * VideoList.SelectedIndex);

        if (e.RemovedItems.Count > 0)
            _audio.Play("focus");

        UpdatePosition();
    }

    private void VideoList_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(VideoList, source) is ListBoxItem item)
        {
            VideoList.SelectedItem = item.Content;
            ActivateVideo();
            e.Handled = true;
        }
    }

    private static void AnimateCarousel(TranslateTransform transform, double offset)
    {
        transform.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(offset, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void UpdatePosition()
    {
        PositionText.Text = VideoList.SelectedIndex < 0
            ? string.Empty
            : $"{VideoList.SelectedIndex + 1} of {VideoList.Items.Count}";
    }

    private static string GetLoadError(Exception exception, string fallback)
    {
        if (exception is not System.Net.Http.HttpRequestException request)
            return fallback;

        return request.StatusCode switch
        {
            System.Net.HttpStatusCode.BadRequest => "Invalid API request or key",
            System.Net.HttpStatusCode.Unauthorized => "Invalid API credentials",
            System.Net.HttpStatusCode.Forbidden => "Check API restrictions and quota",
            System.Net.HttpStatusCode.TooManyRequests => "API request limit reached",
            null => "Could not connect to YouTube",
            _ => fallback
        };
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ClosePlayer();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
