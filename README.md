# mcp-server-dotnet

A Model Context Protocol server in C#, built to be read as much as run: three typed tools, a narrow SQL allowlist, tests, and a stdio handshake you can execute yourself.

![ci](https://github.com/bsallesp/mcp-server-dotnet/actions/workflows/ci.yml/badge.svg)

```text
tools/list → search_docs, get_customer, run_sql_readonly
```

## Why this exists

Connecting an LLM to a database is easy. Doing it without handing the model a loaded gun is the interesting part. This repository shows the wiring (`ModelContextProtocol` SDK, DI, stdio transport) and the boundary (`SqlGuard`): the model can read two tables, one statement at a time, 50 rows per call, and cannot write.

No Azure subscription, no Docker, no external database — SQLite and sample data are created on first run.

## Demo in three steps

```bash
# 1. build
dotnet build -c Release

# 2. prove the protocol works without an agent
./scripts/smoke.sh          # bash
./scripts/smoke.ps1         # PowerShell

# 3. use it from Claude Code
cp .mcp.json .mcp.local.json   # optional: keep personal edits out of git
claude                        # then run /mcp
```

`/mcp` should show `customers` connected with three tools. Ask:

> "Which customer has the highest total in orders? Use run_sql_readonly."

## The tools

| Tool | Input | Output |
|---|---|---|
| `search_docs` | `query`, `maxResults` (1–5) | Best matching snippets from `docs/` |
| `get_customer` | `id` | Customer record plus its five most recent orders |
| `run_sql_readonly` | `sql` | JSON `{ rowCount, truncatedAt, rows }`, max 50 rows |

Schemas the model sees (generated from the method signatures):

```text
Customers(Id, Name, Email, Company, Country, CreatedAt)
Orders(Id, CustomerId, Total, Status, PlacedAt)
```

## The guard, precisely

`run_sql_readonly` is the only place user-supplied SQL runs. `SqlGuard.Validate` enforces:

1. exactly one statement — no `;` beyond a trailing one;
2. no comments (`--`, `/* */`);
3. a `SELECT` prefix;
4. no `insert`, `update`, `delete`, `drop`, `alter`, `create`, `pragma`, `attach`, `vacuum`, `into`, …;
5. every `FROM`/`JOIN` target allowlisted (`customers`, `orders`), plus explicit rejection of SQLite system catalogs;
6. the query is wrapped as `SELECT * FROM (<sql>) AS guarded LIMIT 50`, so a missing `LIMIT` cannot dump the table.

A rejected call returns text, not an exception:

```json
{
  "content": [
    { "type": "text", "text": "Rejected: Only SELECT statements are allowed." }
  ]
}
```

This is a demo guard, not a SQL parser or a database-enforced read-only boundary. The SQLite connection is writable so the sample can create and seed its database. The tool also caps input at 4,096 characters, execution at 10 seconds, and results at 50 rows. Do not point this demo at production data. A production version should use a database identity restricted to approved read-only views, a real SQL parser, tenant scoping, and audit logging. `docs/architecture.md` explains the trade-offs.

## Architecture

```mermaid
flowchart LR
    client([MCP client<br/>e.g. Claude Code]) <-->|stdio JSON-RPC| host

    subgraph host[McpServer - host]
        di[DI + stdio transport<br/>logs to stderr]
    end

    subgraph core[McpServer.Core]
        tools[search_docs<br/>get_customer<br/>run_sql_readonly]
        guard[SqlGuard<br/>allowlist, 1 statement,<br/>50-row cap]
        tools --> guard
    end

    host --> tools
    guard --> db[(SQLite<br/>Customers, Orders)]
    tools --> docs[docs/<br/>indexed snippets]
```

The host is only wiring; the tools and the guard live in
`McpServer.Core`, where they are unit tested without a transport.

## Project layout

```
src/
  McpServer/        host: DI + stdio transport (Program.cs)
  McpServer.Core/   tools, SQLite store, SqlGuard, docs search
tests/
  McpServer.Tests/  guard matrix, tool behaviour, row cap
docs/               the documentation the search tool indexes
scripts/            stdio smoke test (bash + PowerShell)
```

Splitting the host from `McpServer.Core` means the tools can be unit tested and reused behind a different transport.

## Transport notes

stdio owns stdin/stdout, so **every log line goes to stderr**. `Program.cs` sets `LogToStandardErrorThreshold` explicitly; without it the console logger corrupts the JSON-RPC stream — the most common MCP wiring bug.

## Tests

```bash
dotnet test
```

Unit tests cover the SQL guard matrix and tool behaviour against an in-memory SQLite database. A protocol integration test starts the actual server process over stdio and checks initialization, tool discovery, a successful read, and rejection of a write.

> Windows Smart App Control blocks loading newly built, unsigned test assemblies. On such a machine run the tests in CI (Ubuntu) or use the stdio smoke test locally; the server itself runs fine because it is hosted by the signed `dotnet` process.

## License

MIT — see [LICENSE](LICENSE).

