
using MySqlConnector;
using LEGO.Repositorio;
using LEGO.Backend.Services;
using LEGO.Modelo;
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

// Repositorio original CSV (se conserva)
builder.Services.AddSingleton<RepositorioLego>();

// Cliente MCP (se conserva)
builder.Services.AddSingleton<LegoMcpClient>();

// Repositorio MySQL
builder.Services.AddSingleton<RepositorioLegoMySql>();

// ==========================================
// CHATBOT - LM STUDIO
// ==========================================

builder.Services.AddHttpClient<LegoChatService>();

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
        Version = "1.1",
        RegistrosPorPagina = 24
    });
});

// ==========================================
// API REST - PAGINACIÓN Y FILTROS
// ORIGEN: MYSQL
// ==========================================

app.MapGet("/api/sets/pagina", async (
    RepositorioLegoMySql repo,
    int pagina = 1,
    int tamano = 24,
    string? buscar = null,
    int? anio = null,
    int? idTema = null,
    int? minPiezas = null,
    int? maxPiezas = null) =>
{
    // Validar paginación
    if (pagina < 1 || tamano < 1 || tamano > 100)
    {
        return Results.BadRequest(new
        {
            mensaje = "Página desde 1 y tamaño entre 1 y 100."
        });
    }

    // Validar rango de piezas
    if (minPiezas < 0 || maxPiezas < 0 ||
        (minPiezas.HasValue && maxPiezas.HasValue &&
         minPiezas.Value > maxPiezas.Value))
    {
        return Results.BadRequest(new
        {
            mensaje = "El rango de piezas no es válido."
        });
    }

    // Validar año
    if (anio < 0)
    {
        return Results.BadRequest(new
        {
            mensaje = "El año no puede ser negativo."
        });
    }

    // ======================================
    // OBTENER SETS DESDE MYSQL
    // ======================================

    IEnumerable<SetLego> consulta =
        await repo.ObtenerSetsAsync();

    // ======================================
    // FILTRO POR NOMBRE O NÚMERO
    // ======================================

    if (!string.IsNullOrWhiteSpace(buscar))
    {
        consulta = consulta.Where(s =>
            s.Nombre.Contains(
                buscar,
                StringComparison.OrdinalIgnoreCase)
            ||
            s.NumeroSet.Contains(
                buscar,
                StringComparison.OrdinalIgnoreCase));
    }

    // ======================================
    // FILTRO POR AÑO
    // ======================================

    if (anio.HasValue)
    {
        consulta = consulta.Where(
            s => s.Anio == anio.Value);
    }

    // ======================================
    // FILTRO POR TEMÁTICA
    // ======================================

    if (idTema.HasValue)
    {
        consulta = consulta.Where(
            s => s.IdTema == idTema.Value);
    }

    // ======================================
    // FILTRO POR MÍNIMO DE PIEZAS
    // ======================================

    if (minPiezas.HasValue)
    {
        consulta = consulta.Where(
            s => s.NumeroPiezas >= minPiezas.Value);
    }

    // ======================================
    // FILTRO POR MÁXIMO DE PIEZAS
    // ======================================

    if (maxPiezas.HasValue)
    {
        consulta = consulta.Where(
            s => s.NumeroPiezas <= maxPiezas.Value);
    }

    // ======================================
    // ORDEN Y PAGINACIÓN
    // ======================================

    consulta = consulta.OrderBy(s => s.NumeroSet);

    int total = consulta.Count();

    int totalPaginas =
        (int)Math.Ceiling((double)total / tamano);

    var resultados = consulta
        .Skip((pagina - 1) * tamano)
        .Take(tamano)
        .ToList();

    // Mantener el JSON esperado por WPF
    return Results.Ok(new
    {
        pagina,
        tamano,
        total,
        totalPaginas,
        tieneAnterior = pagina > 1,
        tieneSiguiente = pagina < totalPaginas,
        resultados
    });
});

// ==========================================
// API REST - DETALLE COMPLETO
// ORIGEN: MYSQL
// ==========================================

