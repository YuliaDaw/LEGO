using LEGO.Modelo;
using LEGO.Repositorio;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

namespace LEGO.McpServer.Tools;

[McpServerToolType]
public class LegoTools
{
    private readonly RepositorioLegoMySql _repositorio;

    public LegoTools(RepositorioLegoMySql repositorio)
    {
        _repositorio = repositorio;
    }

    // ==========================================
    // 1. BUSCAR SETS POR NOMBRE
    // ==========================================

    [McpServerTool(Name = "buscar_sets_lego")]
    [Description("Busca por texto en el nombre del set, referencia O nombre de temática, en una sola consulta a MySQL. Devuelve hasta 10 resultados.")]
    public async Task<List<SetLego>> BuscarSets(
        [Description("Texto de búsqueda libre: Marvel, Shrek, Technic, etc.; no es un ID de temática")] string nombre)
    {
        var (resultados, _) = await _repositorio.ConsultarSetsDinamicosAsync(
            nombre: nombre, limite: 10);
        return resultados;
    }

    // ==========================================
    // 2. OBTENER UN SET POR SU NÚMERO
    // ==========================================

    [McpServerTool(Name = "obtener_set_lego")]
    [Description("Obtiene la información de un set LEGO por su número.")]
    public async Task<SetLego?> ObtenerSet(
        [Description("Número del set, por ejemplo 001-1")] string numero)
    {
        return await _repositorio.ObtenerSetPorNumeroAsync(numero);
    }

    // ==========================================
    // 3. OBTENER TODAS LAS TEMÁTICAS
    // ==========================================

    [McpServerTool(Name = "obtener_temas_lego")]
    [Description("Lista todas las temáticas de LEGO; no sirve para buscar sets por nombre o franquicia.")]
    public async Task<List<Tema>> ObtenerTemas()
    {
        return await _repositorio.ObtenerTemasAsync();
    }

    // ==========================================
    // 4. BUSCAR SETS POR AÑO
    // ==========================================

    [McpServerTool(Name = "buscar_sets_por_anio")]
    [Description("Busca sets LEGO lanzados en un año determinado.")]
    public async Task<List<SetLego>> BuscarPorAnio(
        [Description("Año de lanzamiento, por ejemplo 2022")] int anio)
    {
        var sets = await _repositorio.ObtenerSetsAsync();
        return sets.Where(s => s.Anio == anio).Take(20).ToList();
    }

    // ==========================================
    // 5. BUSCAR SETS POR TEMÁTICA
    // ==========================================

    [McpServerTool(Name = "buscar_sets_por_tema")]
    [Description("Busca sets LEGO por el identificador de una temática.")]
    public async Task<List<SetLego>> BuscarPorTema(
        [Description("ID numérico de temática conocido y verificado, no se debe inventar a partir de un nombre")] int idTema)
    {
        var sets = await _repositorio.ObtenerSetsAsync();
        return sets.Where(s => s.IdTema == idTema).Take(20).ToList();
    }

    // ==========================================
    // 6. OBTENER ESTADÍSTICAS
    // ==========================================

    [McpServerTool(Name = "estadisticas_lego")]
    [Description("Devuelve estadísticas generales del dataset LEGO.")]
    public async Task<object> ObtenerEstadisticas()
    {
        var sets = await _repositorio.ObtenerSetsAsync();
        var temas = await _repositorio.ObtenerTemasAsync();
        return new
        {
            TotalSets = sets.Count,
            TotalTemas = temas.Count,
            TotalPiezas = sets.Sum(s => (long)s.NumeroPiezas),
            AnioMasAntiguo = sets.Count > 0 ? sets.Min(s => s.Anio) : 0,
            AnioMasReciente = sets.Count > 0 ? sets.Max(s => s.Anio) : 0,
            SetConMasPiezas = sets.OrderByDescending(s => s.NumeroPiezas).FirstOrDefault()
        };
    }

    // ==========================================
    // 7. CONSULTA FLEXIBLE: FILTROS COMBINABLES
    // Solo lectura. SQL parametrizado en repositorio.
    // ==========================================

    [McpServerTool(Name = "consultar_sets_lego")]
    [Description("Consulta REAL en MySQL, con filtros, recuento y ordenación. " +
                 "Cuando el usuario da un nombre libre (Marvel, Shrek, etc.), utiliza nombre: " +
                 "busca por nombre de set O referencia O nombre de temática simultáneamente. " +
                 "Combina ese OR con año/piezas mediante AND. " +
                 "Usa idTema solo si ya conoces su ID numérico real, nunca lo inventes. " +
                 "Permite 0 piezas, rangos y máximo 50 resultados.")]
    public async Task<object> ConsultarSets(
        [Description("Texto libre para buscar a la vez en nombre de set O referencia O nombre de temática; null sin filtro")] string? nombre = null,
        [Description("Año exacto de publicación; null para cualquier año")] int? anio = null,
        [Description("Número EXACTO de piezas (0 es válido); null para no filtrar exactamente")] int? numeroPiezas = null,
        [Description("Piezas mínimas inclusive; null sin mínimo")] int? minPiezas = null,
        [Description("Piezas máximas inclusive; null sin máximo")] int? maxPiezas = null,
        [Description("ID numérico de temática; null para cualquier tema")] int? idTema = null,
        [Description("Orden: numero, nombre, piezas_desc, piezas_asc, anio_desc, anio_asc")] string? ordenarPor = null,
        [Description("Resultados máximos de 1 a 50; por defecto 20")] int limite = 20)
    {
        var (resultados, total) = await _repositorio.ConsultarSetsDinamicosAsync(
            nombre, anio, numeroPiezas, minPiezas, maxPiezas, idTema, ordenarPor, limite);
        return new { total, resultados };
    }
}
