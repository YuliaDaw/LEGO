
namespace LEGO.Modelo;

public class Tema
{
    public int IdTema { get; set; }
    public string Nombre { get; set; } = "";
    public int? IdTemaPadre { get; set; }
}
