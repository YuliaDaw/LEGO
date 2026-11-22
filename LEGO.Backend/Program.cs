
using LEGO.Repositorio;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolver =
        new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver();
});

// Registrar el repositorio
builder.Services.AddSingleton<RepositorioLego>();

var app = builder.Build();

// Página principal
app.MapGet("/", () => "API LEGO funcionando");

// Obtener todos los sets
app.MapGet("/api/sets", (RepositorioLego repo) =>
{
    return repo.ObtenerSets();
});

// Obtener un set por número
app.MapGet("/api/sets/{numero}", (
    string numero,
    RepositorioLego repo) =>
{
    var set = repo.ObtenerSets()
        .FirstOrDefault(s => s.NumeroSet == numero);

    return set == null
        ? Results.NotFound()
        : Results.Ok(set);
});

// Obtener todas las temáticas
app.MapGet("/api/temas", (RepositorioLego repo) =>
{
    return repo.ObtenerTemas();
});

// Buscar sets por nombre
app.MapGet("/api/sets/buscar/{texto}", (
    string texto,
    RepositorioLego repo) =>
{
    return repo.ObtenerSets()
        .Where(s => s.Nombre.Contains(
            texto,
            StringComparison.OrdinalIgnoreCase))
        .Take(50)
        .ToList();
});

app.MapGet("/todos", (RepositorioLego repo) =>
{
    return repo.ObtenerSets();
});


app.Run();
