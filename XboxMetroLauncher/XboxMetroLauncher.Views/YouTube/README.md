### Classic YouTube

Classic YouTube is exactly what it sounds like. A recreation of the OG 2013 Xbox 360 YouTube browsing experience using videos published on or before November 21, 2013.

To make the most of Classic YouTube do the following:

1. Create a project in [Google Cloud Console](https://console.cloud.google.com/). (name it anything)
2. Enable the [YouTube Data API v3](https://console.cloud.google.com/apis/library/youtube.googleapis.com).
3. Create an [API key](https://console.cloud.google.com/apis/credentials).
4. Restrict the key to YouTube Data API v3 for extra security.
5. Close DashX360 and open `UserData/settings.json`.
6. Set `YouTubeClassicMode` to `true` and enter your API key in `YouTubeApiKey`.
7. Restart DashX360.

Technically I could've just proxied an API key using Cloudflare Workers but it's honestly not worth it, especially since you have a limited quota per day as well as having to implement anti-abuse, rate limits, and so on. For something like this, that's 100% local on your machine this is going to be the best way to actually do this :P.

To return to the modern YouTube experience, set `YouTubeClassicMode` to `false`.

Keep in-mind there's only so much you can do, this took quite some time and obv isn't perfect, BUT it's close.

### Screenshots

<p align="center">
    <img src="Screenshots/1.png" width="49%">
    <img src="Screenshots/2.png" width="49%">
    <img src="Screenshots/3.png" width="49%">
    <img src="Screenshots/4.png" width="49%">
</p>

### [Preview](https://www.youtube.com/watch?v=X231l8jvuN4)

### UI Reference

[Original Xbox 360 YouTube application (2013)](https://www.youtube.com/watch?v=yggLrkWXdQo)

### "Info" sources

https://blog.youtube/culture-and-trends/youtube-in-rewind-what-you-were/

https://blog.youtube/culture-and-trends/youtube-rewind-2013/

^ These are how I curated a selection for popularity ranking related. Using an API to try and reproduce this is obv not viable in this situation LOL

### Asset Sources

https://digiex.net/threads/youtube-app-download-for-xbox-360-metro-dashboard.9846/

https://consolemods.org/wiki/Xbox_360:YouTube

### Last Words

I really enjoyed getting this all together, this is only one of many things I plan to try and do for this amazing project. I want people to really experience the nostalgia of the Xbox 360. I grew up on the 360 / PS3 and god was it amazing. I have never played on blades nor really even like it imo, so with that being said I will only be focusing on metro.

I chose the 2013 era for this mainly because Xbox One released November 22, 2013 and I wanted to keep this in a 360 era exclusive XD.

Anywho, enough yapping, hope you like it :D
