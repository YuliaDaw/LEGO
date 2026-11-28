
using LEGO.Modelo;
using MySqlConnector;

namespace LEGO.Repositorio;

public class RepositorioUsuariosMySql
{
    // ==========================================
    // CONEXIÓN A MYSQL
    // ==========================================

    private static MySqlConnection CrearConexion()
    {
        string usuario =
            Environment.GetEnvironmentVariable(
                "LEGO_MYSQL_USER") ?? "";

        string password =
            Environment.GetEnvironmentVariable(
                "LEGO_MYSQL_PASSWORD") ?? "";

        if (string.IsNullOrWhiteSpace(usuario) ||
            string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Faltan las credenciales MySQL. " +
                "Comprueba LEGO_MYSQL_USER y " +
                "LEGO_MYSQL_PASSWORD.");
        }

        var configuracion =
            new MySqlConnectionStringBuilder
            {
                Server = "127.0.0.1",
                Port = 3306,
                Database = "lego_explorer",
                UserID = usuario,
                Password = password,
                SslMode = MySqlSslMode.Preferred
            };

        return new MySqlConnection(
            configuracion.ConnectionString);
    }

    // ==========================================
    // COMPROBAR NOMBRE DE USUARIO
    // ==========================================

    public async Task<bool> ExisteNombreUsuarioAsync(
        string nombreUsuario)
    {
        await using var conexion = CrearConexion();
        await conexion.OpenAsync();

        const string sql = """
            SELECT COUNT(*)
            FROM usuarios
            WHERE nombre_usuario = @nombre
            """;

        await using var comando =
            new MySqlCommand(sql, conexion);

        comando.Parameters.AddWithValue(
            "@nombre", nombreUsuario);

        long total = Convert.ToInt64(
            await comando.ExecuteScalarAsync());

        return total > 0;
    }

    // ==========================================
    // COMPROBAR CORREO ELECTRÓNICO
    // ==========================================

    public async Task<bool> ExisteEmailAsync(
        string email)
    {
        await using var conexion = CrearConexion();
        await conexion.OpenAsync();

        const string sql = """
            SELECT COUNT(*)
            FROM usuarios
            WHERE email = @email
            """;

        await using var comando =
            new MySqlCommand(sql, conexion);

        comando.Parameters.AddWithValue(
            "@email", email);

        long total = Convert.ToInt64(
            await comando.ExecuteScalarAsync());

        return total > 0;
    }

    // ==========================================
    // REGISTRAR USUARIO
    // ==========================================

    public async Task<long> RegistrarUsuarioAsync(
        Usuario usuario)
    {
        await using var conexion = CrearConexion();
        await conexion.OpenAsync();

        const string sql = """
            INSERT INTO usuarios
                (nombre_usuario, email, password_hash)
            VALUES
                (@nombre, @email, @passwordHash)
            """;

        await using var comando =
            new MySqlCommand(sql, conexion);

        comando.Parameters.AddWithValue(
            "@nombre", usuario.NombreUsuario);

        comando.Parameters.AddWithValue(
            "@email", usuario.Email);

        comando.Parameters.AddWithValue(
            "@passwordHash", usuario.PasswordHash);

        await comando.ExecuteNonQueryAsync();

        // ID asignado por AUTO_INCREMENT
        return comando.LastInsertedId;
    }

    // ==========================================
    // BUSCAR USUARIO PARA INICIO DE SESIÓN
    // ==========================================

    public async Task<Usuario?> ObtenerPorLoginAsync(
        string identificador)
    {
        await using var conexion = CrearConexion();
        await conexion.OpenAsync();

        const string sql = """
            SELECT
                id,
                nombre_usuario,
                email,
                password_hash,
                fecha_registro,
                activo
            FROM usuarios
            WHERE nombre_usuario = @identificador
               OR email = @identificador
            LIMIT 1
            """;

        await using var comando =
            new MySqlCommand(sql, conexion);

        comando.Parameters.AddWithValue(
            "@identificador", identificador);

        await using var lector =
            await comando.ExecuteReaderAsync();

        if (!await lector.ReadAsync())
        {
            return null;
        }

        return new Usuario
        {
            Id = lector.GetInt64(
                lector.GetOrdinal("id")),

            NombreUsuario = lector.GetString(
                lector.GetOrdinal("nombre_usuario")),

            Email = lector.GetString(
                lector.GetOrdinal("email")),

            PasswordHash = lector.GetString(
                lector.GetOrdinal("password_hash")),

            FechaRegistro = lector.GetDateTime(
                lector.GetOrdinal("fecha_registro")),

            Activo = lector.GetBoolean(
                lector.GetOrdinal("activo"))
        };
    }
}
