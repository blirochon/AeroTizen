# Native foreground probe

Experimental, separate Tizen 10 .NET service. The probe uses the public TizenFX
ApplicationManager and ApplicationRunningContext.State API. It does not open,
resume, terminate, or change any other app, settings, or files. It does not start
at boot. It listens only on TV loopback port 47791 for two minutes, then exits.
The host polls via the existing SDB connection. Running app IDs are printed
locally; review the output before sharing it.

## Build and installation

Use the Tizen .NET workload for .NET 8 and Tizen 10. Run
`dotnet build ForegroundProbe.csproj -c Release`. The resulting TPK must be
signed with a Samsung TV developer certificate for the device and installed
using official Tizen deployment tools (not the existing WGT-only install CLI).
Do not use a root provider or an SDK command workaround. Retail TV support
for a separately installed .NET service has not yet been established.

Package ID: `org.aerotizen.foregroundprobe`. Launch it using the supported
developer application launcher and run `python3 poll.py TV_IP` on the host.
If deployment, launch, or the loopback transport fails, stop and retain the
error. No other TV changes are required.

## Test

1. While the probe is running, play a video in CANAL+.
2. Start the poll and wait for a few snapshots.
3. Press Home once, keeping the video miniature playing, and note the time.
4. Return to the app without closing it.
5. Check whether the foreground list or native State changed during Home.

An empty list, undefined states, or an API error is inconclusive; do not treat
it as proof that Home is foreground. If the state is identical before and
after Home, this API may not solve the watcher problem on this firmware.
Uninstall the probe after testing.
