# Changelog

## Unreleased

### Data model and compatibility
- Added explicit game/application classification (EntryType) and import provenance (Source).
- Added centralized game metadata normalization, including migration from the legacy Genre="App" marker and legacy Genre="Imported" source marker.
- Kept legacy Steam and folder imports readable while separating source information from launch method and genre.
- Corrected Metro Home and My Pins projections so apps are not shown as games, and based Imported filtering on source metadata.
- Fixed empty game-library counters so they report 0 of 0 instead of a hard-coded 17.
- Made the retired Xbox 360 Marketplace tile report its purchase-closure status and gave unconfigured dashboard tiles visible feedback instead of silently doing nothing.
- Preserved the new metadata through dashboard backup/export cloning.

### Persistence and library recovery
- Reworked JSON writes to use unique same-directory staging files, durable flushes, atomic replacement, and a last-known-good backup.
- Constrained JSON storage paths to the configured data root.
- Made game-library loading tolerant of individual malformed entries.
- Avoided rewriting the primary library automatically during startup recovery.

### Quality
- Added focused regression tests for legacy migration, source classification, normalization, and serialization.
- Added a Windows .NET 8 CI workflow for restore, build, and tests.
