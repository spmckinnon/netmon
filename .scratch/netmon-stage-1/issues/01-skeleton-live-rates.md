# 01: Skeleton + TrafficService + live Internet rates

**What to build:** A runnable WPF/.NET 8 NetMon skeleton. A TrafficService polls adapter counters every 1 second (injectable/fakeable), computes download/upload rates from counter deltas, and the main window shows live Internet rates overlaid on one shared-scale graph (30 points, 4-second averages over 120 seconds).

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] App starts and shows live download/upload rates from a real adapter
- [ ] TrafficService is unit-tested with fake counter snapshots (rate delta, counter-reset handling)
- [ ] Main graph overlays download and upload on one shared scale, downsampled to 30 points / 4s buckets
- [ ] Numbers tick every 1 second; graph only updates on bucket flush
