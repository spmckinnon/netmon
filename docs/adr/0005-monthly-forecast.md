# 0005 — No cap: monthly forecast only, hourly history forever

Status: accepted

## Context

There is no provider data limit on this PC, so a cap with disconnect/shutdown actions solves a problem that doesn't exist. The useful part is the projection: "at this pace, where will the month land, and how does that compare to last month?"

## Decision

Drop the cap screen and its actions. Show a monthly forecast instead: used so far, linear pace projection (used × days-in-month ÷ day-of-month), and last month's total for comparison. History is hourly buckets kept forever — SQLite stays a few MB/year, so pruning buys nothing.

## Consequences

The hover card's cap line becomes "forecast: X GB this month (last month: Y GB)". The forecast is pace, not a promise — a burst early in the month washes out as the month progresses.
