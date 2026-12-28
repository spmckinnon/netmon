# 0004 — Internet and LAN as two tabs, classified by adapter

Status: accepted

## Context

Traffic can be split by destination IP (private vs public) or by adapter. Destination classification needs connection inspection; the adapter split is free from interface counters, and on this PC the LAN is a distinct adapter (NAS / home network) from the Internet path.

## Decision

Two tabs — Internet and LAN — on every traffic surface (Live, History, Per-app). The tray icon shows Internet only. Classification is by adapter: the designated LAN adapter (default: the one without a default gateway, user-overridable) is LAN; everything else is Internet. The cap counts Internet traffic only.

## Consequences

Simpler and cheaper than destination-based classification, but a VPN or a second Internet adapter on the LAN adapter would be counted as LAN. Acceptable here; revisit only if the network topology changes.
