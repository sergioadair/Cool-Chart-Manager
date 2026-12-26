# Cool Chart Manager

A portable Windows app to manage your Clone Hero songs (charts): sort them, get and sync their videos, clean up your library, and **generate charts from YouTube links** with the [Cool Mod](https://github.com/sergioadair/Cool-Mod-For-CloneHero) chart generator.

## Installation

1. Download `CoolChartManager-v1.0.zip` from [Releases](../../releases/latest).
2. Unzip it anywhere and run `CoolChartManager.exe`.

Nothing to install: it uses .NET Framework 4.8, which ships with Windows 10 and 11. The package includes ffmpeg, ffprobe and yt-dlp in `tools\`. Your settings are saved in `data\`, so you can move the whole folder to another PC.

## Tools

| Tool | What it does |
|---|---|
| **Explorer** | Search your library from one bar (best matches first) or by artist, song, album, charter, year, intensity (`diff_` values), difficulties, Cool Mod's 0-100 difficulty and video. Edit artist, song, album, year, cover image and folder name, delete the video, move or delete songs. |
| **Sort songs** | Sorts by song, artist, artist and song, year, creation date or YouTube views, ascending or descending, with or without subfolders. Shows the result before applying it. |
| **Generate charts** | Paste YouTube links with their "Artist - Song" name, pick a folder and a resolution, and the app downloads each video and generates its chart. It can also generate charts from audio or video files you already have. Album, year and cover image are optional. Once the charts are done, you can play the videos and discard the ones you don't like. |
| **Download videos** | Searches YouTube for a video for each song that doesn't have one, downloads it and syncs it. |
| **Sync audio and video** | Sets `video_start_time` by matching the chart's audio against the video's. |
| **Compress videos** | Scales videos down to the resolution you choose. Never compresses the same video twice. |
| **Rename videos** | Renames each song's video to `video`, the name the game looks for. |
| **Duplicate songs** | Finds duplicate songs and lets you delete the extra copies (they go to the Recycle Bin). |
| **Delete desktop.ini** | Deletes the `desktop.ini` files some downloads leave behind. |
| **Install Cool Mod** | Installs or updates [Cool Mod](https://github.com/sergioadair/Cool-Mod-For-CloneHero) in the copy of Clone Hero you choose (1.1 or 1.0.0.4080). It downloads the latest version, including MelonLoader if it is missing. |

Every tool shows what it is going to do and asks for confirmation first.

## Tips

- **Don't like a downloaded video?** In *Download videos*, select it and click *Reject video*. The video is deleted and a `video.txt` is created so it won't be downloaded again.
- **YouTube downloads stop working?** In *Settings*, click *Update yt-dlp*.
- **Generating charts from files:** name them `Artist - Song`.

## Building

```
cd src\CoolChartManager
dotnet build -c Release
```

The app is built into `Portable\`.
