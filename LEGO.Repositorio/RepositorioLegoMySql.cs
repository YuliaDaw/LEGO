
using LEGO.Modelo;
using MySqlConnector;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace LEGO.Repositorio
{
    public class RepositorioLegoMySql
    {
        private readonly string _cadenaConexion;

        public RepositorioLegoMySql()
        {
            string usuario =
                Environment.GetEnvironmentVariable(
                    "LEGO_MYSQL_USER") ?? "root";

            string? password =
                Environment.GetEnvironmentVariable(
                    "LEGO_MYSQL_PASSWORD");

            if (string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException(
                    "Falta LEGO_MYSQL_PASSWORD.");
            }

            var config = new MySqlConnectionStringBuilder
            {
                Server = "127.0.0.1",
                Port = 3306,
                Database = "lego_explorer",
                UserID = usuario,
                Password = password
            };

            _cadenaConexion = config.ConnectionString;
        }

        private MySqlConnection CrearConexion()
        {
            return new MySqlConnection(_cadenaConexion);
        }

        // =====================================
        // 1. OBTENER TODOS LOS SETS
        // =====================================

        public async Task<List<SetLego>>
            ObtenerSetsAsync()
        {
            var sets = new List<SetLego>();

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql = """
                SELECT
                    numero_set, nombre, anio,
                    id_tema, numero_piezas, imagen_url
                FROM sets
                ORDER BY numero_set
                """;

            await using var cmd =
                new MySqlCommand(sql, conexion);

            await using var lector =
                await cmd.ExecuteReaderAsync();

            while (await lector.ReadAsync())
            {
                sets.Add(LeerSet(lector));
            }

            return sets;
        }

        // =====================================
        // 2. OBTENER TODOS LOS TEMAS
        // =====================================

        public async Task<List<Tema>>
            ObtenerTemasAsync()
        {
            var temas = new List<Tema>();

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql = """
                SELECT id_tema, nombre, id_tema_padre
                FROM temas
                ORDER BY id_tema
                """;

            await using var cmd =
                new MySqlCommand(sql, conexion);

            await using var lector =
                await cmd.ExecuteReaderAsync();

            while (await lector.ReadAsync())
            {
                temas.Add(new Tema
                {
                    IdTema = lector.GetInt32("id_tema"),
                    Nombre = lector.GetString("nombre"),
                    IdTemaPadre =
                        lector.IsDBNull(
                            lector.GetOrdinal("id_tema_padre"))
                        ? null
                        : lector.GetInt32("id_tema_padre")
                });
            }

            return temas;
        }

        // =====================================
        // 3. BUSCAR UN SET POR SU NÚMERO
        // =====================================

        public async Task<SetLego?>
            ObtenerSetPorNumeroAsync(string numero)
        {
            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql = """
                SELECT
                    numero_set, nombre, anio,
                    id_tema, numero_piezas, imagen_url
                FROM sets
                WHERE numero_set = @numero
                LIMIT 1
                """;

            await using var cmd =
                new MySqlCommand(sql, conexion);

            cmd.Parameters.AddWithValue(
                "@numero", numero);

            await using var lector =
                await cmd.ExecuteReaderAsync();

            if (await lector.ReadAsync())
            {
                return LeerSet(lector);
            }

            return null;
        }

        // =====================================
        // 4. BUSCAR SETS POR NOMBRE
        // =====================================

        public async Task<List<SetLego>>
            BuscarSetsAsync(string texto)
        {
            var resultados = new List<SetLego>();

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql = """
                SELECT
                    numero_set, nombre, anio,
                    id_tema, numero_piezas, imagen_url
                FROM sets
                WHERE nombre LIKE @texto
                   OR numero_set LIKE @texto
                ORDER BY nombre, numero_set
                LIMIT 100
                """;

            await using var cmd =
                new MySqlCommand(sql, conexion);

            // Escapamos los comodines introducidos
            // por el usuario: búsqueda literal.
            string patron = texto
                .Replace("!", "!!")
                .Replace("%", "!%")
                .Replace("_", "!_");

            cmd.CommandText = sql.Replace(
                "LIKE @texto",
                "LIKE @texto ESCAPE '!'");

            cmd.Parameters.AddWithValue(
                "@texto", $"%{patron}%");

            await using var lector =
                await cmd.ExecuteReaderAsync();

            while (await lector.ReadAsync())
            {
                resultados.Add(LeerSet(lector));
            }

            return resultados;
        }

        // =====================================
        // 5. OBTENER UNA PÁGINA DE SETS
        // =====================================

        public async Task<List<SetLego>>
            ObtenerSetsPaginadosAsync(
                int pagina = 1,
                int tamano = 24)
        {
            pagina = Math.Max(1, pagina);
            tamano = Math.Clamp(tamano, 1, 100);

            long offset = ((long)pagina - 1) * tamano;

            var resultados = new List<SetLego>();

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql = """
                SELECT
                    numero_set, nombre, anio,
                    id_tema, numero_piezas, imagen_url
                FROM sets
                ORDER BY numero_set
                LIMIT @tamano OFFSET @offset
                """;

            await using var cmd =
                new MySqlCommand(sql, conexion);

            cmd.Parameters.AddWithValue(
                "@tamano", tamano);

            cmd.Parameters.AddWithValue(
                "@offset", offset);

            await using var lector =
                await cmd.ExecuteReaderAsync();

            while (await lector.ReadAsync())
            {
                resultados.Add(LeerSet(lector));
            }

            return resultados;
        }

        // =====================================
        // 6. CONTAR SETS
        // =====================================

        public async Task<long> ContarSetsAsync()
        {
            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql =
                "SELECT COUNT(*) FROM sets";

            await using var cmd =
                new MySqlCommand(sql, conexion);

            return Convert.ToInt64(
                await cmd.ExecuteScalarAsync());
        }

        // =====================================
        // 7. CONVERTIR FILA SQL A OBJETO
        // =====================================

        private static SetLego LeerSet(
            MySqlDataReader lector)
        {
            int indiceImagen =
                lector.GetOrdinal("imagen_url");

            return new SetLego
            {
                NumeroSet =
                    lector.GetString("numero_set"),

                Nombre =
                    lector.GetString("nombre"),

                Anio =
                    lector.GetInt32("anio"),

                IdTema =
                    lector.GetInt32("id_tema"),

                NumeroPiezas =
                    lector.GetInt32("numero_piezas"),

                ImagenUrl =
                    lector.IsDBNull(indiceImagen)
                        ? ""
                        : lector.GetString(indiceImagen)
            };
        }


        public async Task<(List<SetLego> Sets, long Total)>
            BuscarSetsPaginadosAsync(
                int pagina = 1,
                int tamano = 24,
                string? busqueda = null,
                int? idTema = null,
                int? anio = null)
        {
            if (pagina < 1)
                throw new ArgumentOutOfRangeException(nameof(pagina));

            if (tamano < 1 || tamano > 100)
                throw new ArgumentOutOfRangeException(nameof(tamano));

            long offset = ((long)pagina - 1) * tamano;

            var resultados = new List<SetLego>();

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            // Condiciones compartidas por SELECT y COUNT
            var condiciones = new List<string>();

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                condiciones.Add(
                    "(nombre LIKE @busqueda ESCAPE '!' " +
                    "OR numero_set LIKE @busqueda ESCAPE '!')");
            }

            if (idTema.HasValue)
                condiciones.Add("id_tema = @idTema");

            if (anio.HasValue)
                condiciones.Add("anio = @anio");

            string where = condiciones.Count == 0
                ? ""
                : " WHERE " + string.Join(" AND ", condiciones);

            // Los valores introducidos se pasan como parámetros.
            void AñadirFiltros(MySqlCommand comando)
            {
                if (!string.IsNullOrWhiteSpace(busqueda))
                {
                    string texto = busqueda.Trim()
                        .Replace("!", "!!")
                        .Replace("%", "!%")
                        .Replace("_", "!_");

                    comando.Parameters.AddWithValue(
                        "@busqueda", $"%{texto}%");
                }

                if (idTema.HasValue)
                {
                    comando.Parameters.AddWithValue(
                        "@idTema", idTema.Value);
                }

                if (anio.HasValue)
                {
                    comando.Parameters.AddWithValue(
                        "@anio", anio.Value);
                }
            }

            // 1. Contar resultados filtrados
            long total;

            await using (var cmdCount = new MySqlCommand(
                "SELECT COUNT(*) FROM sets" + where,
                conexion))
            {
                AñadirFiltros(cmdCount);

                total = Convert.ToInt64(
                    await cmdCount.ExecuteScalarAsync());
            }

            // 2. Obtener únicamente la página solicitada
            string sql = """
        SELECT
            numero_set,
            nombre,
            anio,
            id_tema,
            numero_piezas,
            imagen_url
        FROM sets
        """
                + where +
                """
        
        ORDER BY nombre, numero_set
        LIMIT @tamano OFFSET @offset
        """;

            await using (var cmd = new MySqlCommand(
                sql, conexion))
            {
                AñadirFiltros(cmd);

                cmd.Parameters.AddWithValue(
                    "@tamano", tamano);

                cmd.Parameters.AddWithValue(
                    "@offset", offset);

                await using var lector =
                    await cmd.ExecuteReaderAsync();

                while (await lector.ReadAsync())
                {
                    resultados.Add(LeerSet(lector));
                }
            }

            return (resultados, total);
        }

    }
}

