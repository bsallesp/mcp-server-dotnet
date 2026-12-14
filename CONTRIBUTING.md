# Contributing

Thanks for looking. This repo is a small, deliberately readable MCP
server in C# — contributions that keep it small and readable are the
most welcome.

## Build and test

```bash
dotnet build -c Release
dotnet test
./scripts/smoke.sh    # bash; proves the stdio handshake without an agent
./scripts/smoke.ps1   # PowerShell equivalent
```

No Azure subscription, Docker or external database is needed: SQLite
and sample data are created on first run.

> Windows Smart App Control can block loading newly built, unsigned
> test assemblies. On such a machine, rely on CI (Ubuntu) for tests or
> use the smoke script locally.

## Ground rules

- **The SQL boundary is the point.** `SqlGuard` is an allowlist, not a
  parser (see `docs/adr/0002-sql-guard-allowlist-boundary.md`). Changes
  that widen what `run_sql_readonly` can execute need tests proving the
  new behaviour is still read-only, single-statement and row-capped.
- **Logs go to stderr.** stdio owns stdin/stdout; anything written to
  stdout corrupts the JSON-RPC stream.
- **Host vs core split stays.** Tools live in `McpServer.Core` so they
  can be unit tested and reused behind another transport; `McpServer`
  is only DI + transport wiring.
- Match the existing style: nullable reference types, file-scoped
  namespaces, and the formatting already in the tree
  (`Directory.Build.props` carries the shared settings).

## Pull requests

- One logical change per PR, with a short description of what and why.
- Add or update tests for behaviour changes — especially anything
  touching the guard matrix.
- CI (build + tests on Ubuntu) must pass.
- Significant design choices get an ADR in `docs/adr/` (see ADR 0001).

## Issues

Bug reports and ideas are welcome as GitHub issues. For security
problems, follow [SECURITY.md](SECURITY.md) instead of opening a
public issue.
