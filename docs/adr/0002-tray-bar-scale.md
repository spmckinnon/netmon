# 0002 — Fixed 1 Gbps tray-bar scale, auto-scaled graphs

Status: accepted

## Context

The tray icon is dual bars (download over upload). On a 100 Mbps scale the download bar would sit pinned full on a gigabit-class link, hiding magnitude. On a purely auto scale, a full bar means nothing without knowing the peak.

## Decision

Tray bars fill against a fixed 1 Gbps scale. Main and tray-popup graphs auto-scale to the visible window (overlaying download and upload on one shared scale, downsampled: 4s buckets on main, 5s on the popup).

## Consequences

Tray bars are comparable across days and links, but saturate above 1 Gbps — acceptable on this link, and the graphs still show the true shape. If the link ever exceeds 1 Gbps, revisit the bar scale (Settings already has a graph-range option).
