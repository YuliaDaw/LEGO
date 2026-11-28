
namespace LEGO.Frontend.WPF;

public class DetalleSetLego
{
    public string NumeroSet { get; set; } = "";

    public string Nombre { get; set; } = "";

    public int Anio { get; set; }

    public int NumeroPiezas { get; set; }

    public string? ImagenUrl { get; set; }

    public int IdTema { get; set; }

    public string NombreTema { get; set; } = "";

    public int? IdTemaPadre { get; set; }

    public string UrlRebrickable { get; set; } = "";

    public string Descripcion { get; set; } = "";
}
