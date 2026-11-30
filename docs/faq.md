# FAQ

## Why stdio instead of HTTP?

stdio keeps the demo to `dotnet run` with no ports, no auth and no hosting. The same tools can be exposed over HTTP by swapping `WithStdioServerTransport()` for `WithHttpTransport()` and referencing `ModelContextProtocol.AspNetCore`.

## Can the model write to the database?

No. `run_sql_readonly` rejects anything that is not a single `SELECT` over `customers` or `orders`, and the SQLite connection is opened without any write tool.

## Why SQLite?

So that a reviewer can clone the repository and see working tools in one command. Swapping in SQL Server means replacing `CustomerDatabase`; the tool signatures do not change.

## How many rows come back?

At most 50, enforced by the wrapper the guard builds. The response also reports `rowCount`, so a truncated answer is visible rather than silent.

## Does it need an API key?

No. The server only serves tools; the model calling them lives in the MCP host.

## Where is the database file?

`MCP_DB_PATH` if set, otherwise `data/customers.db` under the build output directory.
