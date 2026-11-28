
using LEGO.McpServer.Tools;
using LEGO.Repositorio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);

// ==========================================
// CONFIGURACIÓN DE LOGS
// ==========================================

// Enviar los logs a stderr para no interferir
// con la comunicación MCP mediante STDIO.
builder.Logging.AddConsole(o =>
    o.LogToStandardErrorThreshold = LogLevel.Trace);

// ==========================================
// REGISTRO DE REPOSITORIOS
// ==========================================

// Repositorio original CSV (se conserva)
builder.Services.AddSingleton<RepositorioLego>();

// Repositorio MySQL utilizado por LegoTools
builder.Services.AddSingleton<RepositorioLegoMySql>();

// ==========================================
// CONFIGURACIÓN DEL SERVIDOR MCP
// ==========================================

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<LegoTools>()
    .WithTools<RandomNumberTools>();

// ==========================================
// INICIAR SERVIDOR MCP
// ==========================================

await builder.Build().RunAsync();
