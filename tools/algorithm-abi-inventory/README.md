# Algorithm C ABI Inventory

This tool performs a read-only inventory of the existing QiVision public C ABI. It does not compile or load the algorithm library and does not define a QiVision Platform contract.

Windows PowerShell 5.1 example:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/algorithm-abi-inventory/Invoke-QiVisionCAbiInventory.ps1 `
  -SourceRoot C:\path\to\QiVision `
  -OutputDirectory artifacts\algorithm-abi
```

Outputs:

- `abi-inventory.json`: machine-readable declarations, source hashes, diagnostics and a deterministic fingerprint.
- `analysis.md`: human-readable scope, observed differences and `NOT_VERIFIED` Adapter risks.

The fingerprint deliberately excludes collection time and local absolute paths. A dirty source repository is recorded as a count only; dirty paths are omitted.
