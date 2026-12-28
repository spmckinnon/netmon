# 0001 — Build in stages: MVP, then per-app, then cap

Status: accepted

## Context

The prototypes cover live monitoring, tray + hover, history, per-app hourly attribution, and a data cap. Per-app attribution needs process-to-connection tracking and hourly recording while the window is closed; hover and cap are mostly UI on top of history. Building all at once risks the live graph and tray — the daily surface — waiting on the hardest piece.

## Decision

Ship in stages: (1) live graph + dual-bar tray + history, (2) per-app hourly, (3) data cap (hover card rides with history/cap, since it needs cap status).

## Consequences

Each stage is usable on its own. Per-app and cap designs stay in the prototypes until their stage, so they can still change without rework.
