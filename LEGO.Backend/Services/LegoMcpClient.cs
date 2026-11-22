
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace LEGO.Backend.Services;

public class LegoMcpClient
{
    private readonly string _rutaServidor;

    public LegoMcpClient(IWebHostEnvironment entorno)
    {
        _rutaServidor = Path.GetFullPath(
            Path.Combine(
                entorno.ContentRootPath,
                "..",
                "LEGO.McpServer",
                "LEGO.McpServer.csproj"));
    }

    private async Task<McpClient> ConectarAsync()
    {
        if (!File.Exists(_rutaServidor))
        {
            throw new FileNotFoundException(
                "No se encuentra LEGO.McpServer",
                _rutaServidor);
        }

        var transporte = new StdioClientTransport(
            new StdioClientTransportOptions
            {
                Name = "LEGO-MCP",
                Command = "dotnet",
                Arguments =
                [
                    "run",
                    "--no-build",
                    "--project",
                    _rutaServidor
                ]
            });

        return await McpClient.CreateAsync(transporte);
    }

    // Obtener las herramientas disponibles
    public async Task<object> ObtenerHerramientasAsync()
    {
        await using var cliente = await ConectarAsync();

        var herramientas = await cliente.ListToolsAsync();

        return herramientas.Select(h => new
        {
            h.Name,
            h.Description
        }).ToList();
    }

    // Obtener un set LEGO
    public async Task<string> ObtenerSetAsync(string numero)
    {
        await using var cliente = await ConectarAsync();

        var argumentos = new Dictionary<string, object?>
        {
            ["numero"] = numero
        };

        var resultado = await cliente.CallToolAsync(
            "obtener_set_lego",
            argumentos);

        if (resultado.IsError == true)
        {
            throw new InvalidOperationException(
                "La herramienta MCP devolvió un error.");
        }

        return string.Join(
            "\n",
            resultado.Content
                .OfType<TextContentBlock>()
                .Select(c => c.Text));
    }

    // Buscar sets LEGO
    public async Task<string> BuscarSetsAsync(string nombre)
    {
        await using var cliente = await ConectarAsync();

        var argumentos = new Dictionary<string, object?>
        {
            ["nombre"] = nombre
        };

        var resultado = await cliente.CallToolAsync(
            "buscar_sets_lego",
            argumentos);

        if (resultado.IsError == true)
        {
            throw new InvalidOperationException(
                "La búsqueda MCP devolvió un error.");
        }

        return string.Join(
            "\n",
            resultado.Content
                .OfType<TextContentBlock>()
                .Select(c => c.Text));
    }
}
