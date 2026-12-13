// This file is responsible for performing two API requests, pagination, metadata parsing, validation and cancellation. Nothing more, nothing less :)) \\
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace XboxMetroLauncher.Services;

internal sealed record YouTubeVideo(
    string Id,
    string Title,
    string ChannelTitle,
    DateTimeOffset PublishedAt,
    string ThumbnailUrl,
    TimeSpan Duration,
    bool? MadeForKids,
    string ChannelId)
{
    public ulong? ViewCount { get; init; }
    public bool IsHd { get; init; }

    public string DurationText => FormatDuration(Duration);

    internal static string FormatDuration(TimeSpan time)
    {
        return time.TotalHours >= 1
            ? $"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}";
    }

    public string Subtitle => ViewCount is ulong count
        ? $"{ChannelTitle} | {count.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("en-US"))} views"
        : ChannelTitle;
}

internal sealed record YouTubeSearchResult(
    IReadOnlyList<YouTubeVideo> Videos,
    string? NextPageToken);

internal sealed record YouTubeChannel(
    string Id,
    string Title,
    string ThumbnailUrl,
    ulong? SubscriberCount);

internal sealed class YouTubeService
{
    private static readonly DateTimeOffset Cutoff =
        new DateTimeOffset(2013, 11, 22, 0, 0, 0, TimeSpan.Zero);

