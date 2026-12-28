# 04: Adapter classification (LAN auto-detect)

**What to build:** Adapters are classified as LAN (no default gateway) or Internet, with a Settings override for the LAN adapter. Classification is by adapter, not destination IP.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] Adapter without a default gateway is classified LAN automatically
- [ ] Settings override changes the LAN adapter and reclassifies traffic
- [ ] Classification is unit-tested against fake adapter snapshots
