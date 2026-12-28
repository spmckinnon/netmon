# 03: SQLite hourly history + History view

**What to build:** Every second of traffic is bucketed hourly into local SQLite (kept forever) and a History view shows ranges (day/week/month) over those buckets with CSV export.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] Hourly buckets are written to SQLite even while the main window is closed
- [ ] History view aggregates buckets by day/week/month range
- [ ] CSV export produces one row per hour for the selected range
- [ ] HistoryStore is unit-tested (hourly rollup, range queries, export)
