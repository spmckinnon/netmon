# 06: Tray dual-bar icon

**What to build:** The system tray shows dual bars: download over upload, fill against a fixed 1 Gbps scale, arrow + number beside each bar, in the Settings graph colours. Falls back to stacked colour pills on a small taskbar.

**Blocked by:** 01, 04

**Status:** ready-for-agent

- [ ] Tray icon shows dual bars updating every poll, Internet traffic only
- [ ] Bar fill is rate / 1 Gbps, capped at 100%
- [ ] Small-taskbar fallback shows stacked colour pills
