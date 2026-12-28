# Spec: NetMon — Stage 1 (live monitoring, tray, history)

Status: ready-for-agent

## Problem Statement

I want to see, at a glance all day, how fast my PC is downloading and uploading — and later, how much data I've actually used. DU Meter does this, but I want my own version: dual-bar tray icon, a pure 5-minute graph popup, Internet and LAN kept separate, and a floating overlay that survives full-screen games. There is no app yet — only prototypes in `prototypes/`.

## Solution

NetMon, a Windows desktop app (WPF + .NET 8, Inno Setup installer). It polls the network adapters every second, shows live download/upload overlaid on one graph, a dual-bar tray icon, a click-to-open last-5-minutes graph, and an always-on-top floating overlay for full-screen games. Every second's traffic is bucketed hourly into local SQLite, forever, split into Internet and LAN tabs. Settings control graph colours (applied everywhere at once), theme, startup, and the LAN adapter.

## User Stories

1. As a user, I want live download and upload rates on the main window, so that I can see what my connection is doing right now.
2. As a user, I want download and upload overlaid on one graph, so that I can compare magnitudes honestly on a shared scale.
3. As a user, I want the main graph downsampled (30 points, 4-second averages over 120 seconds), so that it reads as a trend, not noise.
4. As a user, I want a dual-bar tray icon (download over upload, fill against a fixed 1 Gbps scale, arrow + number beside each), so that I can glance at magnitude and direction without opening anything.
5. As a user, I want the tray icon to show Internet traffic only, so that LAN chatter never inflates what looks like my connection.
6. As a user, I want to click the tray icon and see a pure last-5-minutes graph (60 points, 5-second averages, download and upload overlaid, legend with current rates), so that I can see recent activity without menus or a numbers grid.
7. As a user, I want the tray popup to close on click-away, so that it is a glance, not a window I have to manage.
8. As a user, I want double-clicking the tray icon to open the main window, so that I can get the full view in one action.
9. As a user, I want a floating always-on-top dual-bar overlay that reasserts itself after full-screen games and video, so that I can keep an eye on speeds while gaming.
10. As a user, I want the app to start with Windows and hide to the tray when I close the window, so that it is always running without cluttering the desktop.
11. As a user, I want Internet and LAN traffic split into two tabs on the main monitor, so that NAS and home-network traffic never mix with my connection.
12. As a user, I want LAN classification to be automatic (the adapter without a default gateway), so that I don't have to configure it on first run.
13. As a user, I want to override which adapter is the LAN adapter in Settings, so that unusual network setups still work.
14. As a user, I want session counters (since start / since manual reset), so that I can see totals for this run without touching history.
15. As a user, I want hourly history kept forever in a local SQLite database, so that I can look back months later without a cloud account.
16. As a user, I want history split into Internet and LAN tabs, so that reports answer "how much did I use?" without LAN noise.
17. As a user, I want to view history by day, week, and month ranges with CSV export, so that I can check usage against a bill or share it.
18. As a user, I want to change the download and upload colours in Settings and have every graph (main, tray popup, history) update instantly, so that the two metrics stay recognisable everywhere.
19. As a user, I want dark as the default theme with a classic light option, so that the app suits the rest of my setup.
20. As a user, I want a hover card on the tray icon showing live rates, so that hovering gives detail without opening the graph.
21. As a user, I want to install NetMon with a standard Windows installer and uninstall it cleanly, so that setup and removal are boring.
22. As a user, I want the app to use very little CPU when idle, so that a monitor never becomes the thing I'm monitoring.
23. As a user, I want first-run to pick the interface and theme in one screen with no account, so that I am monitoring within a minute of installing.
24. As a user, I want the main window to open fast, so that checking it never feels sluggish.
25. As a developer, I want the polling and bucketing logic behind one testable seam, so that rates and history can be verified without a real adapter.

## Implementation Decisions

- **Stack**: WPF + .NET 8. Inno Setup installer (Start Menu entry, uninstall, start-with-Windows registry entry). No auto-update in v1.
- **Sampling**: poll `NetworkInterface.GetIPStatistics()` every 1 second; rate = counter delta between polls. Session counters reset on app start or manual reset only; history is unaffected.
- **Seam**: one service — `TrafficService` — takes raw counter snapshots (injectable, fakeable in tests) and emits current rates plus Internet/LAN bucket updates and hourly history writes. WPF windows, tray icon, popup, and overlay only render what it emits.
- **Tabs**: Internet and LAN tabs on Live, History, and Per-app (stage 2). Tray icon and tray popup show Internet only. LAN adapter = adapter without a default gateway, overridable in Settings. Multiple active adapters sum within their tab.
- **Graphs**: download and upload overlaid on one chart, one shared auto scale, download drawn first with fill, upload on top. Main graph: 30 points (4-second averages, 120-second window). Tray popup: 60 points (5-second averages, 5-minute window). Numbers tick every second; graphs only on bucket flush.
- **Tray icon**: dual bars, fill against a fixed 1 Gbps scale, arrow + number beside each bar, using the Settings graph colours. Falls back to stacked colour pills when the taskbar is small (~110px needed for bars).
- **Floating overlay**: dual-bar, always-on-top, reasserts topmost after full-screen exits and overlays (e.g. NVIDIA). Same colours and scale as the tray icon.
- **History**: SQLite, hourly buckets kept forever, keyed by tab (Internet/LAN) and hour:

  ```text
  history(tab, hour_start_utc, down_bytes, up_bytes)  -- primary key (tab, hour_start_utc)
  ```

  Hourly buckets are written even while the main window is closed. Ranges (day/week/month) and CSV export are views over these buckets.
- **Settings**: graph colours (download, upload) as the single source for every chart and bar; theme (dark default, classic light); poll interval; LAN adapter override; start-with-Windows; minimize-to-tray. Changes apply immediately, no restart.
- **First run**: one screen — pick interface (auto-detect recommended) and theme, then start monitoring. No account, no sign-up.
- **Performance**: idle polling is cheap; per-app connection sampling is a stage-2 concern, so stage 1 must not poll connection tables every second.

## Testing Decisions

- Good tests assert external behaviour only: given a sequence of counter snapshots, the service emits the right rates, tab buckets, and hourly totals. No tests of WPF layout, colours, or window state.
- Modules under test: `TrafficService` (rate deltas, counter-reset handling, tab classification, bucket flushing) and `HistoryStore` (hourly rollup, range queries, CSV export).
- Fake counter snapshots drive everything — no real adapter, no sleeps, no UI automation. Prior art: none (greenfield); xUnit is the default.
- Manual check: run the app on this PC, confirm the tray bars move, the popup graph scrolls, and the overlay survives a full-screen game.

## Out of Scope

- Per-app hourly attribution (stage 2).
- Monthly forecast and hover-card forecast line (stage 3; the hover card in stage 1 shows live rates only).
- Stopwatch and speed test (cut from v1).
- MCP server (ask an AI assistant about usage) — revisit after stage 2.
- Auto-update, code signing, multiple PCs / cloud sync.
- Taskbar widget next to the clock (Win11 taskbar API) — the tray icon + floating overlay cover this.

## Further Notes

- Design decisions are recorded in `docs/adr/0001`–`0006` and the vocabulary in `GLOSSARY.md`; this spec follows them. If a decision here conflicts with an ADR, the ADR wins until it is superseded.
- Prototypes: `prototypes/du-meter-prototypes.html` (all screens) and `prototypes/tray-icon-prototypes.html` (the five tray candidates, dual bars chosen).
- The monthly forecast (stage 3) is pace only: used-so-far × days-in-month ÷ day-of-month, on Internet traffic.
