using McpServer.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

// stdout is the JSON-RPC channel for stdio transport. Every log line must go to stderr
// or it corrupts the protocol stream. This is the single most common MCP wiring bug.
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddSingleton(_ => new CustomerDatabase());
builder.Services.AddSingleton(_ => new DocsSearch());

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    // Tool types live in McpServer.Core, so point the scanner at that assembly.
    .WithToolsFromAssembly(typeof(McpServer.Tools.CustomerTools).Assembly);

await builder.Build().RunAsync();
