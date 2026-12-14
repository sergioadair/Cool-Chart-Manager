# Cool Chart Manager

A portable Windows app to manage your Clone Hero songs (charts): sort them, get and sync their videos, clean up your library, and **generate charts from YouTube links** with the [Cool Mod](https://github.com/sergioadair/Cool-Mod-For-CloneHero) chart generator.

> The app's interface is in Spanish.

## Installation

1. Download `CoolChartManager-v1.0.zip` from [Releases](../../releases/latest).
2. Unzip it anywhere and run `CoolChartManager.exe`.

Nothing to install: it uses .NET Framework 4.8, which ships with Windows 10 and 11. The package includes ffmpeg, ffprobe and yt-dlp in `tools\`. Your settings are saved in `data\`, so you can move the whole folder to another PC.

## Tools

| Tool | What it does |
|---|---|
| **Ordenar canciones** (Sort songs) | Sorts by song, artist, artist and song, year, creation date or YouTube views, ascending or descending, with or without subfolders. Shows the result before applying it. |
| **Generar charts** (Generate charts) | Paste YouTube links with their "Artist - Song" name, pick a folder and a resolution, and the app downloads each video and generates its chart. It can also generate charts from audio or video files you already have. |
| **Descargar videos** (Download videos) | Finds the video of songs that don't have one on YouTube, downloads it and syncs it. |
| **Sincronizar audio-video** (Sync audio and video) | Sets `video_start_time` by matching the chart's audio against the video's. |
| **Comprimir videos** (Compress videos) | Scales videos down to the resolution you choose. Never compresses the same video twice. |
| **Renombrar videos** (Rename videos) | Renames each song's video to `video`, the name the game looks for. |
| **Canciones repetidas** (Duplicate songs) | Finds duplicate songs and lets you delete the extra copies (they go to the Recycle Bin). |
| **Borrar desktop.ini** (Delete desktop.ini) | Deletes the `desktop.ini` files some downloads leave behind. |

Every tool shows what it is going to do and asks for confirmation first.

## Tips

- **Don't like a downloaded video?** In *Descargar videos*, select it and click *Rechazar video*. The video is deleted and a `video.txt` is created so it won't be downloaded again.
- **YouTube downloads stop working?** In *Ajustes* (Settings), click *Actualizar yt-dlp*.
- **Generating charts from files:** name them `Artist - Song`.

## Building

```
cd src\CoolChartManager
dotnet build -c Release
```

The app is built into `Portable\`.
