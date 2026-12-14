# Contracts

What the apps in this repo agree on with each other and with their clients. Changes here are client-visible: review them like code.

| Path | What it is |
|---|---|
| `openapi/<app>.json` | The OpenAPI document an app serves, committed. Written by `apps/<app>/scripts/export-openapi.sh`. Don't edit it by hand. |
| `.spectral.yaml` | The rules every OpenAPI document here follows (see [API contract](../README.md#api-contract)). |

After changing an endpoint, from the repo root:

```bash
bash apps/api/scripts/export-openapi.sh        # rewrites contracts/openapi/api.json (dotnet build also does)
bash tools/scripts/check-contracts.sh          # every app's committed document matches its code
bash tools/scripts/lint-openapi.sh             # every document follows .spectral.yaml (needs Node)
```

Why the documents are committed: [ADR 0004](../docs/adr/0004-committed-contracts.md).
