# 2. SQL guard as an allowlist boundary, not a parser

Date: 2026-12-14

## Status

Accepted

## Context

`run_sql_readonly` lets a language model supply SQL text. Connecting a
model to a database is easy; doing it without handing the model write
access, schema access or an unbounded result set is the design problem
this repository exists to demonstrate.

Options considered:

1. **Trust the model / prompt-level rules.** No enforcement at all; one
   creative prompt away from `DROP TABLE`.
2. **Parse SQL properly** (full grammar, AST inspection). Stronger, but
   a large dependency and a lot of surface for a sample whose point is
   the boundary, and parsers have their own dialect gaps.
3. **Database-level read-only role.** The right production answer, but
   this sample runs on a local SQLite file with no role system to lean
   on, and it would hide the boundary inside infrastructure the reader
   cannot see.
4. **A narrow allowlist guard in code**, in front of execution.

## Decision

`SqlGuard.Validate` enforces a deliberately narrow contract before any
user-supplied SQL runs:

- exactly one statement (no `;` beyond a trailing one);
- no comments (`--`, `/* */`);
- a `SELECT` prefix;
- a denylist of write/DDL keywords (`insert`, `update`, `delete`,
  `drop`, `alter`, `create`, `pragma`, `attach`, `vacuum`, `into`, …);
- every `FROM`/`JOIN` target allowlisted (`customers`, `orders`), with
  SQLite system catalogs explicitly rejected;
- the accepted query is wrapped as
  `SELECT * FROM (<sql>) AS guarded LIMIT 50`, so a missing `LIMIT`
  cannot dump a table.

A rejected call returns explanatory text to the model instead of
throwing, so the model can correct itself.

## Consequences

- The boundary is visible, testable (guard matrix in
  `tests/McpServer.Tests`) and small enough to read in one sitting.
- This is a contract, not a SQL parser: it is intentionally stricter
  than real SQL (some legitimate read queries are rejected), and it
  should not be mistaken for a complete defence. `docs/architecture.md`
  describes what a production version adds: a read-only database role,
  a real parser, per-tenant scoping.
- Widening the allowlist (new tables, new statement shapes) is a
  conscious decision that must arrive with tests.
