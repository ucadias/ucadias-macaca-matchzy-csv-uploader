# TEMPORADA MACACA — MatchZy CSV Uploader (prototype 0.1)

CounterStrikeSharp plugin that polls the MatchZy stats folder and POSTs newly discovered CSV files to the Cloudflare Worker endpoint.

## Important safety behavior
- It only starts scanning after the plugin loads; it does not intentionally upload files already present at startup.
- The Worker still applies its activation/registry gate and stores accepted data as `pending`.
- This plugin does not calculate rating, grant MD10, or activate the season.
- It makes one upload attempt per discovered file per plugin session. If a request fails, restart/reload after correcting the cause to retry. This prototype needs live-server validation.

## Build
The GitHub Actions workflow builds the DLL using .NET 10. Create a private GitHub repository, upload this project, run Actions > Build Macaca CSV Uploader, then download the `MacacaCsvUploader` artifact.

## Install
1. Copy `MacacaCsvUploader.dll` to `csgo/addons/counterstrikesharp/plugins/MacacaCsvUploader/`.
2. Copy `macaca-uploader.json.example` there as `macaca-uploader.json`.
3. Edit `StatsDirectory` to the server's exact full path to `csgo/MatchZy_Stats`.
4. Put the current Worker ingest token in `Token`. Do not post/share this file publicly.
5. Restart the server and check CounterStrikeSharp logs for `Macaca CSV uploader active`.
6. After a new mix, check logs for `CSV sent` and verify the import appears pending in Supabase.

## Known limitations
- FireGames may restrict plugin file access or outbound HTTP. Confirm with a live test.
- The plugin polls every few seconds and waits for stable file size before upload.
- This is an initial prototype, not yet verified against the FireGames environment or compiled here.
- MatchZy CSVs are emitted after match stats are written. If the file appears later than this plugin's scan window, it should still be found as long as the plugin remains loaded.
