# Getting started

This MCP server exposes three tools over the stdio transport: `search_docs`, `get_customer` and `run_sql_readonly`.

## Requirements

- .NET 10 SDK
- No Docker, no Azure subscription, no database server. The sample data lives in a SQLite file created on first run.

## Run it

```bash
dotnet run --project src/McpServer
```

The process speaks newline-delimited JSON-RPC on stdin/stdout. Start it from an MCP host (Claude Code, Claude Desktop, the MCP Inspector) rather than a terminal, because the protocol owns the standard input.

## Register it in Claude Code

Create `.mcp.json` in the repository root:

```json
{
  "mcpServers": {
    "customers": {
      "command": "dotnet",
      "args": ["run", "--project", "src/McpServer"],
      "env": { "MCP_DB_PATH": ".data/customers.db" }
    }
  }
}
```

Then run `/mcp` inside Claude Code and confirm `customers` is connected with three tools.

## Verify without an agent

```bash
./scripts/smoke.sh
```

The script pipes an `initialize`, `tools/list` and one `tools/call` into the server and prints the responses.
