using System.ComponentModel;
using System.Text.Json;
using McpServer.Data;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

/// <summary>
/// Tools exposed to the model. Methods are discovered through
/// <see cref="McpServerToolTypeAttribute"/> and registered by WithToolsFromAssembly.
/// </summary>
[McpServerToolType]
public sealed class CustomerTools(CustomerDatabase database, DocsSearch docs)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [McpServerTool(Name = "search_docs")]
    [Description("Searches the bundled documentation and returns the best matching snippets. Use it before answering questions about this server.")]
    public string SearchDocs(
        [Description("Keywords to look for, e.g. 'stdio transport' or 'sql allowlist'.")] string query,
        [Description("Maximum number of documents to return (1-5).")] int maxResults = 3)
    {
        return docs.Search(query, maxResults);
    }

    [McpServerTool(Name = "get_customer")]
    [Description("Returns a single customer by id, including its most recent orders.")]
    public string GetCustomer(
        [Description("Customer id such as 'c-1001'.")] string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return "Customer id is required.";
        }

        using var command = database.Connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, Email, Company, Country, CreatedAt
            FROM Customers
            WHERE Id = $id
            """;
        command.Parameters.AddWithValue("$id", id.Trim());

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return $"Customer '{id}' was not found. Known ids start at c-1001.";
        }

        var customer = new
        {
            id = reader.GetString(0),
            name = reader.GetString(1),
            email = reader.GetString(2),
            company = reader.GetString(3),
            country = reader.GetString(4),
            createdAt = reader.GetString(5),
            recentOrders = ReadOrders(id.Trim()),
        };

        return JsonSerializer.Serialize(customer, JsonOptions);
    }

    [McpServerTool(Name = "run_sql_readonly")]
    [Description("Runs a SELECT against the sample database (customers, orders) through a demo SQL input guard. This guard is not a database-enforced read-only permission boundary. Rejects common writes, comments, multiple statements and unknown tables. Results are capped at 50 rows.")]
    public string RunSqlReadonly(
        [Description("A single SELECT statement. Example: SELECT Name, Country FROM Customers ORDER BY Name")] string sql)
    {
        var validation = SqlGuard.Validate(sql);
        if (!validation.IsValid)
        {
            return $"Rejected: {validation.Reason}";
        }

        try
        {
            using var command = database.Connection.CreateCommand();
            command.CommandText = validation.Statement!;
            command.CommandTimeout = 10;

            using var reader = command.ExecuteReader();
            var rows = new List<Dictionary<string, object?>>();

            while (reader.Read())
            {
                var row = new Dictionary<string, object?>(reader.FieldCount, StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] = reader.IsDBNull(i)
                        ? null
                        : reader.GetValue(i) switch
                        {
                            double number => Math.Round(number, 2, MidpointRounding.AwayFromZero),
                            _ => reader.GetValue(i),
                        };
                }

                rows.Add(row);
            }

            var payload = new
            {
                rowCount = rows.Count,
                truncatedAt = SqlGuard.MaxRows,
                rows,
            };

            return JsonSerializer.Serialize(payload, JsonOptions);
        }
        catch (Exception exception)
        {
            return $"Query failed: {exception.Message}";
        }
    }

    /// <summary>Kept public so the README example and tests can describe the schema.</summary>
    public static string DescribeSchema() =>
        string.Join(
            Environment.NewLine,
            "- Customers(Id, Name, Email, Company, Country, CreatedAt)",
            "- Orders(Id, CustomerId, Total, Status, PlacedAt)");

    private List<Dictionary<string, object?>> ReadOrders(string customerId)
    {
        using var command = database.Connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Total, Status, PlacedAt
            FROM Orders
            WHERE CustomerId = $customerId
            ORDER BY PlacedAt DESC
            LIMIT 5
            """;
        command.Parameters.AddWithValue("$customerId", customerId);

        using var reader = command.ExecuteReader();
        var orders = new List<Dictionary<string, object?>>();
        while (reader.Read())
        {
            orders.Add(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = reader.GetString(0),
                ["total"] = Math.Round(reader.GetDouble(1), 2, MidpointRounding.AwayFromZero),
                ["status"] = reader.GetString(2),
                ["placedAt"] = reader.GetString(3),
            });
        }

        return orders;
    }
}