    private static readonly HttpClient Client = new HttpClient(
        new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        });

    private readonly string _apiKey;

    public YouTubeService(string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        _apiKey = apiKey.Trim();
    }

    public async Task<YouTubeSearchResult> SearchAsync(
        string query,
        string? pageToken = null,
        string? categoryId = null,
        string? order = null,
        string? channelId = null,
        CancellationToken cancellationToken = default)
    {
        string endpoint =
            "search?part=snippet&type=video" +
            "&publishedBefore=" + Uri.EscapeDataString(Cutoff.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)) +
            "&videoEmbeddable=true&maxResults=25" +
            "&q=" + Uri.EscapeDataString(query.Trim());

        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            endpoint += "&pageToken=" + Uri.EscapeDataString(pageToken);
        }

        if (!string.IsNullOrWhiteSpace(categoryId))
        {
            endpoint += "&videoCategoryId=" + Uri.EscapeDataString(categoryId);
        }

        if (!string.IsNullOrWhiteSpace(order))
        {
            endpoint += "&order=" + Uri.EscapeDataString(order);
        }

        if (!string.IsNullOrWhiteSpace(channelId))
        {
            endpoint += "&channelId=" + Uri.EscapeDataString(channelId);
        }

        using JsonDocument search = await GetAsync(endpoint, cancellationToken)
            .ConfigureAwait(false);

        JsonElement root = search.RootElement;

        string? nextPageToken = root.TryGetProperty(
            "nextPageToken", out JsonElement token)
            ? token.GetString()
            : null;

        string[] ids = root.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("id")
                .GetProperty("videoId").GetString())
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (ids.Length == 0)
        {
            return new YouTubeSearchResult(
                Array.Empty<YouTubeVideo>(), nextPageToken);
        }

        return new YouTubeSearchResult(
            await GetVideosAsync(ids, cancellationToken).ConfigureAwait(false),
            nextPageToken);
    }

    internal async Task<IReadOnlyList<YouTubeVideo>> GetVideosAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return Array.Empty<YouTubeVideo>();
        }

        using JsonDocument details = await GetAsync(
            "videos?part=snippet,status,contentDetails,statistics&id=" +
            Uri.EscapeDataString(string.Join(",", ids)),
            cancellationToken).ConfigureAwait(false);

        Dictionary<string, YouTubeVideo> videos =
            new Dictionary<string, YouTubeVideo>(StringComparer.Ordinal);

        foreach (JsonElement item in details.RootElement
            .GetProperty("items").EnumerateArray())
        {
            JsonElement snippet = item.GetProperty("snippet");
            JsonElement status = item.GetProperty("status");

            DateTimeOffset publishedAt =
                snippet.GetProperty("publishedAt").GetDateTimeOffset();

            if (publishedAt >= Cutoff ||
                !status.GetProperty("embeddable").GetBoolean() ||
                status.GetProperty("privacyStatus").GetString() != "public")
            {
                continue;
            }

            string id = item.GetProperty("id").GetString()!;

            JsonElement thumbnails = snippet.GetProperty("thumbnails");

            JsonElement thumbnail = thumbnails.TryGetProperty(
                "medium", out JsonElement medium)
                ? medium
                : thumbnails.GetProperty("default");

            videos[id] = new YouTubeVideo(
                id,
                snippet.GetProperty("title").GetString()!,
                snippet.GetProperty("channelTitle").GetString()!,
                publishedAt,
                thumbnail.GetProperty("url").GetString()!,
                XmlConvert.ToTimeSpan(item.GetProperty("contentDetails")
                    .GetProperty("duration").GetString()!),
                status.TryGetProperty("madeForKids", out JsonElement madeForKids)
                    ? madeForKids.GetBoolean()
                    : null,
                snippet.GetProperty("channelId").GetString()!)
            {
                ViewCount = item.TryGetProperty("statistics", out JsonElement videoStatistics) &&
                    videoStatistics.TryGetProperty("viewCount", out JsonElement viewCount) &&
                    ulong.TryParse(viewCount.GetString(), out ulong parsedViewCount)
                    ? parsedViewCount : null,
                IsHd = item.GetProperty("contentDetails")
                    .TryGetProperty("definition", out JsonElement definition) &&
                    definition.GetString() == "hd"
            };
        }

        return ids.Where(videos.ContainsKey)
            .Select(id => videos[id])
            .ToArray();
    }

    internal async Task<IReadOnlyList<YouTubeChannel>> GetChannelsAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken = default)
    {
        string[] channelIds = ids.Distinct(StringComparer.Ordinal).ToArray();

        if (channelIds.Length == 0)
            return Array.Empty<YouTubeChannel>();

        var channels = new Dictionary<string, YouTubeChannel>(
            StringComparer.Ordinal);

        foreach (string[] batch in channelIds.Chunk(50))
        {
            try
            {
                using JsonDocument response = await GetAsync(
                    "channels?part=snippet,statistics,status&maxResults=50&id=" +
                    Uri.EscapeDataString(string.Join(",", batch)),
                    cancellationToken).ConfigureAwait(false);

                foreach (JsonElement item in response.RootElement
                    .GetProperty("items").EnumerateArray())
                {
                    JsonElement snippet = item.GetProperty("snippet");
                    JsonElement status = item.GetProperty("status");

                    if (snippet.GetProperty("publishedAt").GetDateTimeOffset() >= Cutoff ||
                        status.GetProperty("privacyStatus").GetString() != "public")
                    {
                        continue;
                    }

                    JsonElement statistics = item.GetProperty("statistics");
                    ulong? subscribers = null;

                    if (!statistics.GetProperty("hiddenSubscriberCount").GetBoolean() &&
                        statistics.TryGetProperty("subscriberCount", out JsonElement count) &&
                        ulong.TryParse(count.GetString(), out ulong value))
                    {
                        subscribers = value;
                    }

                    JsonElement thumbnails = snippet.GetProperty("thumbnails");
                    JsonElement thumbnail = thumbnails.TryGetProperty(
                        "high", out JsonElement high)
                        ? high
                        : thumbnails.GetProperty("default");

                    string id = item.GetProperty("id").GetString()!;

                    channels[id] = new YouTubeChannel(
                        id,
                        snippet.GetProperty("title").GetString()!,
                        thumbnail.GetProperty("url").GetString()!,
                        subscribers);
                }
            }
            catch (HttpRequestException exception) when (
                exception.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                if (batch.Length == 1)
                    continue;

                foreach (string id in batch)
                {
                    var available = await GetChannelsAsync(
                        new[] { id }, cancellationToken).ConfigureAwait(false);

                    foreach (YouTubeChannel channel in available)
                        channels[channel.Id] = channel;
                }
            }
        }

        return channelIds.Where(channels.ContainsKey)
            .Select(id => channels[id])
            .ToArray();
    }

    private async Task<JsonDocument> GetAsync(
        string endpoint,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new HttpRequestMessage(
            HttpMethod.Get,
            "https://www.googleapis.com/youtube/v3/" + endpoint);

        request.Headers.Add("x-goog-api-key", _apiKey);

        using HttpResponseMessage response = await Client.SendAsync(
            request, cancellationToken).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();

        using var stream = await response.Content
            .ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

        return await JsonDocument.ParseAsync(
            stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }
}
