# 0003 — Calendar-month cap, linear pace projection

Status: accepted

## Context

A data cap needs a period and a projection: "at this pace, will I make it?" Rolling windows complicate the "used so far" story; averages hide a recent spike.

## Decision

Caps are calendar-month, on Internet traffic only (LAN excluded). Projection is linear pace: used-so-far × days-in-month ÷ day-of-month.

## Consequences

The verdict flips cleanly as the cap slider moves, and the hover card mirrors the same projection. A burst early in the month will look over-projected until it washes out — that's pace, not a forecast, and the UI should say so.
