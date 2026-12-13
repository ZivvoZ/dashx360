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
    private static readonly string[] RecommendedChannelIds =
    {
        "UCi8e0iOVk1fEOogdfu4YgfA",
        "UCRX7UEyE8kp35mPrgC2sosA",
        "UC3gNmTGu-TTbFPpfSs5kNkg",
        "UC67f2Qf7FYhtoUIF4Sf29cA",
        "UCn8zNIfYAQNdrFRrr8oibKw",
        "UCY30JRSgfhYXA6i6xX1erWg",
        "UC1ieoHqKW-yYgDhLHIcx28w",
        "UCOpcACMWblDls9Z6GERVi1A",
        "UCQMbqH7xJu5aTAPQ9y_U7WQ",
        "UCRRxSTgPUY0q_YToaczc2BQ"
    };

    private VideoCategory[]? _channelTiles;
    private bool _loadingChannels;
    private bool _returnToChannelBrowser;
    private bool _showingVideoCategories;

    private async Task LoadChannelsAsync()
    {
        if (_disposed || _loadingChannels || _channelTiles != null)
            return;

        _loadingChannels = true;

        try
        {
            var channels = await _service.GetChannelsAsync(
                RecommendedChannelIds, _lifetime.Token);

            if (_disposed)
                return;

            _channelTiles = channels.Select(channel => new VideoCategory(
                channel.Title,
                null,
                Query: string.Empty,
                Order: "date",
                ThumbnailUrl: channel.ThumbnailUrl,
                ChannelId: channel.Id,
                Subtitle: channel.SubscriberCount is ulong count
                    ? $"{count:N0} subscribers"
                    : null)).ToArray();

            if (HomeTabs.SelectedIndex == 2)
                ShowChannelTiles();
        }
        catch (OperationCanceledException) when (_disposed)
        {
        }
        catch (Exception exception)
        {
            App.LogException(exception, nameof(LoadChannelsAsync));

            if (!_disposed && HomeTabs.SelectedIndex == 2)
            {
                HomeMessage.Text = GetLoadError(exception, "Could not load channels");
                _dashboard.ShowDashboardToast("YouTube", HomeMessage.Text);
            }
        }
        finally
        {
            _loadingChannels = false;
        }
    }

    private void ShowChannelTiles()
    {
        CategoryList.ItemsSource = null;

        if (_channelTiles == null || _channelTiles.Length == 0)
        {
            HomeMessage.Text = _channelTiles == null ? "Loading..." : "No channels found";
            HomeMessage.Visibility = Visibility.Visible;
            return;
        }

        CategoryList.ItemsSource = _channelTiles.Take(7)
            .Append(new VideoCategory("view all", null,
                Subtitle: $"{_channelTiles.Length} total"))
            .ToArray();

        CategoryList.SelectedIndex = 0;
        HomeMessage.Visibility = Visibility.Collapsed;
    }

    private void ShowChannelBrowser(bool? videoCategories = null)
    {
        if (videoCategories.HasValue)
            _showingVideoCategories = videoCategories.Value;

        VideoCategory[]? items = _showingVideoCategories
            ? _categories.Where(category => category.Title != "view all").ToArray()
            : _channelTiles;

        if (items == null || items.Length == 0)
            return;

        HomeCanvas.Visibility = Visibility.Collapsed;
        BrowserCanvas.Visibility = Visibility.Collapsed;
        ChannelBrowserCanvas.Visibility = Visibility.Visible;

        ChannelBrowserTitle.Text = _showingVideoCategories
            ? "video categories"
            : "recommended channels";

        if (videoCategories.HasValue || ChannelBrowserList.ItemsSource == null)
        {
            ChannelBrowserList.ItemsSource = items;
            ChannelBrowserList.SelectedIndex = 0;
        }

        Focus();
    }

    private void HandleChannelBrowserInput(DashboardInputAction action)
    {
        switch (action)
        {
            case DashboardInputAction.MoveLeft:
            case DashboardInputAction.MoveRight:
                int direction = action == DashboardInputAction.MoveLeft ? -1 : 1;
                ChannelBrowserList.SelectedIndex = Math.Clamp(
                    ChannelBrowserList.SelectedIndex + direction,
                    0, ChannelBrowserList.Items.Count - 1);
                break;
            case DashboardInputAction.Activate:
                if (ChannelBrowserList.SelectedItem is VideoCategory channel)
                    _ = OpenCategoryAsync(channel);
                break;
            case DashboardInputAction.Back:
            case DashboardInputAction.Details:
                _audio.Play("back");
                ShowHome();
                break;
            case DashboardInputAction.Search:
                OpenSearch();
                break;
        }
    }

    private void ChannelBrowserList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = ChannelBrowserList.SelectedIndex;

        if (index < 0)
            return;

        ChannelPositionText.Text = $"{index + 1} of {ChannelBrowserList.Items.Count}";

        AnimateCarousel(ChannelCarouselOffset, -214.0 * index);

        if (e.RemovedItems.Count > 0)
            _audio.Play("focus");
    }

    private void ChannelBrowserList_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(ChannelBrowserList, source) is ListBoxItem item &&
            item.Content is VideoCategory channel)
        {
            ChannelBrowserList.SelectedItem = channel;
            _ = OpenCategoryAsync(channel);
            e.Handled = true;
        }
    }
}
