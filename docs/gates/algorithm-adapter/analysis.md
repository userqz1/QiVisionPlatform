# Existing QiVision C ABI Inventory

| Field | Observed value |
|---|---|
| Source revision | `3210516726cce2523b79016279f9e2247377e650` |
| Source dirty | `True` (2 entries; paths intentionally omitted) |
| Scanned paths clean at revision | `True` |
| Inventory fingerprint | `8fac080a6fa7224e5514d99b89e0d35d1bf21b4e93c7bd83362dc9d6c9d1199a` |
| Public CAPI headers | 29 |
| QV_CAPI declarations | 596 |
| Unique function symbols | 596 |
| Opaque handles | 17 |
| Named enums / value structs | 59 / 42 |

## Scope boundary

This report observes the existing algorithm library public C ABI. It is not a QiVision Platform contract, Plugin ABI, Platform Protocol, SDK definition, or approval of an Algorithm Adapter design.

## Diagnostics

| Severity | ID | Location / symbol | Observation |
|---|---|---|---|
| warning | `ABI-EXPORT-MAP-COMMENT-COUNT-MISMATCH` | `cmake/qivision_c_exports.map` | Export-map comment states 26 QV_* symbols; headers declare 596. |
| warning | `ABI-UMBRELLA-OMISSION` | `include/QiVision/CAPI/Display.h` | Public CAPI header is not included by QiVisionC.h; intent requires confirmation. |
| warning | `ABI-UMBRELLA-OMISSION` | `include/QiVision/CAPI/Window.h` | Public CAPI header is not included by QiVisionC.h; intent requires confirmation. |

Warnings are observed differences or documentation drift. They are not automatically ABI defects.

## Declared stable subset

- `Base`
- `Image`
- `ShapeModel`
- `Caliper C ABI modules`

The declaration is recorded as source metadata only; this inventory does not independently prove compatibility.

## Algorithm Adapter risks requiring later evidence

- NOT_VERIFIED: ABI binary export surface on Windows and Linux
- NOT_VERIFIED: Thread safety and reentrancy
- NOT_VERIFIED: Handle and returned-buffer ownership/lifetime
- NOT_VERIFIED: Allocator compatibility across module boundaries
- NOT_VERIFIED: Error state scope and concurrency behavior
- NOT_VERIFIED: Platform Data Contract conversion semantics
- NOT_VERIFIED: Cross-platform structure layout and compiler ABI equivalence

## Source integrity

Every scanned header and the ELF export map have a SHA-256 entry in `abi-inventory.json`. The fingerprint excludes collection time and local absolute paths.
