using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using XboxMetroLauncher.Input;

namespace XboxMetroLauncher.Views;

public partial class ClassicYouTubeView
{
    private sealed record VideoCategory(
        string Title,
        string? PreviewId,
        string? Query = null,
        string? CategoryId = null,
        string? Order = null,
        string? ThumbnailUrl = null,
        string? ChannelId = null,
        string? Subtitle = null,
        IReadOnlyList<string>? VideoIds = null);

    private VideoCategory[] _categories =
    {
        new("Recommended", "M_5aX0fgEyU", "Xbox 360"),
        new("Most Popular", "9bZkp7q19f0", "",
            VideoIds: new[]
            {
                "9bZkp7q19f0",
                "d9NF2edxy-M",
                "AsBsBU3vn6M",
                "316AzLYfAzw",
                "aHjpOzsQ9YI",
                "ASO_zypdnsQ",
                "CevxZvSJLk8",
                "kffacxfA7G4",
                "pRpeEdMmmQ0",
                "uelHwf8o7_U",
                "j5-yKhDd64s",
                "t4H_Zoh7G5A",
                "KQ6zr6kCPj8",
                "fLexgOxsZu0",
                "4JipHEz53sU",
                "qMxX-QOV9tI",
                "wyx6JDQCslE",
                "My2FRPA3Gf8",
                "LrUvu1mlWco",
                "OpQFFLBMEPI",
                "IcrbM1l_BoI",
                "3O1_3zBUKM8",
                "n-D1EB74Ckg",
                "JF8BRvqGCNs",
                "yyDUC1LUXSU"
            }),
        new("YouTube Trends", "jofNR_WkoCE", "",
            VideoIds: new[]
            {
                "jofNR_WkoCE",
                "4hpEnLtqUDg",
                "qnydFmqHuVo",
                "M7FIvfx5J10",
                "Zce-QT7MGSE",
                "_6Au0xCg3PI",
                "pfxB5ut-KTs",
                "z5Otla5157c",
                "VlOxlSOr3_M",
                "dX_1B0w7Hzc",
                "gwUX4cSwrRk",
                "FHtvDA0W34I",
                "nGeKSiCQkPw",
                "GI6CfKcMhjY",
                "_JmA2ClUvUY",
                "QH2-TGUlwu4",
                "khCokQt--l4",
                "tLPZmPaHme0",
                "xG0wi1m-89o",
                "R55e-uHQna0",
                "Vw4KVoEVcr0",
                "kfVsfOSbJY0",
                "hMtZfW2z9dw",
                "OQSNhk5ICTI",
                "owGykVbfgUE"
            }),
        new("Gaming", "MmB9b5njVbA", "", "20"),
        new("Music", "ASO_zypdnsQ", "", "10"),
        new("view all", null)
    };

    private VideoCategory? _activeCategory;
    private bool _homeTabsFocused;

