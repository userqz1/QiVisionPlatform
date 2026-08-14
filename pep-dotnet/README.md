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
