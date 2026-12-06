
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

        // =====================================
        // 8. CREAR UN SET LEGO
        // =====================================

        public async Task CrearSetAsync(SetLego set)
        {
            ArgumentNullException.ThrowIfNull(set);

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql = """
                INSERT INTO sets
                    (numero_set, nombre, anio,
                     id_tema, numero_piezas, imagen_url)
                VALUES
                    (@numero, @nombre, @anio,
                     @idTema, @numeroPiezas, @imagenUrl)
                """;

            await using var cmd = new MySqlCommand(sql, conexion);
            cmd.Parameters.AddWithValue("@numero", set.NumeroSet);
            cmd.Parameters.AddWithValue("@nombre", set.Nombre);
            cmd.Parameters.AddWithValue("@anio", set.Anio);
            cmd.Parameters.AddWithValue("@idTema", set.IdTema);
            cmd.Parameters.AddWithValue("@numeroPiezas", set.NumeroPiezas);
            cmd.Parameters.AddWithValue("@imagenUrl",
                string.IsNullOrWhiteSpace(set.ImagenUrl)
                    ? DBNull.Value
                    : set.ImagenUrl);

            await cmd.ExecuteNonQueryAsync();
        }

        // =====================================
        // 9. ACTUALIZAR UN SET EXISTENTE
        // =====================================

        public async Task<bool> ActualizarSetAsync(
            string numero, SetLego set)
        {
            ArgumentNullException.ThrowIfNull(set);

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            // La referencia identifica el registro y no se cambia.
            // Si se quiere cambiar la referencia, se debe gestionar
            // como una operación independiente.
            const string sql = """
                UPDATE sets
                SET nombre = @nombre,
                    anio = @anio,
                    id_tema = @idTema,
                    numero_piezas = @numeroPiezas,
                    imagen_url = @imagenUrl
                WHERE numero_set = @numero
                """;

            await using var cmd = new MySqlCommand(sql, conexion);
            cmd.Parameters.AddWithValue("@numero", numero);
            cmd.Parameters.AddWithValue("@nombre", set.Nombre);
            cmd.Parameters.AddWithValue("@anio", set.Anio);
            cmd.Parameters.AddWithValue("@idTema", set.IdTema);
            cmd.Parameters.AddWithValue("@numeroPiezas", set.NumeroPiezas);
            cmd.Parameters.AddWithValue("@imagenUrl",
                string.IsNullOrWhiteSpace(set.ImagenUrl)
                    ? DBNull.Value
                    : set.ImagenUrl);

            // 0 también puede significar que los valores ya eran iguales;
            // comprobar existencia para distinguirlo de «no encontrado».
            int filas = await cmd.ExecuteNonQueryAsync();
            if (filas > 0)
                return true;

            await using var comprobar = new MySqlCommand(
                "SELECT COUNT(*) FROM sets WHERE numero_set = @numero",
                conexion);
            comprobar.Parameters.AddWithValue("@numero", numero);
            return Convert.ToInt64(await comprobar.ExecuteScalarAsync()) > 0;
        }

        // =====================================
        // 10. ELIMINAR UN SET POR SU REFERENCIA
        // =====================================

        public async Task<bool> EliminarSetAsync(string numero)
        {
            if (string.IsNullOrWhiteSpace(numero))
                throw new ArgumentException(
                    "La referencia del set es obligatoria.", nameof(numero));

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();

            const string sql = """
                DELETE FROM sets
                WHERE numero_set = @numero
                """;

            await using var cmd = new MySqlCommand(sql, conexion);
            cmd.Parameters.AddWithValue("@numero", numero);

            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        // =====================================
        // CONSULTA DINÁMICA SEGURA PARA MCP
        // El LLM elige filtros, nunca envía SQL.
        // =====================================
        public async Task<(List<SetLego> Resultados, long Total)> ConsultarSetsDinamicosAsync(
            string? nombre = null,
            int? anio = null,
            int? numeroPiezas = null,
            int? minPiezas = null,
            int? maxPiezas = null,
            int? idTema = null,
            string? ordenarPor = null,
            int limite = 20)
        {
            if (limite < 1 || limite > 50)
                throw new ArgumentOutOfRangeException(nameof(limite), "El límite debe estar entre 1 y 50.");
            if (anio.HasValue && (anio.Value < 1900 || anio.Value > 2100))
                throw new ArgumentOutOfRangeException(nameof(anio));
            if ((numeroPiezas.HasValue && numeroPiezas.Value < 0) ||
                (minPiezas.HasValue && minPiezas.Value < 0) ||
                (maxPiezas.HasValue && maxPiezas.Value < 0))
                throw new ArgumentOutOfRangeException(nameof(numeroPiezas), "Las piezas no pueden ser negativas.");
            if (minPiezas.HasValue && maxPiezas.HasValue && minPiezas > maxPiezas)
                throw new ArgumentException("El rango de piezas no es válido.");
            if (idTema.HasValue && idTema.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(idTema));
            if (nombre?.Length > 120)
                throw new ArgumentException("El nombre de búsqueda es demasiado largo.", nameof(nombre));

            var condiciones = new List<string>();
            if (!string.IsNullOrWhiteSpace(nombre))
                condiciones.Add(
                    "(nombre LIKE @nombre ESCAPE '!' " +
                    "OR numero_set LIKE @nombre ESCAPE '!' " +
                    "OR EXISTS (SELECT 1 FROM temas t " +
                    "WHERE t.id_tema = sets.id_tema " +
                    "AND t.nombre LIKE @nombre ESCAPE '!'))");
            if (anio.HasValue) condiciones.Add("anio = @anio");
            if (numeroPiezas.HasValue) condiciones.Add("numero_piezas = @numeroPiezas");
            if (minPiezas.HasValue) condiciones.Add("numero_piezas >= @minPiezas");
            if (maxPiezas.HasValue) condiciones.Add("numero_piezas <= @maxPiezas");
            if (idTema.HasValue) condiciones.Add("id_tema = @idTema");

            string where = condiciones.Count == 0 ? "" : " WHERE " + string.Join(" AND ", condiciones);
            string orden = (ordenarPor ?? "").Trim().ToLowerInvariant() switch
            {
                "piezas_desc" => "numero_piezas DESC, numero_set ASC",
                "piezas_asc" => "numero_piezas ASC, numero_set ASC",
                "anio_desc" => "anio DESC, numero_set ASC",
                "anio_asc" => "anio ASC, numero_set ASC",
                "nombre" => "nombre ASC, numero_set ASC",
                "numero" or "" => "numero_set ASC",
                _ => throw new ArgumentException("Ordenación no permitida.", nameof(ordenarPor))
            };

            void AñadirParametros(MySqlCommand comando)
            {
                if (!string.IsNullOrWhiteSpace(nombre))
                {
                    string texto = nombre.Trim().Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
                    comando.Parameters.AddWithValue("@nombre", $"%{texto}%");
                }
                if (anio.HasValue) comando.Parameters.AddWithValue("@anio", anio.Value);
                if (numeroPiezas.HasValue) comando.Parameters.AddWithValue("@numeroPiezas", numeroPiezas.Value);
                if (minPiezas.HasValue) comando.Parameters.AddWithValue("@minPiezas", minPiezas.Value);
                if (maxPiezas.HasValue) comando.Parameters.AddWithValue("@maxPiezas", maxPiezas.Value);
                if (idTema.HasValue) comando.Parameters.AddWithValue("@idTema", idTema.Value);
            }

            await using var conexion = CrearConexion();
            await conexion.OpenAsync();
            long total;
            await using (var contar = new MySqlCommand("SELECT COUNT(*) FROM sets" + where, conexion))
            {
                AñadirParametros(contar);
                total = Convert.ToInt64(await contar.ExecuteScalarAsync());
            }

            // ORDER BY solo utiliza valores de la lista blanca anterior.
            string sql = "SELECT numero_set, nombre, anio, id_tema, numero_piezas, imagen_url " +
                         "FROM sets" + where + " ORDER BY " + orden + " LIMIT @limite";
            var resultados = new List<SetLego>();
            await using var consultar = new MySqlCommand(sql, conexion);
            AñadirParametros(consultar);
            consultar.Parameters.AddWithValue("@limite", limite);
            await using var lector = await consultar.ExecuteReaderAsync();
            while (await lector.ReadAsync()) resultados.Add(LeerSet(lector));
            return (resultados, total);
        }

    }
}
