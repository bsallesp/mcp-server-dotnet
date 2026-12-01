using Microsoft.Data.Sqlite;

namespace McpServer.Data;

/// <summary>
/// Owns the single SQLite connection used by the tools and seeds the sample
/// data on first run. The file is local state: delete it and the seed returns.
/// </summary>
public sealed class CustomerDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    /// <summary>
    /// Opens the database named by <c>MCP_DB_PATH</c>, defaulting to
    /// <c>data/customers.db</c> under the build output directory. That is local
    /// state on purpose: delete it and the seed comes back on the next start.
    /// </summary>
    public CustomerDatabase()
        : this(Environment.GetEnvironmentVariable("MCP_DB_PATH") is { Length: > 0 } path
            ? path
            : Path.Combine(AppContext.BaseDirectory, "data", "customers.db"))
    {
    }

    /// <param name="pathOrConnectionString">
    /// A file path, <c>:memory:</c> for an in-memory database, or a full
    /// SQLite connection string.
    /// </param>
    public CustomerDatabase(string pathOrConnectionString)
    {
        _connection = new SqliteConnection(BuildConnectionString(pathOrConnectionString));
        _connection.Open();

        using var pragma = _connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();

        EnsureSchema();
    }

    /// <summary>The live connection. One process, one connection, stdio only.</summary>
    public SqliteConnection Connection => _connection;

    public void Dispose() => _connection.Dispose();

    private void EnsureSchema()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Customers (
                Id        TEXT PRIMARY KEY,
                Name      TEXT NOT NULL,
                Email     TEXT NOT NULL,
                Company   TEXT NOT NULL,
                Country   TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Orders (
                Id         TEXT PRIMARY KEY,
                CustomerId TEXT NOT NULL REFERENCES Customers(Id),
                Total      REAL NOT NULL,
                Status     TEXT NOT NULL,
                PlacedAt   TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_Orders_CustomerId ON Orders (CustomerId);
            """;
        command.ExecuteNonQuery();

        using var count = _connection.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM Customers;";
        if (Convert.ToInt64(count.ExecuteScalar()) > 0)
        {
            return;
        }

        Seed();
    }

    private void Seed()
    {
        var customers = new (string Id, string Name, string Email, string Company, string Country, string CreatedAt)[]
        {
            ("c-1001", "Acme Logistics", "ops@acme.example", "Acme", "US", "2024-03-11T09:00:00Z"),
            ("c-1002", "Northwind Traders", "buy@northwind.example", "Northwind", "US", "2024-05-02T13:30:00Z"),
            ("c-1003", "Fabrikam Media", "hello@fabrikam.example", "Fabrikam", "CA", "2024-07-19T16:45:00Z"),
            ("c-1004", "Contoso Retail", "accounts@contoso.example", "Contoso", "GB", "2024-09-08T08:15:00Z"),
            ("c-1005", "Adventure Works", "sales@adventure.example", "Adventure", "AU", "2025-01-27T11:00:00Z"),
            ("c-1006", "Litware Energy", "contact@litware.example", "Litware", "BR", "2025-04-14T10:20:00Z"),
        };

        var orders = new (string Id, string CustomerId, double Total, string Status, string PlacedAt)[]
        {
            ("o-2001", "c-1001", 1299.90, "Delivered", "2026-01-15T09:12:00Z"),
            ("o-2002", "c-1001", 480.00, "Shipped", "2026-02-03T14:40:00Z"),
            ("o-2003", "c-1001", 2150.75, "Pending", "2026-03-21T07:05:00Z"),
            ("o-2004", "c-1002", 320.50, "Delivered", "2026-01-22T18:00:00Z"),
            ("o-2005", "c-1002", 990.00, "Delivered", "2026-02-18T09:35:00Z"),
            ("o-2006", "c-1003", 150.25, "Cancelled", "2026-02-27T12:10:00Z"),
            ("o-2007", "c-1003", 780.40, "Shipped", "2026-03-05T15:55:00Z"),
            ("o-2008", "c-1004", 4310.00, "Delivered", "2026-03-12T10:45:00Z"),
            ("o-2009", "c-1004", 220.10, "Pending", "2026-04-02T16:20:00Z"),
            ("o-2010", "c-1005", 65.99, "Delivered", "2026-04-11T08:30:00Z"),
            ("o-2011", "c-1005", 1180.00, "Shipped", "2026-05-06T13:05:00Z"),
            ("o-2012", "c-1006", 2740.60, "Delivered", "2026-05-29T17:50:00Z"),
        };

        using var transaction = _connection.BeginTransaction();

        using (var insertCustomer = _connection.CreateCommand())
        {
            insertCustomer.Transaction = transaction;
            insertCustomer.CommandText = """
                INSERT INTO Customers (Id, Name, Email, Company, Country, CreatedAt)
                VALUES ($id, $name, $email, $company, $country, $createdAt);
                """;
            var id = insertCustomer.CreateParameter();
            id.ParameterName = "$id";
            var name = insertCustomer.CreateParameter();
            name.ParameterName = "$name";
            var email = insertCustomer.CreateParameter();
            email.ParameterName = "$email";
            var company = insertCustomer.CreateParameter();
            company.ParameterName = "$company";
            var country = insertCustomer.CreateParameter();
            country.ParameterName = "$country";
            var createdAt = insertCustomer.CreateParameter();
            createdAt.ParameterName = "$createdAt";
            insertCustomer.Parameters.AddRange(new[] { id, name, email, company, country, createdAt });

            foreach (var customer in customers)
            {
                id.Value = customer.Id;
                name.Value = customer.Name;
                email.Value = customer.Email;
                company.Value = customer.Company;
                country.Value = customer.Country;
                createdAt.Value = customer.CreatedAt;
                insertCustomer.ExecuteNonQuery();
            }
        }

        using (var insertOrder = _connection.CreateCommand())
        {
            insertOrder.Transaction = transaction;
            insertOrder.CommandText = """
                INSERT INTO Orders (Id, CustomerId, Total, Status, PlacedAt)
                VALUES ($id, $customerId, $total, $status, $placedAt);
                """;
            var id = insertOrder.CreateParameter();
            id.ParameterName = "$id";
            var customerId = insertOrder.CreateParameter();
            customerId.ParameterName = "$customerId";
            var total = insertOrder.CreateParameter();
            total.ParameterName = "$total";
            var status = insertOrder.CreateParameter();
            status.ParameterName = "$status";
            var placedAt = insertOrder.CreateParameter();
            placedAt.ParameterName = "$placedAt";
            insertOrder.Parameters.AddRange(new[] { id, customerId, total, status, placedAt });

            foreach (var order in orders)
            {
                id.Value = order.Id;
                customerId.Value = order.CustomerId;
                total.Value = order.Total;
                status.Value = order.Status;
                placedAt.Value = order.PlacedAt;
                insertOrder.ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }

    private static string BuildConnectionString(string pathOrConnectionString)
    {
        if (string.IsNullOrWhiteSpace(pathOrConnectionString))
        {
            throw new ArgumentException("A database path or connection string is required.", nameof(pathOrConnectionString));
        }

        if (pathOrConnectionString.Contains('=', StringComparison.Ordinal))
        {
            return pathOrConnectionString;
        }

        if (pathOrConnectionString == ":memory:")
        {
            return "Data Source=:memory:";
        }

        var fullPath = Path.GetFullPath(pathOrConnectionString);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        return $"Data Source={fullPath}";
    }
}
