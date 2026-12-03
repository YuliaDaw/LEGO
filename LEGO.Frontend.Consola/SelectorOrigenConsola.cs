using LEGO.Modelo;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace LEGO.Frontend.Consola;

/// <summary>
/// Consola LEGO Explorer. CSV/MySQL para consultas; las escrituras siempre se hacen
/// mediante la API autenticada del Backend (MySQL), nunca sobre los archivos CSV.
/// </summary>
public static class SelectorOrigenConsola
{
    private const int TamanoPagina = 24;
    private const string ApiUrl = "http://localhost:5199/";

    // Toda consulta de datos pasa por el Backend usando Authorization: Bearer.
    // No se accede directamente a CSV ni MySQL desde esta aplicación.
    public static async Task EjecutarAsync()
    {
        using var api = new HttpClient
        {
            BaseAddress = new Uri(ApiUrl),
            Timeout = TimeSpan.FromMinutes(3)
        };

        while (true)
        {
            api.DefaultRequestHeaders.Authorization = null;
            string? usuario = await MenuAccesoAsync(api);
            if (usuario is null)
                return; // Salir antes del login.

            bool usarCsv = PreguntarCsv();
            string busqueda = "";
            int? anio = null;
            int? minPiezas = null;
            int pagina = 1;

            while (true)
            {
                List<SetLego> sets;
                List<Tema> temas;
                try
                {
                    string origen = usarCsv ? "csv" : "mysql";
                    sets = await api.GetFromJsonAsync<List<SetLego>>($"api/sets?origen={origen}")
                        ?? throw new InvalidOperationException("La API no devolvió sets.");
                    temas = await api.GetFromJsonAsync<List<Tema>>($"api/temas?origen={origen}")
                        ?? throw new InvalidOperationException("La API no devolvió temáticas.");
                }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
                {
                    Console.WriteLine("\nLa sesión ha caducado o el token no es válido. Inicia sesión de nuevo.");
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"\nERROR consultando API: {ex.Message}");
                    Console.Write("[R] Reintentar / [S] Salir: ");
                    if ((Console.ReadLine() ?? "").Trim().Equals("R", StringComparison.OrdinalIgnoreCase))
                        continue;
                    return;
                }

                var filtrados = sets.Where(s =>
                        (string.IsNullOrWhiteSpace(busqueda)
                         || s.Nombre.Contains(busqueda, StringComparison.OrdinalIgnoreCase)
                         || s.NumeroSet.Contains(busqueda, StringComparison.OrdinalIgnoreCase))
                        && (!anio.HasValue || s.Anio == anio.Value)
                        && (!minPiezas.HasValue || s.NumeroPiezas >= minPiezas.Value))
                    .OrderBy(s => s.NumeroSet)
                    .ToList();

                int totalPaginas = Math.Max(1, (int)Math.Ceiling(filtrados.Count / (double)TamanoPagina));
                pagina = Math.Clamp(pagina, 1, totalPaginas);
                List<SetLego> visibles = filtrados.Skip((pagina - 1) * TamanoPagina).Take(TamanoPagina).ToList();

                Console.WriteLine($"\n=== LEGO EXPLORER · {(usarCsv ? "CSV" : "MySQL")} ===");
                Console.WriteLine($"Usuario: {usuario} | {filtrados.Count:N0} sets | {temas.Count:N0} temas | Página {pagina}/{totalPaginas}");
                Console.WriteLine("Nº  Referencia     Año    Piezas  Nombre");
                Console.WriteLine(new string('-', 76));
                for (int i = 0; i < visibles.Count; i++)
                {
                    var set = visibles[i];
                    Console.WriteLine($"{i + 1,2}. {set.NumeroSet,-12} {set.Anio,4} {set.NumeroPiezas,7}  {set.Nombre}");
                }
                if (visibles.Count == 0) Console.WriteLine("No se encontraron sets con estos filtros.");

                Console.WriteLine("\n[N] Siguiente  [A] Anterior  [B] Buscar  [F] Filtros  [D] Detalle");
                Console.WriteLine("[C] CSV/MySQL  [L] Limpiar  [O] Cerrar sesión");
                Console.WriteLine("[+] Añadir set  [E] Editar set  [X] Eliminar set  [T] Lego Bot  [S] Salir");
                if (usarCsv) Console.WriteLine("Nota: CSV es solo lectura. Añadir/editar/eliminar requiere seleccionar MySQL.");
                Console.Write("Opción: ");
                string opcion = (Console.ReadLine() ?? "").Trim().ToUpperInvariant();

                try
                {
                    switch (opcion)
                    {
                        case "N": if (pagina < totalPaginas) pagina++; break;
                        case "A": if (pagina > 1) pagina--; break;
                        case "B":
                            Console.Write("Nombre o referencia: ");
                            busqueda = (Console.ReadLine() ?? "").Trim();
                            pagina = 1;
                            break;
                        case "F":
                            anio = LeerEnteroOpcional("Año (vacío = todos): ", 1);
                            minPiezas = LeerEnteroOpcional("Mínimo de piezas (vacío = todas): ", 0);
                            pagina = 1;
                            break;
                        case "D":
                            MostrarDetalle(visibles, sets, temas);
                            Pausa();
                            break;
                        case "C":
                            usarCsv = PreguntarCsv();
                            pagina = 1;
                            break;
                        case "L":
                            busqueda = "";
                            anio = null;
                            minPiezas = null;
                            pagina = 1;
                            break;
                        case "O":
                            await CerrarSesionAsync(api, usuario);
                            api.DefaultRequestHeaders.Authorization = null;
                            Console.WriteLine("Volviendo a la pantalla de acceso.");
                            break;
                        case "+":
                        case "E":
                        case "X":
                            if (usarCsv)
                                Console.WriteLine("El modo CSV es solo lectura. Selecciona MySQL para gestionar sets.");
                            else
                                await GestionarSetAsync(api, opcion, sets, temas, visibles);
                            Pausa();
                            break;
                        case "T":
                            await ChatAsync(api);
                            Pausa();
                            break;
                        case "S":
                            await CerrarSesionAsync(api, usuario);
                            api.DefaultRequestHeaders.Authorization = null;
                            return;
                        default: Console.WriteLine("Opción no reconocida."); break;
                    }
                    if (opcion == "O") break;
                }
                catch (SesionExpiradaException)
                {
                    Console.WriteLine("La sesión ha caducado o ha sido revocada. Vuelve a iniciar sesión.");
                    break;
                }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
                {
                    Console.WriteLine("La sesión ha caducado. Vuelve a iniciar sesión.");
                    break;
                }
                catch (HttpRequestException ex)
                {
                    Console.WriteLine($"No se puede comunicar con el Backend en {ApiUrl}: {ex.Message}");
                    Pausa();
                }
                catch (TaskCanceledException)
                {
                    Console.WriteLine("La petición al Backend ha superado el tiempo de espera.");
                    Pausa();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"ERROR: {ex.Message}");
                    Pausa();
                }
            }
        }
    }

    private sealed class SesionExpiradaException : Exception { }

    // La consola no permite entrar al catálogo ni elegir CSV/MySQL antes del login.
    private static async Task<string?> MenuAccesoAsync(HttpClient api)
    {
        while (true)
        {
            Console.WriteLine("\n=== LEGO EXPLORER - ACCESO OBLIGATORIO ===");
            Console.WriteLine("[I] Iniciar sesión  [R] Registrarse  [S] Salir");
            Console.Write("Opción: ");
            string opcion = (Console.ReadLine() ?? "").Trim().ToUpperInvariant();
            try
            {
                switch (opcion)
                {
                    case "I":
                        string? nombre = await IniciarSesionAsync(api);
                        if (nombre is not null) return nombre;
                        break;
                    case "R":
                        await RegistrarAsync(api);
                        break;
                    case "S": return null;
                    default: Console.WriteLine("Opción no reconocida."); break;
                }
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"No se puede conectar al Backend: {ex.Message}");
            }
            catch (TaskCanceledException)
            {
                Console.WriteLine("El Backend no respondió a tiempo.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR: {ex.Message}");
            }
        }
    }

    private static void MostrarDetalle(List<SetLego> visibles, List<SetLego> todos, List<Tema> temas)
    {
        Console.Write("Nº de la lista (1-24) o referencia del set: ");
        string valor = (Console.ReadLine() ?? "").Trim();
        SetLego? set;
        if (int.TryParse(valor, out int indice) && indice >= 1 && indice <= visibles.Count)
            set = visibles[indice - 1];
        else
            set = todos.FirstOrDefault(x => x.NumeroSet.Equals(valor, StringComparison.OrdinalIgnoreCase));

        if (set is null)
        {
            Console.WriteLine("No existe ese número de la página o referencia en el origen actual.");
            return;
        }

        Tema? tema = temas.FirstOrDefault(t => t.IdTema == set.IdTema);
        Console.WriteLine($"\n=== {set.Nombre} ===");
        Console.WriteLine($"Referencia: {set.NumeroSet}");
        Console.WriteLine($"Año: {set.Anio}");
        Console.WriteLine($"Piezas: {set.NumeroPiezas}");
        Console.WriteLine($"Temática: {tema?.Nombre ?? "Sin temática"} (ID {set.IdTema})");
        Console.WriteLine($"Imagen: {set.ImagenUrl ?? "Sin imagen"}");
        Console.WriteLine($"Rebrickable: https://rebrickable.com/sets/{Uri.EscapeDataString(set.NumeroSet)}/");
    }

    private static async Task<string?> IniciarSesionAsync(HttpClient api)
    {
        api.DefaultRequestHeaders.Authorization = null;
        Console.Write("Usuario o correo: ");
        string identificador = (Console.ReadLine() ?? "").Trim();
        Console.Write("Contraseña: ");
        string password = LeerContrasena();
        using var respuesta = await api.PostAsJsonAsync("api/usuarios/login", new { identificador, password });
        if (!respuesta.IsSuccessStatusCode)
        {
            await MostrarErrorApiAsync(respuesta, comprobarSesion: false);
            return null;
        }
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        string? token = json.RootElement.GetProperty("token").GetString();
        string? nombre = json.RootElement.GetProperty("usuario").GetProperty("nombreUsuario").GetString();
        if (string.IsNullOrWhiteSpace(token))
        {
            Console.WriteLine("El Backend no devolvió un token JWT. No se permite continuar.");
            return null;
        }
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Console.WriteLine($"Sesión iniciada: {nombre}");
        return nombre ?? identificador;
    }

    private static async Task RegistrarAsync(HttpClient api)
    {
        Console.Write("Nuevo nombre de usuario: ");
        string nombreUsuario = (Console.ReadLine() ?? "").Trim();
        Console.Write("Correo electrónico: ");
        string email = (Console.ReadLine() ?? "").Trim();
        Console.Write("Contraseña (exactamente 6 caracteres, según la validación actual del Backend): ");
        string password = LeerContrasena();
        Console.Write("Repetir contraseña: ");
        string confirmacion = LeerContrasena();
        if (password != confirmacion)
        {
            Console.WriteLine("Las contraseñas no coinciden.");
            return;
        }
        using var respuesta = await api.PostAsJsonAsync("api/usuarios/registro", new { nombreUsuario, email, password });
        if (respuesta.IsSuccessStatusCode) Console.WriteLine("Usuario registrado. Ya puedes iniciar sesión.");
        else await MostrarErrorApiAsync(respuesta);
    }

    private static async Task CerrarSesionAsync(HttpClient api, string usuario)
    {
        try
        {
            using var respuesta = await api.PostAsync("api/usuarios/logout", null);
            if (respuesta.IsSuccessStatusCode)
                Console.WriteLine($"Sesión de {usuario} cerrada.");
            else if (respuesta.StatusCode == HttpStatusCode.Unauthorized)
                Console.WriteLine("La sesión ya no es válida.");
            else
                await MostrarErrorApiAsync(respuesta);
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"No se pudo notificar el cierre de sesión al Backend: {ex.Message}");
        }
        finally
        {
            // La consola deja de utilizar el token aun si el Backend no responde.
            api.DefaultRequestHeaders.Authorization = null;
        }
    }

    private static async Task GestionarSetAsync(HttpClient api, string opcion,
        List<SetLego> todos, List<Tema> temas, List<SetLego> visibles)
    {
        if (opcion == "+")
        {
            SetLego nuevo = SolicitarSet(null);
            if (!Confirmar($"¿Crear el set {nuevo.NumeroSet}?")) return;
            await EnviarGestionAsync(api, HttpMethod.Post, "api/sets/gestionar", nuevo);
            return;
        }

        Console.Write("Nº de la página (1-24) o referencia del set: ");
        string valor = (Console.ReadLine() ?? "").Trim();
        SetLego? set = int.TryParse(valor, out int indice) && indice >= 1 && indice <= visibles.Count
            ? visibles[indice - 1]
            : todos.FirstOrDefault(s => s.NumeroSet.Equals(valor, StringComparison.OrdinalIgnoreCase));
        if (set is null)
        {
            Console.WriteLine("Set no encontrado en MySQL.");
            return;
        }

        Console.WriteLine($"Seleccionado: {set.NumeroSet} - {set.Nombre}");
        string ruta = "api/sets/gestionar/" + Uri.EscapeDataString(set.NumeroSet);
        if (opcion == "X")
        {
            if (!Confirmar("ELIMINAR definitivamente este set de MySQL")) return;
            await EnviarGestionAsync(api, HttpMethod.Delete, ruta, null);
        }
        else
        {
            SetLego modificado = SolicitarSet(set);
            if (!Confirmar("¿Guardar cambios en MySQL?")) return;
            await EnviarGestionAsync(api, HttpMethod.Put, ruta, modificado);
        }
    }

    private static SetLego SolicitarSet(SetLego? actual)
    {
        Console.WriteLine(actual is null ? "\n=== AÑADIR SET EN MYSQL ===" : "\n=== EDITAR SET EN MYSQL ===");
        string numero = actual?.NumeroSet ?? PedirObligatorio("Referencia (ej. 12345-1): ");
        if (actual is not null) Console.WriteLine($"Referencia (no editable): {numero}");
        string nombre = PedirTexto("Nombre", actual?.Nombre);
        int anio = PedirEntero("Año", actual?.Anio, 1900, 2100);
        int idTema = PedirEntero("ID temática", actual?.IdTema, 1, int.MaxValue);
        int piezas = PedirEntero("Piezas", actual?.NumeroPiezas, 0, int.MaxValue);
        string imagen = PedirTexto("URL imagen HTTPS (vacío = ninguna)", actual?.ImagenUrl ?? "");
        return new SetLego
        {
            NumeroSet = numero,
            Nombre = nombre,
            Anio = anio,
            IdTema = idTema,
            NumeroPiezas = piezas,
            ImagenUrl = imagen
        };
    }

    private static async Task EnviarGestionAsync(HttpClient api, HttpMethod metodo, string ruta, SetLego? set)
    {
        // La API de gestión valida el JWT recibido en Authorization: Bearer.
        // No se solicita CSRF: este cliente no utiliza cookies de sesión.
        using var request = new HttpRequestMessage(metodo, ruta);
        if (set is not null) request.Content = JsonContent.Create(set);
        using var respuesta = await api.SendAsync(request);
        if (respuesta.IsSuccessStatusCode)
        {
            Console.WriteLine("Operación realizada correctamente en MySQL.");
        }
        else
        {
            await MostrarErrorApiAsync(respuesta);
        }
    }

    private static async Task ChatAsync(HttpClient api)
    {
        Console.WriteLine("\n=== LEGO BOT (LM Studio + MCP) ===");
        Console.WriteLine("Escribe una pregunta; vacío para volver al menú.");
        while (true)
        {
            Console.Write("Tú: ");
            string pregunta = (Console.ReadLine() ?? "").Trim();
            if (pregunta.Length == 0) return;
            try
            {
                using var respuesta = await api.PostAsJsonAsync("api/chat/preguntar", new { pregunta });
                if (!respuesta.IsSuccessStatusCode)
                {
                    await MostrarErrorApiAsync(respuesta);
                    continue;
                }
                using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
                Console.WriteLine("Lego Bot: " + json.RootElement.GetProperty("respuesta").GetString());
            }
            catch (TaskCanceledException)
            {
                Console.WriteLine("Lego Bot: tiempo de espera agotado.");
            }
        }
    }

    private static async Task MostrarErrorApiAsync(HttpResponseMessage respuesta, bool comprobarSesion = true)
    {
        if (comprobarSesion && respuesta.StatusCode == HttpStatusCode.Unauthorized)
            throw new SesionExpiradaException();
        string cuerpo = await respuesta.Content.ReadAsStringAsync();
        string mensaje = cuerpo;
        try
        {
            using var json = JsonDocument.Parse(cuerpo);
            if (json.RootElement.TryGetProperty("mensaje", out var m)) mensaje = m.ToString();
            else if (json.RootElement.TryGetProperty("detail", out var d)) mensaje = d.ToString();
            else if (json.RootElement.TryGetProperty("title", out var t)) mensaje = t.ToString();
        }
        catch (JsonException) { }
        if (mensaje.Length > 500) mensaje = mensaje[..500];
        Console.WriteLine($"Error HTTP {(int)respuesta.StatusCode}: {mensaje}");
    }

    private static bool PreguntarCsv()
    {
        while (true)
        {
            Console.Write("¿Usar dataset CSV? (S = CSV / N = MySQL, por defecto N): ");
            string valor = (Console.ReadLine() ?? "").Trim().ToUpperInvariant();
            if (valor == "S") return true;
            if (valor is "N" or "") return false;
            Console.WriteLine("Escribe S o N.");
        }
    }

    private static int? LeerEnteroOpcional(string texto, int minimo)
    {
        while (true)
        {
            Console.Write(texto);
            string valor = (Console.ReadLine() ?? "").Trim();
            if (valor == "") return null;
            if (int.TryParse(valor, out int numero) && numero >= minimo) return numero;
            Console.WriteLine($"Introduce un número >= {minimo}, o deja vacío.");
        }
    }

    private static int PedirEntero(string etiqueta, int? valorActual, int minimo, int maximo)
    {
        while (true)
        {
            Console.Write($"{etiqueta}{(valorActual.HasValue ? $" [{valorActual.Value}]" : "")}: ");
            string valor = (Console.ReadLine() ?? "").Trim();
            if (valor == "" && valorActual.HasValue) return valorActual.Value;
            if (int.TryParse(valor, out int numero) && numero >= minimo && numero <= maximo) return numero;
            Console.WriteLine($"Introduce un entero entre {minimo} y {maximo}.");
        }
    }

    private static string PedirTexto(string etiqueta, string? valorActual)
    {
        Console.Write($"{etiqueta}{(valorActual is not null ? $" [{valorActual}]" : "")}: ");
        string valor = Console.ReadLine() ?? "";
        return valor.Length == 0 ? valorActual ?? "" : valor.Trim();
    }

    private static string PedirObligatorio(string etiqueta)
    {
        while (true)
        {
            Console.Write(etiqueta);
            string valor = (Console.ReadLine() ?? "").Trim();
            if (valor.Length > 0) return valor;
        }
    }

    private static bool Confirmar(string mensaje)
    {
        Console.Write($"{mensaje} (escribe SI para confirmar): ");
        return (Console.ReadLine() ?? "").Trim().Equals("SI", StringComparison.OrdinalIgnoreCase);
    }

    private static string LeerContrasena()
    {
        // ReadKey requiere una consola interactiva. No se imprime la contraseña.
        var chars = new List<char>();
        while (true)
        {
            ConsoleKeyInfo tecla = Console.ReadKey(intercept: true);
            if (tecla.Key == ConsoleKey.Enter) break;
            if (tecla.Key == ConsoleKey.Backspace)
            {
                if (chars.Count > 0) chars.RemoveAt(chars.Count - 1);
            }
            else if (!char.IsControl(tecla.KeyChar)) chars.Add(tecla.KeyChar);
        }
        Console.WriteLine();
        return new string(chars.ToArray());
    }

    private static void Pausa()
    {
        Console.WriteLine("\nPulsa ENTER para continuar...");
        Console.ReadLine();
    }
}
