using MySqlConnector;
using LEGO.Repositorio;
using LEGO.Backend.Services;
using LEGO.Modelo;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;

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
// REPOSITORIO DE USUARIOS
// ==========================================

builder.Services.AddSingleton<RepositorioUsuariosMySql>();

// Hash seguro de contraseñas (ASP.NET Core Identity / PBKDF2)
builder.Services.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();


// ==========================================
// AUTENTICACIÓN JWT (CONSOLA Y WPF)
// ==========================================
// Variable necesaria: LEGO_JWT_KEY (clave aleatoria en Base64, >=32 bytes).
// No se guarda ningún secreto en el código ni en el repositorio.
/*string? jwtKeyBase64 = Environment.GetEnvironmentVariable("LEGO_JWT_KEY");
if (string.IsNullOrWhiteSpace(jwtKeyBase64))
    throw new InvalidOperationException(
        "Falta LEGO_JWT_KEY. Configura una clave JWT segura en Base64.");

byte[] jwtKey;
try { jwtKey = Convert.FromBase64String(jwtKeyBase64); }
catch (FormatException ex)
{
    throw new InvalidOperationException("LEGO_JWT_KEY debe contener Base64 válido.", ex);
}
if (jwtKey.Length < 32)
    throw new InvalidOperationException("LEGO_JWT_KEY debe tener al menos 32 bytes aleatorios.");
*/
// Clave JWT externa o, solo en Development, clave de pruebas.
string? jwtKeyBase64 = Environment.GetEnvironmentVariable("LEGO_JWT_KEY");

byte[] jwtKey;

if (!string.IsNullOrWhiteSpace(jwtKeyBase64))
{
    try
    {
        jwtKey = Convert.FromBase64String(jwtKeyBase64);
    }
    catch (FormatException ex)
    {
        throw new InvalidOperationException(
            "LEGO_JWT_KEY debe contener Base64 válido.", ex);
    }
}
else if (builder.Environment.IsDevelopment())
{
    string claveDesarrollo = builder.Configuration["Jwt:Key"]
        ?? throw new InvalidOperationException(
            "Falta Jwt:Key en appsettings.Development.json.");

    jwtKey = System.Text.Encoding.UTF8.GetBytes(claveDesarrollo);
}
else
{
    throw new InvalidOperationException(
        "Falta LEGO_JWT_KEY.");
}

if (jwtKey.Length < 32)
    throw new InvalidOperationException(
        "La clave JWT debe tener al menos 32 bytes.");
//fin meter clave
const string jwtIssuer = "LEGO.Backend";
const string jwtAudience = "LEGO.Clientes";
var signingKey = new SymmetricSecurityKey(jwtKey);

builder.Services.AddSingleton(new JwtTokenService(signingKey, jwtIssuer, jwtAudience));
builder.Services.AddSingleton<JwtRevocationService>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtTokenService.ClaimNombre
        };
        // El logout invalida la sesión incluso antes de la expiración.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                string? jti = context.Principal?.FindFirst("jti")?.Value;
                var revocados = context.HttpContext.RequestServices
                    .GetRequiredService<JwtRevocationService>();
                if (string.IsNullOrEmpty(jti) || revocados.EstaRevocado(jti))
                    context.Fail("Token revocado o sin identificador.");
                return Task.CompletedTask;
            }
        };
    });

// Política de respaldo: cualquier endpoint es privado salvo AllowAnonymous explícito.
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder(
        JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .Build();
});

// ==========================================
// CHATBOT - LM STUDIO
// ==========================================

builder.Services.AddHttpClient<LegoChatService>();

var app = builder.Build();

// ==========================================
// ACTIVAR AUTENTICACIÓN
// ==========================================

app.UseAuthentication();
app.UseAuthorization();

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
}).AllowAnonymous();

// ==========================================
// API REST - PAGINACIÓN Y FILTROS
// ORIGEN: MYSQL (por defecto) O CSV (origen=csv)
// ==========================================

