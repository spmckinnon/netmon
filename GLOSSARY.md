# Glossary — NetMon

Domain terms only, no implementation detail. See `docs/agents/domain.md` for how skills consume this.

## Terms

- **NetMon**: the name of this app (formerly “DU Meter Clone” in the prototypes).

- **Download**: bytes received over a connection, in the direction toward this PC.
- **Upload**: bytes sent over a connection, in the direction away from this PC.
- **Internet traffic**: traffic to/from destinations outside the local network. The primary tab; the tray icon shows this by default.
- **LAN traffic**: traffic over the LAN adapter (the adapter the user designates, or the one without a default gateway). Shown on its own tab, never merged into Internet totals. Classification is by adapter, not by destination IP.
- **Connection**: a distinct network path (e.g. Ethernet, Wi-Fi, VPN). Multiple connections can be active at once; traffic is grouped into the Internet or LAN tab by adapter.
- **Session**: the counters shown on the main monitor since the app started or the user reset them. Distinct from calendar history — a session can span days, and resetting it does not touch history.
- **History**: hourly buckets of traffic, recorded locally forever (SQLite, a few MB/year) even while the main window is closed. The source for reports, per-app totals, and the monthly forecast.
- **Per-app traffic**: history attributed to a process (e.g. Chrome, Steam) via its live connections, sampled every few seconds. Traffic that can't be attributed goes to "System & other". Download and upload both.
- **Data cap**: a monthly limit on Internet traffic. The app projects month-end use from current pace. On this PC there is no provider cap, so there is no cap screen — just a monthly forecast (projection, plus comparison to last month), no target and no automatic actions.
- **Tray popup**: the pure graph shown on clicking the tray icon — last 5 minutes, download and upload overlaid. No menu, no numbers grid.
- **Hover card**: the card shown on hovering the tray icon — who is using the network now, plus the monthly forecast. Distinct from the tray popup.
- **Floating overlay**: always-on-top dual-bar speeds that reassert themselves over full-screen games and videos (the DU Meter 10.1 behaviour). Part of stage 1.
- **Tray behaviour**: single-click = 5-min graph popup, double-click = main window, closing the window hides to the tray, and the app starts with Windows.
