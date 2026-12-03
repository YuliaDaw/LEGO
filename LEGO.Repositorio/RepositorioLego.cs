using CsvHelper;
using LEGO.Modelo;
using System.Globalization;

namespace LEGO.Repositorio;

public class RepositorioLego
{
    private readonly string carpetaDatos;

    public RepositorioLego()
    {
        // El Backend y la consola tienen carpetas de salida diferentes.
        // Resolver Datos de forma compatible con ambos proyectos.
        carpetaDatos = BuscarCarpetaDatos();
    }

    private static string BuscarCarpetaDatos()
    {
        foreach (string inicio in new[]
        {
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        })
        {
            DirectoryInfo? directorio = new DirectoryInfo(inicio);
            for (int nivel = 0; directorio is not null && nivel < 8;
                 nivel++, directorio = directorio.Parent)
            {
                foreach (string candidata in new[]
                {
                    Path.Combine(directorio.FullName, "Datos"),
                    Path.Combine(directorio.FullName, "LEGO.Repositorio", "Datos"),
                    Path.Combine(directorio.FullName, "LEGO.Frontend.Consola", "Datos"),
                    Path.Combine(directorio.FullName, "LEGO.Backend", "Datos")
                })
                {
                    if (File.Exists(Path.Combine(candidata, "sets.csv")) &&
                        File.Exists(Path.Combine(candidata, "themes.csv")))
                    {
                        return candidata;
                    }
                }
            }
        }

        throw new DirectoryNotFoundException(
            "No se han encontrado sets.csv y themes.csv en una carpeta Datos. " +
            "Copia ambos archivos a Datos junto al Backend o a la carpeta Datos de uno de los proyectos LEGO.");
    }

    public List<SetLego> ObtenerSets()
    {
        string ruta = Path.Combine(carpetaDatos, "sets.csv");

        using var lector = new StreamReader(ruta);
        using var csv = new CsvReader(lector, CultureInfo.InvariantCulture);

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
        using var csv = new CsvReader(lector, CultureInfo.InvariantCulture);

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
