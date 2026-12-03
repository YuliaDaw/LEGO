using LEGO.Frontend.Consola;

// El menú pregunta si se desea consultar CSV (S) o MySQL (N).
// Permite cambiar el origen durante la ejecución sin modificar los datos.
try
{
    await SelectorOrigenConsola.EjecutarAsync();
}
catch (Exception ex)
{
    Console.WriteLine($"ERROR: {ex.Message}");
}

Console.WriteLine("\nPulsa ENTER para salir...");
Console.ReadLine();
