
using LEGO.Repositorio;
using LEGO.Backend.Services;
using System.Text.Json.Serialization.Metadata;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// CONFIGURACIÓN JSON
// ==========================================

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolver =
        new DefaultJsonTypeInfoResolver();
});

// ==========================================
// REGISTRO DE SERVICIOS
// ==========================================

// Repositorio de datos LEGO
builder.Services.AddSingleton<RepositorioLego>();

// Cliente MCP para comunicar con LEGO.McpServer
builder.Services.AddSingleton<LegoMcpClient>();

var app = builder.Build();

// ==========================================
// PÁGINA PRINCIPAL
// ==========================================

app.MapGet("/", () =>
{
    return Results.Ok(new
    {
        Aplicacion = "LEGO Explorer",
        Estado = "API funcionando",
        Version = "1.0"
    });
});

// ==========================================
// API REST - SETS LEGO
// ==========================================

// Obtener todos los sets
app.MapGet("/api/sets", (RepositorioLego repo) =>
{
    return Results.Ok(repo.ObtenerSets());
});

// Obtener un set por número
app.MapGet("/api/sets/{numero}",
    (string numero, RepositorioLego repo) =>
    {
        var set = repo.ObtenerSets()
            .FirstOrDefault(s =>
                s.NumeroSet.Equals(
                    numero,
                    StringComparison.OrdinalIgnoreCase));

        return set == null
            ? Results.NotFound(new
            {
                Mensaje = "Set LEGO no encontrado",
                Numero = numero
            })
            : Results.Ok(set);
    });

// Obtener todas las temáticas
app.MapGet("/api/temas", (RepositorioLego repo) =>
{
    return Results.Ok(repo.ObtenerTemas());
});

// Buscar sets por nombre
app.MapGet("/api/sets/buscar/{texto}",
    (string texto, RepositorioLego repo) =>
    {
        var resultados = repo.ObtenerSets()
            .Where(s => s.Nombre.Contains(
                texto,
                StringComparison.OrdinalIgnoreCase))
            .Take(50)
            .ToList();

        return Results.Ok(resultados);
    });

// Ruta alternativa para obtener todos los sets
app.MapGet("/todos", (RepositorioLego repo) =>
{
    return Results.Ok(repo.ObtenerSets());
});

// ==========================================
// CLIENTE MCP - HERRAMIENTAS
// ==========================================

// Obtener las herramientas disponibles
app.MapGet("/api/mcp/herramientas",
    async (LegoMcpClient mcp) =>
    {
        var herramientas =
            await mcp.ObtenerHerramientasAsync();

        return Results.Ok(herramientas);
    });

// ==========================================
// CLIENTE MCP - CONSULTAR SET
// ==========================================

// Consultar un set mediante el servidor MCP
app.MapGet("/api/mcp/set/{numero}",
    async (string numero, LegoMcpClient mcp) =>
    {
        var resultado =
            await mcp.ObtenerSetAsync(numero);

        return Results.Content(
            resultado,
            "application/json");
    });

// ==========================================
// CLIENTE MCP - BUSCAR SETS
// ==========================================

// Buscar sets mediante el servidor MCP
app.MapGet("/api/mcp/buscar/{nombre}",
    async (string nombre, LegoMcpClient mcp) =>
    {
        var resultado =
            await mcp.BuscarSetsAsync(nombre);

        return Results.Content(
            resultado,
            "application/json");
    });

// ==========================================
// INICIAR SERVIDOR WEB
// ==========================================

app.Run();
