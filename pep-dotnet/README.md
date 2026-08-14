# QiVision PEP .NET implementation

This tree implements the internal mother product approved by `DR-PEP-001`.

PEP-0 contains only the shared contract and F-MODEL foundation:

- `QiVision.Pep.Domain`: identities, canonicalization, source revisions and state invariants;
- `QiVision.Pep.Contracts`: Application DTOs and Port contracts;
- `QiVision.Pep.Testing`: reusable in-memory Port substitutes and contract-test helpers;
- `QiVision.Pep.Conformance`: executable PEP-0 acceptance runner;
- `contracts/`: machine schemas and registries;
- `fixtures/`: executable vectors.

F-CATALOG, F-VALIDATOR, F-RESOLVER, F-PIPELINE, Workbench and CLI business implementations are intentionally absent until PEP-0 passes.

## Build and verify

```powershell
dotnet build .\QiVisionPlatform.sln --configuration Release
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Conformance\QiVision.Pep.Conformance.csproj --configuration Release --no-build
```

The Conformance executable recomputes identity values from the approved Mock Camera Viewer files. It also exercises conditional Definition saves, idempotency, immutable Plan/Record/Candidate/Release behavior, publication visibility, the two durable-outbox crash windows, and the five explicit recovery injection boundaries.

`QiVision.Pep.Testing` is not a production storage implementation. Its stores and reusable Port checks are the executable contract that later directory-backed adapters must pass.
