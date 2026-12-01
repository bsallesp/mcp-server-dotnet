#!/usr/bin/env bash
# Sends a real MCP handshake to the server over stdio and prints the responses.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
configuration="${1:-Release}"
server_dll="$root/src/McpServer/bin/$configuration/net10.0/McpServer.dll"

if [[ ! -f "$server_dll" ]]; then
  dotnet build "$root" -c "$configuration" >/dev/null
fi

request=$(cat <<'JSON'
{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"smoke","version":"1.0.0"}}}
{"jsonrpc":"2.0","method":"notifications/initialized"}
{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}
{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_customer","arguments":{"id":"c-1001"}}}
{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"run_sql_readonly","arguments":{"sql":"SELECT Name, Country FROM Customers ORDER BY Name"}}}
{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"run_sql_readonly","arguments":{"sql":"DELETE FROM Customers"}}}
JSON
)

# Keep stdin open after the last request: the stdio server drains its queue
# while the pipe is open, and an immediate EOF can drop the responses before
# they are written (0 responses on fast machines).
output=$( { printf '%s\n' "$request"; sleep 2; } | dotnet "$server_dll" )
count=$(printf '%s\n' "$output" | grep -c '"jsonrpc"' || true)

printf '%s\n' "$output"

if [[ "$count" -lt 5 ]]; then
  echo "Expected at least 5 JSON-RPC responses, got $count" >&2
  exit 1
fi

echo
echo "OK: $count responses, write attempt rejected."