app.MapGet("/api/sets/pagina", async (
    RepositorioLegoMySql repo,
    RepositorioLego repoCsv,
    int pagina = 1,
    int tamano = 24,
    string? buscar = null,
    int? anio = null,
    int? idTema = null,
    int? minPiezas = null,
    int? maxPiezas = null,
    string? origen = null) =>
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
    // OBTENER SETS DEL ORIGEN SELECCIONADO
    // No afecta a otros usuarios ni a las operaciones de gestión MySQL.
    // ======================================

    bool usarCsv = string.Equals(origen, "csv", StringComparison.OrdinalIgnoreCase);
    IEnumerable<SetLego> consulta = usarCsv
        ? repoCsv.ObtenerSets()
        : await repo.ObtenerSetsAsync();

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
        origen = usarCsv ? "csv" : "mysql",
        resultados
    });
});

// ==========================================
// API REST - DETALLE COMPLETO
// ORIGEN: MYSQL O CSV SEGÚN QUERY STRING
// ==========================================

app.MapGet("/api/sets/detalle/{numero}",
    async (string numero, RepositorioLegoMySql repo,
        RepositorioLego repoCsv, string? origen = null) =>
    {
        bool usarCsv = string.Equals(origen, "csv", StringComparison.OrdinalIgnoreCase);
        var set = usarCsv
            ? repoCsv.ObtenerSets().FirstOrDefault(s =>
                string.Equals(s.NumeroSet, numero, StringComparison.OrdinalIgnoreCase))
            : await repo.ObtenerSetPorNumeroAsync(numero);

        if (set == null)
        {
            return Results.NotFound(new
            {
                mensaje = "Set LEGO no encontrado"
            });
        }

        // Obtener temática del mismo origen que el set.
        var temas = usarCsv
            ? repoCsv.ObtenerTemas()
            : await repo.ObtenerTemasAsync();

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
    async (RepositorioLegoMySql repo, RepositorioLego repoCsv, string? origen = null) =>
    {
        var sets = string.Equals(origen, "csv", StringComparison.OrdinalIgnoreCase)
            ? repoCsv.ObtenerSets()
            : await repo.ObtenerSetsAsync();

        return Results.Ok(sets);
    });

// ==========================================
// OBTENER SET POR NÚMERO
// ==========================================

app.MapGet("/api/sets/{numero}",
    async (
        string numero, RepositorioLegoMySql repo,
        RepositorioLego repoCsv, string? origen = null) =>
    {
        var set = string.Equals(origen, "csv", StringComparison.OrdinalIgnoreCase)
            ? repoCsv.ObtenerSets().FirstOrDefault(s =>
                string.Equals(s.NumeroSet, numero, StringComparison.OrdinalIgnoreCase))
            : await repo.ObtenerSetPorNumeroAsync(numero);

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
    async (RepositorioLegoMySql repo, RepositorioLego repoCsv, string? origen = null) =>
    {
        var temas = string.Equals(origen, "csv", StringComparison.OrdinalIgnoreCase)
            ? repoCsv.ObtenerTemas()
            : await repo.ObtenerTemasAsync();

        return Results.Ok(temas);
    });

// ==========================================
// BUSCAR SETS POR NOMBRE
// COMPATIBILIDAD
// ==========================================

app.MapGet("/api/sets/buscar/{texto}",
    async (
        string texto, RepositorioLegoMySql repo,
        RepositorioLego repoCsv, string? origen = null) =>
    {
        // Mantener búsqueda y máximo 50 resultados
        var sets = string.Equals(origen, "csv", StringComparison.OrdinalIgnoreCase)
            ? repoCsv.ObtenerSets()
            : await repo.ObtenerSetsAsync();
        var resultados =
            sets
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
    async (RepositorioLegoMySql repo, RepositorioLego repoCsv, string? origen = null) =>
    {
        return Results.Ok(
            string.Equals(origen, "csv", StringComparison.OrdinalIgnoreCase)
                ? repoCsv.ObtenerSets()
                : await repo.ObtenerSetsAsync());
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
// GESTIÓN DE SETS - COMPATIBILIDAD DE RUTA CSRF
// Con autenticación Bearer no se necesita CSRF.
// La ruta se conserva para identificar a clientes aún no migrados.
// ==========================================

app.MapGet("/api/sets/gestionar/csrf", () =>
    Results.Ok(new { token = (string?)null, mensaje = "Bearer JWT no requiere token CSRF." }))
    .RequireAuthorization();

// ==========================================
// GESTIÓN DE SETS - AÑADIR
// ==========================================

app.MapPost("/api/sets/gestionar", async (
    GestionSetSolicitud solicitud,
    RepositorioLegoMySql repo) =>
{
    string? error = ValidarSetGestion(solicitud);
    if (error != null)
        return Results.BadRequest(new { mensaje = error });

    var set = ConvertirSetGestion(solicitud);

    try
    {
        await repo.CrearSetAsync(set);
        return Results.Created(
            $"/api/sets/detalle/{Uri.EscapeDataString(set.NumeroSet)}",
            new { mensaje = "Set creado correctamente.", set });
    }
    catch (MySqlException ex) when (ex.Number == 1062)
    {
        return Results.Conflict(new { mensaje = "Ya existe un set con esa referencia." });
    }
    catch (MySqlException ex) when (ex.Number == 1452)
    {
        return Results.BadRequest(new { mensaje = "La temática indicada no existe." });
    }
    catch (MySqlException ex) when (ex.Number == 1406)
    {
        return Results.BadRequest(new { mensaje = "Alguno de los campos supera la longitud admitida en MySQL." });
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("[SETS] Error al crear: " + ex);
        return Results.Problem("No se pudo crear el set.", statusCode: 500);
    }
}).RequireAuthorization();

// ==========================================
// GESTIÓN DE SETS - EDITAR
// La referencia forma parte de la identidad
// del registro y no se modifica.
// ==========================================

app.MapPut("/api/sets/gestionar/{numero}", async (
    string numero,
    GestionSetSolicitud solicitud,
    RepositorioLegoMySql repo) =>
{
    string? error = ValidarSetGestion(solicitud);
    if (error != null)
        return Results.BadRequest(new { mensaje = error });

    if (!string.Equals(numero, solicitud.NumeroSet.Trim(), StringComparison.Ordinal))
        return Results.BadRequest(new { mensaje = "La referencia del set no se puede modificar." });

    var set = ConvertirSetGestion(solicitud);

    try
    {
        bool actualizado = await repo.ActualizarSetAsync(numero, set);
        if (!actualizado)
            return Results.NotFound(new { mensaje = "El set no existe." });

        return Results.Ok(new { mensaje = "Set actualizado correctamente.", set });
    }
    catch (MySqlException ex) when (ex.Number == 1452)
    {
        return Results.BadRequest(new { mensaje = "La temática indicada no existe." });
    }
    catch (MySqlException ex) when (ex.Number == 1406)
    {
        return Results.BadRequest(new { mensaje = "Alguno de los campos supera la longitud admitida en MySQL." });
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("[SETS] Error al actualizar: " + ex);
        return Results.Problem("No se pudo actualizar el set.", statusCode: 500);
    }
}).RequireAuthorization();

// ==========================================
// GESTIÓN DE SETS - ELIMINAR
// ==========================================

app.MapDelete("/api/sets/gestionar/{numero}", async (
    string numero,
    RepositorioLegoMySql repo) =>
{
    if (string.IsNullOrWhiteSpace(numero))
        return Results.BadRequest(new { mensaje = "Indica la referencia del set." });

    try
    {
        bool eliminado = await repo.EliminarSetAsync(numero);
        if (!eliminado)
            return Results.NotFound(new { mensaje = "El set no existe." });

        return Results.Ok(new { mensaje = "Set eliminado correctamente.", referencia = numero });
    }
    catch (MySqlException ex) when (ex.Number == 1451)
    {
        return Results.Conflict(new { mensaje = "No se puede eliminar el set porque tiene registros asociados." });
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("[SETS] Error al eliminar: " + ex);
        return Results.Problem("No se pudo eliminar el set.", statusCode: 500);
    }
}).RequireAuthorization();

// ==========================================
// USUARIOS - REGISTRO
// ==========================================

app.MapPost("/api/usuarios/registro", async (
    RegistroUsuarioSolicitud solicitud,
    RepositorioUsuariosMySql usuarios,
    IPasswordHasher<Usuario> hasher) =>
{
    if (solicitud is null ||
        string.IsNullOrWhiteSpace(solicitud.NombreUsuario) ||
        string.IsNullOrWhiteSpace(solicitud.Email) ||
        string.IsNullOrEmpty(solicitud.Password))
    {
        return Results.BadRequest(new
        {
            mensaje = "Nombre de usuario, email y contraseña son obligatorios."
        });
    }

    string nombre = solicitud.NombreUsuario.Trim();
    string email = solicitud.Email.Trim().ToLowerInvariant();

    // No permitir '@' en nombres para evitar ambigüedad
    // al iniciar sesión por nombre de usuario o email.
    if (nombre.Length < 3 || nombre.Length > 100 ||
        !Regex.IsMatch(nombre, @"^[\p{L}\p{N}._-]+$"))
    {
        return Results.BadRequest(new
        {
            mensaje = "El nombre de usuario debe tener entre 3 y 100 caracteres y solo puede contener letras, números, puntos, guiones y guiones bajos."
        });
    }

    if (email.Length > 255 || !new EmailAddressAttribute().IsValid(email))
    {
        return Results.BadRequest(new
        {
            mensaje = "Introduce un email válido (máximo 255 caracteres)."
        });
    }

    if (solicitud.Password.Length != 6)
    {
        return Results.BadRequest(new
        {
            mensaje = "La contraseña debe tener exactamente 6 caracteres."
        });
    }

    try
    {
        if (await usuarios.ExisteNombreUsuarioAsync(nombre))
        {
            return Results.Conflict(new
            {
                mensaje = "El nombre de usuario ya está registrado."
            });
        }

        if (await usuarios.ExisteEmailAsync(email))
        {
            return Results.Conflict(new
            {
                mensaje = "El email ya está registrado."
            });
        }

        var usuario = new Usuario
        {
            NombreUsuario = nombre,
            Email = email,
            Activo = true
        };

        usuario.PasswordHash = hasher.HashPassword(
            usuario, solicitud.Password);

        long id = await usuarios.RegistrarUsuarioAsync(usuario);

        // Nunca devolver la contraseña ni su hash.
        return Results.Created($"/api/usuarios/{id}", new
        {
            id,
            nombreUsuario = nombre,
            email,
            mensaje = "Usuario registrado correctamente."
        });
    }
    catch (MySqlException ex) when (ex.Number == 1062)
    {
        // Por concurrencia, la base de datos es quien
        // garantiza finalmente la unicidad.
        return Results.Conflict(new
        {
            mensaje = "El nombre de usuario o el email ya existe."
        });
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("[USUARIOS] Error al registrar: " + ex);
        return Results.Problem(
            "No se pudo registrar el usuario.", statusCode: 500);
    }
}).AllowAnonymous();

// ==========================================
// USUARIOS - COMPROBAR CREDENCIALES
// ==========================================

app.MapPost("/api/usuarios/login", async (
    LoginUsuarioSolicitud solicitud,
    RepositorioUsuariosMySql usuarios,
    IPasswordHasher<Usuario> hasher,
    JwtTokenService tokens) =>
{
    if (solicitud is null ||
        string.IsNullOrWhiteSpace(solicitud.Identificador) ||
        string.IsNullOrEmpty(solicitud.Password))
    {
        return Results.BadRequest(new
        {
            mensaje = "Indica tu usuario o email y contraseña."
        });
    }

    try
    {
        var usuario = await usuarios.ObtenerPorLoginAsync(
            solicitud.Identificador.Trim());

        // Mensaje idéntico para no revelar qué usuarios existen.
        if (usuario is null || !usuario.Activo)
        {
            return Results.Unauthorized();
        }

        PasswordVerificationResult verificacion =
            hasher.VerifyHashedPassword(
                usuario, usuario.PasswordHash, solicitud.Password);

        if (verificacion == PasswordVerificationResult.Failed)
        {
            return Results.Unauthorized();
        }

        // Se crea un token firmado para consola y WPF.
        var token = tokens.CrearToken(usuario);
        return Results.Ok(new
        {
            mensaje = "Sesión iniciada correctamente.",
            token = token.Token,
            tokenType = "Bearer",
            expiresAtUtc = token.ExpiresAtUtc,
            usuario = new
            {
                usuario.Id,
                usuario.NombreUsuario,
                usuario.Email,
                usuario.Activo
            }
        });
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("[USUARIOS] Error al iniciar sesión: " + ex);
        return Results.Problem(
            "No se pudo comprobar el inicio de sesión.", statusCode: 500);
    }
}).AllowAnonymous();

// ==========================================
// USUARIOS - SESIÓN ACTUAL
// ==========================================

app.MapGet("/api/usuarios/actual", (HttpContext context) =>
{
    var usuario = context.User;

    return Results.Ok(new
    {
        id = usuario.FindFirst(JwtTokenService.ClaimId)?.Value,
        nombreUsuario = usuario.Identity?.Name,
        email = usuario.FindFirst(JwtTokenService.ClaimEmail)?.Value,
        autenticado = usuario.Identity?.IsAuthenticated == true
    });
}).RequireAuthorization();

// ==========================================
// USUARIOS - CERRAR SESIÓN
// ==========================================

app.MapPost("/api/usuarios/logout", (
    HttpContext context, JwtRevocationService revocados) =>
{
    string? jti = context.User.FindFirst("jti")?.Value;
    long? exp = long.TryParse(context.User.FindFirst("exp")?.Value,
        out long expValor) ? expValor : null;
    if (!string.IsNullOrWhiteSpace(jti) && exp.HasValue)
        revocados.Revocar(jti, DateTimeOffset.FromUnixTimeSeconds(exp.Value));

    return Results.Ok(new { mensaje = "Sesión cerrada correctamente." });
}).RequireAuthorization();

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
            //modelo = "qwen3-0.6b",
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
// VALIDACIÓN DE LOS DATOS DE GESTIÓN
// ==========================================

static string? ValidarSetGestion(GestionSetSolicitud? set)
{
    if (set is null)
        return "Los datos del set son obligatorios.";

    if (string.IsNullOrWhiteSpace(set.NumeroSet) || set.NumeroSet.Length > 50)
        return "La referencia es obligatoria y no debe superar 50 caracteres.";

    if (string.IsNullOrWhiteSpace(set.Nombre) || set.Nombre.Length > 255)
        return "El nombre es obligatorio y no debe superar 255 caracteres.";

    if (set.Anio < 1900 || set.Anio > 2100)
        return "Indica un año válido entre 1900 y 2100.";

    if (set.IdTema <= 0)
        return "Debes indicar una temática válida.";

    if (set.NumeroPiezas < 0)
        return "El número de piezas no puede ser negativo.";

    if (!string.IsNullOrWhiteSpace(set.ImagenUrl))
    {
        if (set.ImagenUrl.Length > 2000 ||
            !Uri.TryCreate(set.ImagenUrl, UriKind.Absolute, out var imagen) ||
            imagen.Scheme != Uri.UriSchemeHttps)
        {
            return "La imagen debe ser una URL HTTPS válida (máximo 2000 caracteres).";
        }
    }

    return null;
}

static SetLego ConvertirSetGestion(GestionSetSolicitud solicitud)
{
    return new SetLego
    {
        NumeroSet = solicitud.NumeroSet.Trim(),
        Nombre = solicitud.Nombre.Trim(),
        Anio = solicitud.Anio,
        IdTema = solicitud.IdTema,
        NumeroPiezas = solicitud.NumeroPiezas,
        ImagenUrl = solicitud.ImagenUrl?.Trim() ?? ""
    };
}

// ==========================================
// INICIAR SERVIDOR
// ==========================================

app.Run();

public record PreguntaChat(string Pregunta);

// Modelos de entrada para la API de usuarios.
public record RegistroUsuarioSolicitud(
    string NombreUsuario, string Email, string Password);

public record LoginUsuarioSolicitud(
    string Identificador, string Password);
// Datos de entrada para creación y edición.
public record GestionSetSolicitud(
    string NumeroSet,
    string Nombre,
    int Anio,
    int IdTema,
    int NumeroPiezas,
    string? ImagenUrl);
