using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace McpServer.ProtocolTests;

public sealed class StdioProtocolTests
{
    [Fact]
    public async Task Server_completes_handshake_lists_tools_and_handles_tool_calls()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var repositoryRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        var serverPath = Path.Combine(repositoryRoot, "src", "McpServer", "bin", configuration, "net10.0", "McpServer.dll");
        Assert.True(File.Exists(serverPath), $"Expected the built MCP server at {serverPath}.");

        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = repositoryRoot,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(serverPath);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start the MCP server process.");
        var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);

        try
        {
            await SendAsync(process, """
                {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"protocol-test","version":"1.0.0"}}}
                """, timeout.Token);
            using var initialized = await ReadResponseAsync(process, timeout.Token);
            Assert.Equal(1, initialized.RootElement.GetProperty("id").GetInt32());
            Assert.Equal("2025-06-18", initialized.RootElement.GetProperty("result").GetProperty("protocolVersion").GetString());

            await SendAsync(process, """
                {"jsonrpc":"2.0","method":"notifications/initialized"}
                """, timeout.Token);
            await SendAsync(process, """
                {"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}
                """, timeout.Token);
            using var listed = await ReadResponseAsync(process, timeout.Token);
            var tools = listed.RootElement.GetProperty("result").GetProperty("tools");
            Assert.Equal(3, tools.GetArrayLength());
            Assert.Contains(tools.EnumerateArray(), tool => tool.GetProperty("name").GetString() == "run_sql_readonly");

            await SendAsync(process, """
                {"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"run_sql_readonly","arguments":{"sql":"SELECT Name FROM Customers ORDER BY Name"}}}
                """, timeout.Token);
            using var readResult = await ReadResponseAsync(process, timeout.Token);
            var readText = readResult.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
            Assert.Contains("Acme Logistics", readText);

            await SendAsync(process, """
                {"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"run_sql_readonly","arguments":{"sql":"DELETE FROM Customers"}}}
                """, timeout.Token);
            using var rejectedResult = await ReadResponseAsync(process, timeout.Token);
            var rejectedText = rejectedResult.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
            Assert.StartsWith("Rejected:", rejectedText);
        }
        finally
        {
            process.StandardInput.Close();
            if (!process.HasExited)
            {
                using var shutdownTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                try
                {
                    await process.WaitForExitAsync(shutdownTimeout.Token);
                }
                catch (OperationCanceledException)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
        }

        _ = await stderrTask;
    }

    private static async Task SendAsync(Process process, string message, CancellationToken cancellationToken)
    {
        await process.StandardInput.WriteLineAsync(message.AsMemory(), cancellationToken);
        await process.StandardInput.FlushAsync(cancellationToken);
    }

    private static async Task<JsonDocument> ReadResponseAsync(Process process, CancellationToken cancellationToken)
    {
        var line = await process.StandardOutput.ReadLineAsync(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(line), "The MCP server exited without a JSON-RPC response.");
        return JsonDocument.Parse(line!);
    }
}
