# 0006 — Name: NetMon; floating overlay in stage 1

Status: accepted

## Context

The app was prototyped as "DU Meter Clone", which borrows a trademark. The 10.1 floating speeds (staying on top of full-screen games and videos) are a differentiator for a gaming PC, and they reuse the dual-bar tray rendering.

## Decision

Ship as **NetMon**. The floating overlay is in stage 1, not a later extra. No auto-update in v1 — Inno Setup installer, manual updates until there is something to update to.

## Consequences

Prototypes still say "DU Meter Clone"; rename when the app code lands. The overlay must reassert topmost after full-screen exits and overlays (e.g. NVIDIA) — a small amount of window-management care, not a second graph engine.