app.MapGet("/api/sets/detalle/{numero}",
    async (string numero, RepositorioLegoMySql repo) =>
    {
        var set =
            await repo.ObtenerSetPorNumeroAsync(numero);

        if (set == null)
        {
            return Results.NotFound(new
            {
                mensaje = "Set LEGO no encontrado"
            });
        }

        // Obtener temática real desde MySQL
        var temas = await repo.ObtenerTemasAsync();

        var tema = temas.FirstOrDefault(
            t => t.IdTema == set.IdTema);

        // Mantener exactamente las propiedades
        // que utiliza el popup de WPF
        return Results.Ok(new
        {
            set.NumeroSet,
            set.Nombre,
            set.Anio,
            set.NumeroPiezas,
            set.ImagenUrl,
            set.IdTema,

            NombreTema =
                tema?.Nombre ?? "Sin temática",

            IdTemaPadre =
                tema?.IdTemaPadre,

            UrlRebrickable =
                "https://rebrickable.com/sets/" +
                Uri.EscapeDataString(set.NumeroSet) + "/"
        });
    });

// ==========================================
// API REST - SETS LEGO
// ==========================================

// ==========================================
// OBTENER TODOS LOS SETS
// COMPATIBILIDAD
// ==========================================

app.MapGet("/api/sets",
    async (RepositorioLegoMySql repo) =>
    {
        var sets = await repo.ObtenerSetsAsync();

        return Results.Ok(sets);
    });

// ==========================================
// OBTENER SET POR NÚMERO
// ==========================================

app.MapGet("/api/sets/{numero}",
    async (
        string numero,
        RepositorioLegoMySql repo) =>
    {
        var set =
            await repo.ObtenerSetPorNumeroAsync(numero);

        return set == null
            ? Results.NotFound(new
            {
                Mensaje = "Set LEGO no encontrado",
                Numero = numero
            })
            : Results.Ok(set);
    });

// ==========================================
// OBTENER TODAS LAS TEMÁTICAS
// ==========================================

app.MapGet("/api/temas",
    async (RepositorioLegoMySql repo) =>
    {
        var temas = await repo.ObtenerTemasAsync();

        return Results.Ok(temas);
    });

// ==========================================
// BUSCAR SETS POR NOMBRE
// COMPATIBILIDAD
// ==========================================

app.MapGet("/api/sets/buscar/{texto}",
    async (
        string texto,
        RepositorioLegoMySql repo) =>
    {
        // Mantener búsqueda y máximo 50 resultados
        var resultados =
            (await repo.ObtenerSetsAsync())
            .Where(s => s.Nombre.Contains(
                texto,
                StringComparison.OrdinalIgnoreCase))
            .Take(50)
            .ToList();

        return Results.Ok(resultados);
    });

// ==========================================
// RUTA ALTERNATIVA /todos
// ==========================================

app.MapGet("/todos",
    async (RepositorioLegoMySql repo) =>
    {
        return Results.Ok(
            await repo.ObtenerSetsAsync());
    });

// ==========================================
// CLIENTE MCP
// SE CONSERVA SIN MODIFICACIONES
// ==========================================

// ==========================================
// LISTAR HERRAMIENTAS MCP
// ==========================================

app.MapGet("/api/mcp/herramientas",
    async (LegoMcpClient mcp) =>
    {
        return Results.Ok(
            await mcp.ObtenerHerramientasAsync());
    });

// ==========================================
// OBTENER UN SET MEDIANTE MCP
// ==========================================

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
// BUSCAR SETS MEDIANTE MCP
// ==========================================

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
// MYSQL - ESTADO DE LA CONEXIÓN
// ==========================================

