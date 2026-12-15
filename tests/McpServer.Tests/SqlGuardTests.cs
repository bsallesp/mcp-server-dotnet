using FluentAssertions;
using McpServer.Data;

namespace McpServer.Tests;

public class SqlGuardTests
{
    [Fact]
    public void Accepts_a_simple_select_and_wraps_it_with_a_row_limit()
    {
        var result = SqlGuard.Validate("SELECT Name FROM Customers");

        result.IsValid.Should().BeTrue();
        result.Statement.Should().Be("SELECT * FROM (SELECT Name FROM Customers) AS guarded LIMIT 50");
    }

    [Fact]
    public void Accepts_a_join_between_allowlisted_tables()
    {
        var result = SqlGuard.Validate(
            "select c.Name, sum(o.Total) from Customers c join Orders o on o.CustomerId = c.Id group by c.Name");

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("DELETE FROM Customers")]
    [InlineData("UPDATE Customers SET Name = 'x'")]
    [InlineData("DROP TABLE Customers")]
    [InlineData("SELECT 1; DROP TABLE Customers")]
    [InlineData("SELECT * FROM Customers -- everything")]
    [InlineData("SELECT * FROM sqlite_master")]
    [InlineData("SELECT * FROM Customers; SELECT * FROM Orders")]
    [InlineData("PRAGMA table_info(Customers)")]
    [InlineData("SELECT * INTO backup FROM Customers")]
    [InlineData("SELECT * FROM (SELECT Name FROM Customers) AS nested")]
    [InlineData("SELECT * FROM Customers, Secrets")]
    [InlineData("SELECT * FROM Customers c JOIN Secrets s ON s.Id = c.Id")]
    [InlineData("WITH c AS (SELECT * FROM Customers) SELECT * FROM c")]
    [InlineData("SELECT readfile('/etc/passwd') FROM Customers")]
    public void Rejects_writes_comments_and_unknown_tables(string sql)
    {
        var result = SqlGuard.Validate(sql);

        result.IsValid.Should().BeFalse();
        result.Reason.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Rejects_empty_input(string? sql)
    {
        SqlGuard.Validate(sql).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Allows_a_trailing_semicolon()
    {
        SqlGuard.Validate("SELECT Id FROM Orders;").IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("SELECT '-- text, not a comment' AS note FROM Customers")]
    [InlineData("SELECT 'DROP TABLE Customers' AS note FROM Customers")]
    [InlineData("SELECT 'it''s valid' AS note FROM Customers")]
    public void Allows_comment_markers_and_keywords_inside_string_literals(string sql)
    {
        SqlGuard.Validate(sql).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Rejects_sql_over_the_input_limit()
    {
        var sql = $"SELECT {new string('1', SqlGuard.MaxSqlLength)}";

        var result = SqlGuard.Validate(sql);

        result.IsValid.Should().BeFalse();
        result.Reason.Should().Contain("character limit");
    }
}
