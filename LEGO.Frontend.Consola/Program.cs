
using LEGO.Repositorio;

Console.WriteLine("=== LEGO EXPLORER ===");

var repositorio = new RepositorioLego();

try
{
    var sets = repositorio.ObtenerSets();
    var temas = repositorio.ObtenerTemas();

    Console.WriteLine($"Total de sets: {sets.Count}");
    Console.WriteLine($"Total de temáticas: {temas.Count}");

    Console.WriteLine("\nPrimeros 5 sets:");

    foreach (var set in sets.Take(5))
    {
        Console.WriteLine(
            $"{set.NumeroSet} - {set.Nombre} " +
            $"({set.Anio}) - {set.NumeroPiezas} piezas");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"ERROR: {ex.Message}");
}

Console.WriteLine("\nPulsa ENTER para salir...");
Console.ReadLine();