    private void OpenSearch()
    {
        if (_disposed || _loading)
            return;

        _audio.Play("select");
        SearchCanvas.Visibility = Visibility.Visible;
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void CloseSearch()
    {
        SearchCanvas.Visibility = Visibility.Collapsed;
        _audio.Play("back");
        Focus();
    }

    private async Task SubmitSearchAsync()
    {
        string query = SearchBox.Text.Trim();

        if (_disposed || _loading || query.Length == 0)
            return;

        SearchCanvas.Visibility = Visibility.Collapsed;

        await OpenCategoryAsync(new VideoCategory(
            "search results", null, Query: query));
    }

    private void SearchSubmit_OnClick(object sender, RoutedEventArgs e)
    {
        _ = SubmitSearchAsync();
    }

    private void ShowHome()
    {
        SearchCanvas.Visibility = Visibility.Collapsed;

        ChannelBrowserCanvas.Visibility = Visibility.Collapsed;
        _returnToChannelBrowser = false;

        BrowserCanvas.Visibility = Visibility.Collapsed;
        HomeCanvas.Visibility = Visibility.Visible;

        if (HomeTabs.ItemsSource == null)
        {
            HomeTabs.ItemsSource = new[]
            {
                "SUBSCRIPTIONS",
                "VIDEOS",
                "CHANNELS",
                "WATCH LATER",
                "UPLOADS",
                "ACCOUNT & SETTINGS"
            };

            CategoryList.ItemsSource = _categories;
            CategoryList.SelectedIndex = 0;
            HomeTabs.SelectedIndex = 1;
        }

        _homeTabsFocused = HomeTabs.SelectedIndex is not (1 or 2);
        Focus();
    }

    private async Task LoadHomeArtworkAsync()
    {
        try
        {
            string[] ids = _categories
                .Where(category => category.PreviewId != null)
                .Select(category => category.PreviewId!)
                .Distinct()
                .ToArray();

            var token = _lifetime.Token;
            var videos = await _service.GetVideosAsync(ids, token);

            if (_disposed)
                return;

            var artwork = videos.ToDictionary(video => video.Id, video => video.ThumbnailUrl);

            var categories = _categories.ToArray();

            for (int i = 0; i < categories.Length; i++)
            {
                var category = categories[i];

                if (category.PreviewId is not string previewId)
                    continue;

                if (artwork.TryGetValue(previewId, out string? thumbnail))
                {
                    categories[i] = category with { ThumbnailUrl = thumbnail };
                    continue;
                }

                if (category.Query == null)
                    continue;

                try
                {
                    var fallback = category.VideoIds is { } curatedIds
                        ? await _service.GetVideosAsync(curatedIds, token)
                        : (await _service.SearchAsync(
                            category.Query,
                            categoryId: category.CategoryId,
                            order: category.Order,
                            channelId: category.ChannelId,
                            cancellationToken: token)).Videos;

                    token.ThrowIfCancellationRequested();

                    if (_disposed)
                        return;

                    if (fallback.FirstOrDefault() is { } video)
                        categories[i] = category with { ThumbnailUrl = video.ThumbnailUrl };
                }
                catch (Exception exception) when (
                    exception is not OperationCanceledException)
                {
                    App.LogException(exception, nameof(LoadHomeArtworkAsync));
                }
            }

            if (_disposed)
                return;

            _categories = categories;

            if (HomeTabs.SelectedIndex == 1)
            {
                int selected = CategoryList.SelectedIndex;
                CategoryList.ItemsSource = _categories;
                CategoryList.SelectedIndex = Math.Max(0, selected);
            }
        }
        catch (OperationCanceledException) when (_disposed)
        {
        }
        catch (Exception exception)
        {
            App.LogException(exception, nameof(LoadHomeArtworkAsync));

            if (!_disposed)
                _dashboard.ShowDashboardToast("YouTube", GetLoadError(exception, "Could not load artwork"));
        }
    }

    private void HomeTabs_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        bool videos = HomeTabs.SelectedIndex == 1;
        bool channels = HomeTabs.SelectedIndex == 2;

        CategoryList.Visibility = videos || channels
            ? Visibility.Visible
            : Visibility.Collapsed;

        CategoryList.Tag = channels ? 4 : 3;
        CategoryList.Width = channels ? 752 : 978;
        Canvas.SetLeft(CategoryList, channels ? 264 : 150);

        HomeMessage.Visibility = videos ? Visibility.Collapsed : Visibility.Visible;

        HomeMessage.Text = HomeTabs.SelectedIndex switch
        {
            0 or 3 or 4 => "Sign-in unavailable",
            2 => "Loading...",
            5 => "Account features unavailable",
            _ => string.Empty
        };

        if (videos)
        {
            CategoryList.ItemsSource = _categories;
            CategoryList.SelectedIndex = 0;
        }
        else if (channels)
        {
            ShowChannelTiles();
            _ = LoadChannelsAsync();
        }

        if (HomeTabs.SelectedItem != null)
            HomeTabs.ScrollIntoView(HomeTabs.SelectedItem);
    }

    private void MoveHomeTab(int direction)
    {
        int target = HomeTabs.SelectedIndex + direction;

        if (target < 0 || target >= HomeTabs.Items.Count)
            return;

        HomeTabs.SelectedIndex = target;
        _homeTabsFocused = target is not (1 or 2);
        _audio.Play(direction < 0 ? "page-left" : "page-right");
    }

