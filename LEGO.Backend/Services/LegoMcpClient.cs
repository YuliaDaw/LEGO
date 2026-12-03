using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using System.Diagnostics;

namespace LEGO.Backend.Services;

public class LegoMcpClient : IAsyncDisposable
{
    private readonly string _rutaServidor;

    // Cliente MCP compartido por todo el Backend
    private McpClient? _cliente;

    // Evita iniciar varios servidores MCP a la vez
    // y protege las llamadas concurrentes.
    private readonly SemaphoreSlim _semaforo = new(1, 1);

    private bool _cerrado;

    public LegoMcpClient(IWebHostEnvironment entorno)
    {
        _rutaServidor = Path.GetFullPath(
            Path.Combine(
                entorno.ContentRootPath,
                "..",
                "LEGO.McpServer",
                "LEGO.McpServer.csproj"));
    }

    // ==========================================
    // CONEXIÓN MCP REUTILIZABLE
    // ==========================================

    // Este método se ejecuta con el semáforo adquirido.
    private async Task<McpClient> ConectarAsync()
    {
        if (_cerrado)
        {
            throw new ObjectDisposedException(
                nameof(LegoMcpClient));
        }

        // Si ya está conectado, reutilizarlo.
        if (_cliente != null)
        {
            return _cliente;
        }

        if (!File.Exists(_rutaServidor))
        {
            throw new FileNotFoundException(
                "No se encuentra LEGO.McpServer",
                _rutaServidor);
        }

        Console.WriteLine(
            "[MCP LEGO] Iniciando servidor MCP...");

        var reloj = Stopwatch.StartNew();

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

        // Se crea una única conexión.
        _cliente = await McpClient.CreateAsync(transporte);

        reloj.Stop();

        Console.WriteLine(
            "[MCP LEGO] Servidor conectado en " +
            $"{reloj.Elapsed.TotalSeconds:F2} segundos");

        return _cliente;
    }

    // ==========================================
    // OBTENER HERRAMIENTAS DISPONIBLES
    // ==========================================

    public async Task<object> ObtenerHerramientasAsync()
    {
        await _semaforo.WaitAsync();

        try
        {
            var cliente = await ConectarAsync();

            var herramientas =
                await cliente.ListToolsAsync();

            return herramientas.Select(h => new
            {
                h.Name,
                h.Description
            }).ToList();
        }
        finally
        {
            _semaforo.Release();
        }
    }

    // ==========================================
    // OBTENER UN SET LEGO
    // ==========================================

    public async Task<string> ObtenerSetAsync(string numero)
    {
        var argumentos = new Dictionary<string, object?>
        {
            ["numero"] = numero
        };

        return await EjecutarHerramientaAsync(
            "obtener_set_lego",
            argumentos);
    }

    // ==========================================
    // BUSCAR SETS LEGO
    // ==========================================

    public async Task<string> BuscarSetsAsync(string nombre)
    {
        var argumentos = new Dictionary<string, object?>
        {
            ["nombre"] = nombre
        };

        return await EjecutarHerramientaAsync(
            "buscar_sets_lego",
            argumentos);
    }

    // ==========================================
    // EJECUTAR CUALQUIER HERRAMIENTA LEGO MCP
    // ==========================================

    public async Task<string> EjecutarHerramientaAsync(
        string nombreHerramienta,
        Dictionary<string, object?> argumentos)
    {
        // Solo se permiten nuestras siete herramientas.
        string[] herramientasPermitidas =
        {
            "buscar_sets_lego",
            "obtener_set_lego",
            "obtener_temas_lego",
            "buscar_sets_por_anio",
            "buscar_sets_por_tema",
            "estadisticas_lego",
            "consultar_sets_lego"
        };

        if (!herramientasPermitidas.Contains(
            nombreHerramienta,
            StringComparer.Ordinal))
        {
            throw new ArgumentException(
                "Herramienta MCP no permitida: " +
                nombreHerramienta);
        }

        await _semaforo.WaitAsync();

        try
        {
            // La primera llamada conecta;
            // las siguientes reutilizan _cliente.
            var cliente = await ConectarAsync();

            var reloj = Stopwatch.StartNew();

            var resultado = await cliente.CallToolAsync(
                nombreHerramienta,
                argumentos);

            reloj.Stop();

            Console.WriteLine(
                $"[MCP LEGO] {nombreHerramienta}: " +
                $"{reloj.Elapsed.TotalSeconds:F2} segundos");

            string contenido = string.Join(
                "\n",
                resultado.Content
                    .OfType<TextContentBlock>()
                    .Select(c => c.Text));

            if (resultado.IsError == true)
            {
                throw new InvalidOperationException(
                    $"Error al ejecutar MCP: " +
                    $"{nombreHerramienta}. " +
                    $"Detalle: {contenido}");
            }

            return contenido;
        }
        finally
        {
            _semaforo.Release();
        }
    }

    // ==========================================
    // CERRAR MCP AL DETENER EL BACKEND
    // ==========================================

    public async ValueTask DisposeAsync()
    {
        await _semaforo.WaitAsync();

        try
        {
            if (_cerrado)
                return;

            _cerrado = true;

            if (_cliente != null)
            {
                await _cliente.DisposeAsync();
                _cliente = null;

                Console.WriteLine(
                    "[MCP LEGO] Conexión cerrada.");
            }
        }
        finally
        {
            _semaforo.Release();
        }
    }
}
