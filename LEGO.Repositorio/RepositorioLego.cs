using CsvHelper;
using LEGO.Modelo;
using System.Globalization;

namespace LEGO.Repositorio;

public class RepositorioLego
{
    private readonly string carpetaDatos;

    public RepositorioLego()
    {
        carpetaDatos = Path.Combine(
            AppContext.BaseDirectory, "Datos");
    }

    public List<SetLego> ObtenerSets()
    {
        string ruta = Path.Combine(carpetaDatos, "sets.csv");

        using var lector = new StreamReader(ruta);
        using var csv = new CsvHelper.CsvReader(
            lector, CultureInfo.InvariantCulture);

        var resultado = new List<SetLego>();

        csv.Read();
        csv.ReadHeader();

        while (csv.Read())
        {
            resultado.Add(new SetLego
            {
                NumeroSet = csv.GetField("set_num") ?? "",
                Nombre = csv.GetField("name") ?? "",
                Anio = csv.GetField<int>("year"),
                IdTema = csv.GetField<int>("theme_id"),
                NumeroPiezas = csv.GetField<int>("num_parts"),
                ImagenUrl = csv.GetField("img_url")
            });
        }

        return resultado;
    }

    public List<Tema> ObtenerTemas()
    {
        string ruta = Path.Combine(carpetaDatos, "themes.csv");

        using var lector = new StreamReader(ruta);
        using var csv = new CsvHelper.CsvReader(
            lector, CultureInfo.InvariantCulture);

        var resultado = new List<Tema>();

        csv.Read();
        csv.ReadHeader();

        while (csv.Read())
        {
            resultado.Add(new Tema
            {
                IdTema = csv.GetField<int>("id"),
                Nombre = csv.GetField("name") ?? "",
                IdTemaPadre = csv.GetField<int?>("parent_id")
            });
        }

        return resultado;
    }
}