    private void HandleHomeInput(DashboardInputAction action)
    {
        if (action == DashboardInputAction.Back)
        {
            _dashboard.CloseYouTubeTvCommand.Execute(null);
            return;
        }

        if (action == DashboardInputAction.Search)
        {
            OpenSearch();
            return;
        }

        if (action == DashboardInputAction.PreviousTab || action == DashboardInputAction.NextTab)
        {
            MoveHomeTab(action == DashboardInputAction.PreviousTab ? -1 : 1);
            return;
        }

        if (_homeTabsFocused || HomeTabs.SelectedIndex is not (1 or 2))
        {
            switch (action)
            {
                case DashboardInputAction.MoveLeft:
                    MoveHomeTab(-1);
                    break;
                case DashboardInputAction.MoveRight:
                    MoveHomeTab(1);
                    break;
                case DashboardInputAction.MoveDown when HomeTabs.SelectedIndex is 1 or 2:
                    _homeTabsFocused = false;
                    break;
                case DashboardInputAction.Activate:
                    if (HomeTabs.SelectedIndex is 1 or 2)
                        _homeTabsFocused = false;
                    else
                        _dashboard.ShowDashboardToast("YouTube", HomeMessage.Text);
                    break;
            }

            return;
        }

        int index = CategoryList.SelectedIndex;
        int columns = HomeTabs.SelectedIndex == 2 ? 4 : 3;

        switch (action)
        {
            case DashboardInputAction.MoveLeft when index % columns == 0:
                MoveHomeTab(-1);
                return;
            case DashboardInputAction.MoveRight when index % columns == columns - 1:
                MoveHomeTab(1);
                return;
            case DashboardInputAction.MoveUp when index < columns:
                _homeTabsFocused = true;
                _audio.Play("focus");
                return;
            case DashboardInputAction.Activate:
                _ = OpenCategoryAsync();
                return;
        }

        int target = action switch
        {
            DashboardInputAction.MoveLeft => index - 1,
            DashboardInputAction.MoveRight => index + 1,
            DashboardInputAction.MoveUp => index - columns,
            DashboardInputAction.MoveDown => index + columns,
            _ => index
        };

        if (target >= 0 && target < CategoryList.Items.Count && target != index)
        {
            CategoryList.SelectedIndex = target;
            _audio.Play("focus");
        }
    }

    private async Task OpenCategoryAsync(VideoCategory? category = null)
    {
        category ??= CategoryList.SelectedItem as VideoCategory;

        if (_disposed || _loading || category == null)
            return;

        if (category.Title == "view all")
        {
            _audio.Play("select");
            ShowChannelBrowser(HomeTabs.SelectedIndex == 1);
            return;
        }

        if (category.Query == null)
        {
            _dashboard.ShowDashboardToast(category.Title, "Unavailable");
            return;
        }

        _audio.Play("select");
        _activeCategory = category;
        _returnToChannelBrowser = ChannelBrowserCanvas.Visibility == Visibility.Visible;
        ChannelBrowserCanvas.Visibility = Visibility.Collapsed;
        _nextPageToken = null;

        VideoList.Items.Clear();
        PositionText.Text = string.Empty;
        BrowserTitle.Text = category.Title == "search results"
            ? category.Title
            : category.Title.ToLowerInvariant();

        HomeCanvas.Visibility = Visibility.Collapsed;
        BrowserCanvas.Visibility = Visibility.Visible;

        Focus();

        await LoadPageAsync(category.Query, null);
    }

    private void CategoryList_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(CategoryList, source) is ListBoxItem item)
        {
            CategoryList.SelectedItem = item.Content;
            _homeTabsFocused = false;
            _ = OpenCategoryAsync();
            e.Handled = true;
        }
    }

    private void HomeTabs_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(HomeTabs, source) is ListBoxItem item)
        {
            HomeTabs.SelectedItem = item.Content;
            _homeTabsFocused = HomeTabs.SelectedIndex is not (1 or 2);
            _audio.Play("select");

            if (_homeTabsFocused)
                _dashboard.ShowDashboardToast("YouTube", HomeMessage.Text);

            e.Handled = true;
        }
    }
}
