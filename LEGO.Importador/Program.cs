using LEGO.Repositorio;
using MySqlConnector;

Console.WriteLine("=== LEGO EXPLORER - IMPORTADOR MYSQL ===");

try
{
    // Reutilizamos el lector CSV probado del proyecto LEGO.Repositorio.
    // Los CSV se copian a Datos/ junto al ejecutable mediante el .csproj.
    var repositorio = new RepositorioLego();
    var temas = repositorio.ObtenerTemas();
    var sets = repositorio.ObtenerSets();

    Console.WriteLine($"Temáticas leídas: {temas.Count}");
    Console.WriteLine($"Sets leídos:      {sets.Count}");

    if (temas.Count == 0 || sets.Count == 0)
        throw new InvalidOperationException("Los CSV están vacíos o no se han leído correctamente.");

    var temasDuplicados = temas.GroupBy(t => t.IdTema)
        .Where(g => g.Count() > 1).Select(g => g.Key).Take(10).ToList();
    if (temasDuplicados.Count > 0)
        throw new InvalidOperationException("Temáticas duplicadas: " + string.Join(", ", temasDuplicados));

    var setsDuplicados = sets.GroupBy(s => s.NumeroSet, StringComparer.OrdinalIgnoreCase)
        .Where(g => g.Count() > 1).Select(g => g.Key).Take(10).ToList();
    if (setsDuplicados.Count > 0)
        throw new InvalidOperationException("Sets duplicados: " + string.Join(", ", setsDuplicados));

    var idsTemas = temas.Select(t => t.IdTema).ToHashSet();
    var sinTema = sets.Where(s => !idsTemas.Contains(s.IdTema)).Take(10).ToList();
    if (sinTema.Count > 0)
        throw new InvalidOperationException("Sets con tema inexistente: " +
            string.Join(", ", sinTema.Select(s => $"{s.NumeroSet} (tema {s.IdTema})")));

    // Validación contra las longitudes de las columnas MySQL ya creadas.
    if (temas.Any(t => string.IsNullOrWhiteSpace(t.Nombre) || t.Nombre.Length > 255) ||
        sets.Any(s => string.IsNullOrWhiteSpace(s.NumeroSet) || s.NumeroSet.Length > 50 ||
                      string.IsNullOrWhiteSpace(s.Nombre) || s.Nombre.Length > 500 ||
                      s.ImagenUrl?.Length > 1000))
        throw new InvalidOperationException("Hay valores vacíos o demasiado largos para las tablas MySQL.");

    var user = Environment.GetEnvironmentVariable("LEGO_MYSQL_USER") ?? "root";
    var password = Environment.GetEnvironmentVariable("LEGO_MYSQL_PASSWORD");
    if (string.IsNullOrEmpty(password))
        throw new InvalidOperationException("Configura LEGO_MYSQL_PASSWORD en esta terminal.");

    var config = new MySqlConnectionStringBuilder
    {
        Server = "127.0.0.1",
        Port = 3306,
        Database = "lego_explorer",
        UserID = user,
        Password = password
    };

    await using var connection = new MySqlConnection(config.ConnectionString);
    await connection.OpenAsync();
    Console.WriteLine("Conexión MySQL establecida. Iniciando transacción...");

    // Si hay un error antes del Commit, al liberar la transacción se revierte.
    using var transaction = connection.BeginTransaction();

    const string sqlTema = """
        INSERT INTO temas (id_tema, nombre, id_tema_padre)
        VALUES (@id, @nombre, @padre)
        ON DUPLICATE KEY UPDATE nombre = VALUES(nombre), id_tema_padre = VALUES(id_tema_padre);
        """;

    using (var cmd = new MySqlCommand(sqlTema, connection, transaction))
    {
        cmd.Parameters.Add("@id", MySqlDbType.Int32);
        cmd.Parameters.Add("@nombre", MySqlDbType.VarChar);
        cmd.Parameters.Add("@padre", MySqlDbType.Int32);

        foreach (var tema in temas)
        {
            cmd.Parameters["@id"].Value = tema.IdTema;
            cmd.Parameters["@nombre"].Value = tema.Nombre;
            cmd.Parameters["@padre"].Value = tema.IdTemaPadre is int padre ? padre : DBNull.Value;
            await cmd.ExecuteNonQueryAsync();
        }
    }
    Console.WriteLine($"Temáticas procesadas: {temas.Count}");

    const string sqlSet = """
        INSERT INTO sets (numero_set, nombre, anio, id_tema, numero_piezas, imagen_url)
        VALUES (@numero, @nombre, @anio, @tema, @piezas, @imagen)
        ON DUPLICATE KEY UPDATE
            nombre = VALUES(nombre), anio = VALUES(anio), id_tema = VALUES(id_tema),
            numero_piezas = VALUES(numero_piezas), imagen_url = VALUES(imagen_url);
        """;

    using (var cmd = new MySqlCommand(sqlSet, connection, transaction))
    {
        cmd.Parameters.Add("@numero", MySqlDbType.VarChar);
        cmd.Parameters.Add("@nombre", MySqlDbType.VarChar);
        cmd.Parameters.Add("@anio", MySqlDbType.Int32);
        cmd.Parameters.Add("@tema", MySqlDbType.Int32);
        cmd.Parameters.Add("@piezas", MySqlDbType.Int32);
        cmd.Parameters.Add("@imagen", MySqlDbType.VarChar);

        int procesados = 0;
        foreach (var set in sets)
        {
            cmd.Parameters["@numero"].Value = set.NumeroSet;
            cmd.Parameters["@nombre"].Value = set.Nombre;
            cmd.Parameters["@anio"].Value = set.Anio;
            cmd.Parameters["@tema"].Value = set.IdTema;
            cmd.Parameters["@piezas"].Value = set.NumeroPiezas;
            cmd.Parameters["@imagen"].Value = string.IsNullOrWhiteSpace(set.ImagenUrl)
                ? DBNull.Value : set.ImagenUrl;
            await cmd.ExecuteNonQueryAsync();
            procesados++;
            if (procesados % 1000 == 0)
                Console.WriteLine($"Sets procesados: {procesados}/{sets.Count}");
        }
    }

    transaction.Commit();
    Console.WriteLine("Transacción confirmada.");

    async Task<long> ContarAsync(string sql)
    {
        using var cmd = new MySqlCommand(sql, connection);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    long totalTemas = await ContarAsync("SELECT COUNT(*) FROM temas");
    long totalSets = await ContarAsync("SELECT COUNT(*) FROM sets");
    long totalUsuarios = await ContarAsync("SELECT COUNT(*) FROM usuarios");

    Console.WriteLine($"MySQL: {totalTemas} temas, {totalSets} sets, {totalUsuarios} usuarios.");
    if (totalTemas == temas.Count && totalSets == sets.Count)
        Console.WriteLine("IMPORTACIÓN VERIFICADA CORRECTAMENTE");
    else
        Console.WriteLine("ATENCIÓN: Los totales no coinciden con el CSV. Revisa datos anteriores en MySQL.");
}
catch (Exception ex)
{
    Console.Error.WriteLine("ERROR EN LA IMPORTACIÓN: " + ex.Message);
    Environment.ExitCode = 1;
}
