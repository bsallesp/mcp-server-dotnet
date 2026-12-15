# Architecture

The server is a console application (`Host.CreateApplicationBuilder`) with three moving parts.

## Transport

`WithStdioServerTransport()` binds the server to stdin/stdout. Consequences:

- **Logs must go to stderr.** The default console logger writes to stdout and will corrupt the JSON-RPC stream. `Program.cs` clears the providers and sets `LogToStandardErrorThreshold`.
- **One client per process.** stdio is a single-session transport. Horizontal scaling is a client concern, not a server one.

## Tool discovery

`WithToolsFromAssembly()` scans for `[McpServerToolType]` classes and registers every `[McpServerTool]` method. Parameters are described with `[Description]`, which becomes the JSON schema the model reads. Tool methods are resolved from DI, so `CustomerDatabase` and `DocsSearch` are constructor injected.

## Data and safety

`run_sql_readonly` is the only tool that touches user-supplied SQL. It passes through `SqlGuard`, which:

1. accepts a single statement only (no `;`, no comments),
2. requires a `SELECT` prefix,
3. rejects write and DDL keywords (`insert`, `update`, `delete`, `drop`, `pragma`, ...),
4. requires every `FROM`/`JOIN` target to be in the allowlist (`customers`, `orders`),
5. wraps the query as `SELECT * FROM (<sql>) AS guarded LIMIT 50`.

That is not a SQL parser. It is a narrow demo guard, not a database-enforced permission boundary: the SQLite connection is opened writable so the sample can initialize its schema and seed data. The guard also limits SQL input to 4,096 characters, query execution to 10 seconds, and output to 50 rows. Do not connect this sample directly to production or tenant data. A production deployment should use a database principal restricted to approved read-only views, a parser or query builder with an explicit allowlist, tenant scoping, and audit logging.

## Limits worth stating out loud

- `search_docs` is keyword matching, not embeddings. It works well for ten documents and would not for ten thousand.
- The SQLite file is local state. Deleting it recreates the seed on next start.
- There is no authentication: stdio inherits the trust of the process that spawned it.
