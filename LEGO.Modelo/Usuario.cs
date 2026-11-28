
namespace LEGO.Modelo;

public class Usuario
{
    public long Id { get; set; }

    public string NombreUsuario { get; set; } = "";

    public string Email { get; set; } = "";

    public string PasswordHash { get; set; } = "";

    public DateTime FechaRegistro { get; set; }

    public bool Activo { get; set; } = true;
}
