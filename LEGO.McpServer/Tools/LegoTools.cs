
using LEGO.Modelo;
using LEGO.Repositorio;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace LEGO.McpServer.Tools;

[McpServerToolType]
public class LegoTools
{
    private readonly RepositorioLego _repositorio;

    public LegoTools(RepositorioLego repositorio)
    {
        _repositorio = repositorio;
    }

    // 1. Buscar sets por nombre
    [McpServerTool(Name = "buscar_sets_lego")]
    [Description("Busca sets LEGO por nombre y devuelve hasta 10 resultados.")]
    public List<SetLego> BuscarSets(
        [Description("Nombre o texto que se quiere buscar")]
        string nombre)
    {
        return _repositorio.ObtenerSets()
            .Where(s => s.Nombre.Contains(
                nombre,
                StringComparison.OrdinalIgnoreCase))
            .Take(10)
            .ToList();
    }

    // 2. Obtener un set por su número
    [McpServerTool(Name = "obtener_set_lego")]
    [Description("Obtiene la información de un set LEGO por su número.")]
    public SetLego? ObtenerSet(
        [Description("Número del set, por ejemplo 001-1")]
        string numero)
    {
        return _repositorio.ObtenerSets()
            .FirstOrDefault(s =>
                s.NumeroSet.Equals(
                    numero,
                    StringComparison.OrdinalIgnoreCase));
    }

    // 3. Obtener todas las temáticas
    [McpServerTool(Name = "obtener_temas_lego")]
    [Description("Devuelve todas las temáticas de LEGO.")]
    public List<Tema> ObtenerTemas()
    {
        return _repositorio.ObtenerTemas();
    }

    // 4. Buscar sets por año
    [McpServerTool(Name = "buscar_sets_por_anio")]
    [Description("Busca sets LEGO lanzados en un año determinado.")]
    public List<SetLego> BuscarPorAnio(
        [Description("Año de lanzamiento, por ejemplo 2022")]
        int anio)
    {
        return _repositorio.ObtenerSets()
            .Where(s => s.Anio == anio)
            .Take(20)
            .ToList();
    }

    // 5. Buscar sets por temática
    [McpServerTool(Name = "buscar_sets_por_tema")]
    [Description("Busca sets LEGO por el identificador de una temática.")]
    public List<SetLego> BuscarPorTema(
        [Description("Identificador de la temática")]
        int idTema)
    {
        return _repositorio.ObtenerSets()
            .Where(s => s.IdTema == idTema)
            .Take(20)
            .ToList();
    }

    // 6. Obtener estadísticas
    [McpServerTool(Name = "estadisticas_lego")]
    [Description("Devuelve estadísticas generales del dataset LEGO.")]
    public object ObtenerEstadisticas()
    {
        var sets = _repositorio.ObtenerSets();
        var temas = _repositorio.ObtenerTemas();

        return new
        {
            TotalSets = sets.Count,
            TotalTemas = temas.Count,
            TotalPiezas = sets.Sum(s => (long)s.NumeroPiezas),
            AnioMasAntiguo = sets.Min(s => s.Anio),
            AnioMasReciente = sets.Max(s => s.Anio),
            SetConMasPiezas = sets
                .OrderByDescending(s => s.NumeroPiezas)
                .FirstOrDefault()
        };
    }
}
