
using LEGO.McpServer.Tools;
using LEGO.Repositorio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);

// Enviar los logs a stderr
builder.Logging.AddConsole(o =>
    o.LogToStandardErrorThreshold = LogLevel.Trace);

// Registrar el repositorio LEGO
builder.Services.AddSingleton<RepositorioLego>();

// Configurar el servidor MCP
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<LegoTools>()
    .WithTools<RandomNumberTools>();

await builder.Build().RunAsync();