app.MapGet("/api/mysql/estado", async () =>
{
    try
    {
        string usuario =
            Environment.GetEnvironmentVariable(
                "LEGO_MYSQL_USER") ?? "root";

        string? password =
            Environment.GetEnvironmentVariable(
                "LEGO_MYSQL_PASSWORD");

        if (string.IsNullOrEmpty(password))
        {
            return Results.Problem(
                "No está configurada la contraseña MySQL.");
        }

        var configuracion =
            new MySqlConnectionStringBuilder
            {
                Server = "127.0.0.1",
                Port = 3306,
                Database = "lego_explorer",
                UserID = usuario,
                Password = password
            };

        await using var conexion =
            new MySqlConnection(
                configuracion.ConnectionString);

        await conexion.OpenAsync();

        await using var comando =
            new MySqlCommand(
                """
                SELECT
                    (SELECT COUNT(*) FROM sets),
                    (SELECT COUNT(*) FROM temas)
                """,
                conexion);

        await using var lector =
            await comando.ExecuteReaderAsync();

        await lector.ReadAsync();

        return Results.Ok(new
        {
            conexion = "correcta",
            baseDatos = "lego_explorer",
            totalSets = lector.GetInt64(0),
            totalTemas = lector.GetInt64(1),
            origen = "MySQL"
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine("ERROR MYSQL:");
        Console.WriteLine(ex.ToString());

        return Results.Problem(
            "Error al consultar MySQL. " +
            "Revisa la consola del Backend.");
    }
});

// ==========================================
// MYSQL - PAGINACIÓN ORIGINAL
// ==========================================

app.MapGet("/api/mysql/sets/pagina", async (
    RepositorioLegoMySql repositorio,
    int pagina = 1,
    int tamano = 24) =>
{
    if (pagina < 1 || tamano < 1 || tamano > 100)
    {
        return Results.BadRequest(
            "La página debe ser >= 1 y " +
            "el tamaño debe estar entre 1 y 100.");
    }

    var sets = await repositorio
        .ObtenerSetsPaginadosAsync(pagina, tamano);

    long total =
        await repositorio.ContarSetsAsync();

    return Results.Ok(new
    {
        pagina,
        tamano,
        total,
        totalPaginas =
            (long)Math.Ceiling((double)total / tamano),
        origen = "MySQL",
        resultados = sets
    });
});

// ==========================================
// MYSQL - OBTENER SET POR NÚMERO
// ==========================================

app.MapGet("/api/mysql/sets/{numero}", async (
    string numero,
    RepositorioLegoMySql repositorio) =>
{
    var set = await repositorio
        .ObtenerSetPorNumeroAsync(numero);

    return set is null
        ? Results.NotFound()
        : Results.Ok(set);
});

// ==========================================
// MYSQL - TEMÁTICAS
// ==========================================

app.MapGet("/api/mysql/temas", async (
    RepositorioLegoMySql repositorio) =>
{
    var temas =
        await repositorio.ObtenerTemasAsync();

    return Results.Ok(temas);
});

// ==========================================
// MYSQL - FILTRAR Y PAGINAR
// ==========================================

app.MapGet("/api/mysql/sets/filtrar", async (
    RepositorioLegoMySql repositorio,
    int pagina = 1,
    int tamano = 24,
    string? busqueda = null,
    int? idTema = null,
    int? anio = null) =>
{
    if (pagina < 1 || tamano < 1 || tamano > 100)
    {
        return Results.BadRequest(
            "Página o tamaño incorrectos.");
    }

    var (sets, total) =
        await repositorio.BuscarSetsPaginadosAsync(
            pagina, tamano, busqueda, idTema, anio);

    return Results.Ok(new
    {
        pagina,
        tamano,
        total,
        totalPaginas =
            (total + tamano - 1) / tamano,
        resultados = sets,
        origen = "MySQL"
    });
});


// ==========================================
// CHATBOT LEGO - LM STUDIO
// ==========================================

app.MapPost("/api/chat/preguntar", async (
    PreguntaChat solicitud,
    LegoChatService chat) =>
{
    if (string.IsNullOrWhiteSpace(solicitud.Pregunta))
    {
        return Results.BadRequest(new
        {
            mensaje = "Debes escribir una pregunta."
        });
    }

    try
    {
        string respuesta =
            await chat.PreguntarAsync(
                solicitud.Pregunta);

        return Results.Ok(new
        {
            pregunta = solicitud.Pregunta,
            respuesta,
            modelo = "qwen/qwen3-4b-2507",
            origen = "LM Studio"
        });
    }
    catch (HttpRequestException ex)
    {
        Console.Error.WriteLine(
            "Error LM Studio: " + ex);

        return Results.Problem(
            "No se pudo consultar LM Studio. " +
            "Comprueba que su servidor esté iniciado.",
            statusCode: 502);
    }
    catch (TaskCanceledException ex)
    {
        Console.Error.WriteLine(
            "Tiempo de espera LM Studio: " + ex);

        return Results.Problem(
            "LM Studio no respondió a tiempo.",
            statusCode: 504);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(
            "Error chatbot: " + ex);

        return Results.Problem(
            "Error al generar la respuesta.",
            statusCode: 500);
    }
});

// ==========================================
// INICIAR SERVIDOR
// ==========================================

app.Run();

public record PreguntaChat(string Pregunta);