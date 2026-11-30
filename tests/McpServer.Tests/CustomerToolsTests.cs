using System.Text.Json;
using FluentAssertions;
using McpServer.Data;
using McpServer.Tools;

namespace McpServer.Tests;

public sealed class CustomerToolsTests : IDisposable
{
    private readonly CustomerDatabase _database = new(":memory:");
    private readonly string _docsRoot;
    private readonly CustomerTools _tools;

    public CustomerToolsTests()
    {
        _docsRoot = Path.Combine(Path.GetTempPath(), $"mcp-docs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_docsRoot);
        File.WriteAllText(Path.Combine(_docsRoot, "transport.md"),
            "# Transport\n\nThe stdio transport reads JSON-RPC from stdin and writes to stdout.\n");
        File.WriteAllText(Path.Combine(_docsRoot, "sql.md"),
            "# SQL safety\n\nThe allowlist restricts queries to customers and orders.\n");

        _tools = new CustomerTools(_database, new DocsSearch(_docsRoot));
    }

    [Fact]
    public void GetCustomer_returns_a_known_customer_with_orders()
    {
        var json = _tools.GetCustomer("c-1001");

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        root.GetProperty("id").GetString().Should().Be("c-1001");
        root.GetProperty("name").GetString().Should().Be("Acme Logistics");
        root.GetProperty("recentOrders").GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public void GetCustomer_reports_unknown_ids_instead_of_throwing()
    {
        _tools.GetCustomer("c-9999").Should().Contain("was not found");
    }

    [Fact]
    public void SearchDocs_returns_the_relevant_document()
    {
        var result = _tools.SearchDocs("stdio transport");

        result.Should().Contain("Transport");
        result.Should().Contain("stdin");
    }

    [Fact]
    public void RunSqlReadonly_returns_rows_for_allowlisted_queries()
    {
        var json = _tools.RunSqlReadonly("SELECT Id, Name FROM Customers ORDER BY Id");

        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("rowCount").GetInt32().Should().Be(6);
        document.RootElement.GetProperty("rows")[0].GetProperty("Name").GetString().Should().Be("Acme Logistics");
    }

    [Fact]
    public void RunSqlReadonly_caps_rows_at_fifty()
    {
        // Generate more rows than the cap with a recursive CTE-free trick: join Orders twice.
        var json = _tools.RunSqlReadonly(
            "SELECT a.Id AS a, b.Id AS b, c.Id AS c FROM Orders a, Orders b, Orders c");

        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("rowCount").GetInt32().Should().Be(SqlGuard.MaxRows);
    }

    [Fact]
    public void RunSqlReadonly_refuses_writes()
    {
        var result = _tools.RunSqlReadonly("DELETE FROM Customers");

        result.Should().StartWith("Rejected:");
    }

    public void Dispose()
    {
        _database.Dispose();
        Directory.Delete(_docsRoot, recursive: true);
    }
}
