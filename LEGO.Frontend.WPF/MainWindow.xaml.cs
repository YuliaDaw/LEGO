
using LEGO.Modelo;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;

namespace LEGO.Frontend.WPF;

public partial class MainWindow : Window
{
    private readonly HttpClient _httpClient;
    private readonly HttpClient _httpClientChat;
    private readonly HttpClient _httpClientUsuarios;
    private readonly HttpClientHandler _handlerUsuarios;
    private bool _autenticacionEnCurso;
    private string? _jwtToken;
    private bool _chatEnviando = false;
    // Gestión de sets: crear, editar o eliminar.
    private string _modoGestion = "crear";
    private bool _gestionEnCurso;
    private string? _setGestionCargado;


    private const string ApiUrl = "http://localhost:5199";
    private const int TamanoPagina = 24;

    private int _paginaActual = 1;
    private int _totalPaginas = 0;
    private int _totalRegistros = 0;

    private string _busqueda = "";
    private int? _anio;
    private int? _minPiezas;

    private bool _cargando = false;

    public MainWindow()
    {
        InitializeComponent();

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(ApiUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };

        // Cliente independiente: las respuestas de IA pueden tardar más
        // que las consultas normales del catálogo.
        _httpClientChat = new HttpClient
        {
            BaseAddress = new Uri(ApiUrl),
            Timeout = TimeSpan.FromMinutes(3)
        };

        // JWT Bearer: no usar cookies de autenticación ni antifalsificación.
        _handlerUsuarios = new HttpClientHandler { UseCookies = false };
        _httpClientUsuarios = new HttpClient(_handlerUsuarios)
        {
            BaseAddress = new Uri(ApiUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };

        TxtEstado.Text = "Inicia sesión para consultar el catálogo LEGO.";
    }

    // ======================================
    // CARGA INICIAL
    // ======================================

    private async void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        // No cargar datos ni permitir acceso al catálogo sin JWT.
        VolverAlLogin();
    }

    // ======================================
    // SESIÓN JWT (COMPARTIDA POR CATÁLOGO, CHAT Y GESTIÓN)
    // ======================================

    private void ConfigurarToken(string? token)
    {
        _jwtToken = token;
        foreach (var cliente in new[] { _httpClient, _httpClientChat, _httpClientUsuarios })
        {
            cliente.DefaultRequestHeaders.Authorization = string.IsNullOrWhiteSpace(token)
                ? null
                : new AuthenticationHeaderValue("Bearer", token);
        }
    }

    private void VolverAlLogin(string? aviso = null)
    {
        ConfigurarToken(null);
        TxtUsuarioConectado.Text = "Sin sesión";
        BtnLogin.Visibility = Visibility.Visible;
        BtnRegistro.Visibility = Visibility.Visible;
        BtnLogout.Visibility = Visibility.Collapsed;
        BtnGestionSets.Visibility = Visibility.Collapsed;
        OverlayDetalle.Visibility = Visibility.Collapsed;
        OverlayGestion.Visibility = Visibility.Collapsed;
        OverlayChat.Visibility = Visibility.Collapsed;
        ListaSets.ItemsSource = null;
        _setGestionCargado = null;
        _paginaActual = 1;
        _totalPaginas = 0;
        _totalRegistros = 0;
        TxtResumen.Text = "Inicia sesión para ver los sets";
        TxtPagina.Text = "Página 1";
        TxtEstado.Text = "Autenticación obligatoria";
        BtnAnterior.IsEnabled = false;
        BtnSiguiente.IsEnabled = false;
        TxtLoginIdentificador.Clear();
        PwdLogin.Clear();
        BtnAbrirLogin_Click(this, new RoutedEventArgs());
        if (!string.IsNullOrWhiteSpace(aviso))
            MostrarMensajeAutenticacion(aviso);
    }

    // Un 401 invalida la sesión local y obliga a autenticarse de nuevo.
    private bool ComprobarAutorizacion(HttpResponseMessage respuesta)
    {
        if (respuesta.StatusCode != HttpStatusCode.Unauthorized)
            return true;
        VolverAlLogin("Tu sesión ha caducado o ya no es válida. Inicia sesión otra vez.");
        return false;
    }

    // ======================================
    // CAMBIAR ENTRE CSV Y MYSQL
    // ======================================

    private async void ChkCsv_Changed(object sender, RoutedEventArgs e)
    {
        // Checked/Unchecked puede dispararse durante InitializeComponent.
        if (!IsLoaded || string.IsNullOrWhiteSpace(_jwtToken))
            return;

        // El catálogo CSV es de solo lectura; la gestión modifica MySQL.
        BtnGestionSets.IsEnabled = ChkCsv.IsChecked != true;
        await CargarPaginaAsync(1);
    }

    // ======================================
    // BÚSQUEDA
    // ======================================

    private async void BtnBuscar_Click(
        object sender,
        RoutedEventArgs e)
    {
        await AplicarFiltrosAsync();
    }

    private async void TxtBuscar_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await AplicarFiltrosAsync();
        }
    }

    private async Task AplicarFiltrosAsync()
    {
        string busqueda = TxtBuscar.Text.Trim();

        int? anio = null;
        int? minPiezas = null;

        if (!string.IsNullOrWhiteSpace(TxtAnio.Text))
        {
            if (!int.TryParse(TxtAnio.Text, out int valor)
                || valor < 1)
            {
                MessageBox.Show(
                    "Introduce un año válido.",
                    "LEGO Explorer");
                return;
            }

            anio = valor;
        }

        if (!string.IsNullOrWhiteSpace(TxtMinPiezas.Text))
        {
            if (!int.TryParse(
                TxtMinPiezas.Text, out int valor)
                || valor < 0)
            {
                MessageBox.Show(
                    "Introduce un número válido de piezas.",
                    "LEGO Explorer");
                return;
            }

            minPiezas = valor;
        }

        _busqueda = busqueda;
        _anio = anio;
        _minPiezas = minPiezas;

        await CargarPaginaAsync(1);
    }

    // ======================================
    // VER TODOS
    // ======================================

    private async void BtnTodos_Click(
        object sender,
        RoutedEventArgs e)
    {
        TxtBuscar.Clear();
        TxtAnio.Clear();
        TxtMinPiezas.Clear();

        _busqueda = "";
        _anio = null;
        _minPiezas = null;

        await CargarPaginaAsync(1);
    }

    // ======================================
    // NAVEGACIÓN ENTRE PÁGINAS
    // ======================================

    private async void BtnAnterior_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_paginaActual > 1)
        {
            await CargarPaginaAsync(_paginaActual - 1);
        }
    }

    private async void BtnSiguiente_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_paginaActual < _totalPaginas)
        {
            await CargarPaginaAsync(_paginaActual + 1);
        }
    }

    // ======================================
    // CONSULTAR API PAGINADA
    // ======================================

    private async Task CargarPaginaAsync(int pagina)
    {
        if (string.IsNullOrWhiteSpace(_jwtToken)) return;
        if (_cargando)
            return;

        _cargando = true;
        ChkCsv.IsEnabled = false;

        BtnAnterior.IsEnabled = false;
        BtnSiguiente.IsEnabled = false;

        TxtEstado.Text = "Cargando sets LEGO...";

        try
        {
            string origen = ChkCsv.IsChecked == true ? "csv" : "mysql";
            string url =
                $"/api/sets/pagina?pagina={pagina}" +
                $"&tamano={TamanoPagina}&origen={origen}";

            if (!string.IsNullOrWhiteSpace(_busqueda))
            {
                url += "&buscar=" +
                    Uri.EscapeDataString(_busqueda);
            }

            if (_anio.HasValue)
            {
                url += $"&anio={_anio.Value}";
            }

            if (_minPiezas.HasValue)
            {
                url += $"&minPiezas={_minPiezas.Value}";
            }

            using var httpRespuesta = await _httpClient.GetAsync(url);
            if (!ComprobarAutorizacion(httpRespuesta)) return;
            httpRespuesta.EnsureSuccessStatusCode();
            var respuesta = await httpRespuesta.Content.ReadFromJsonAsync<RespuestaPaginada>();

            if (respuesta == null)
            {
                throw new Exception(
                    "La API no devolvió datos.");
            }

            _paginaActual = respuesta.Pagina;
            _totalPaginas = respuesta.TotalPaginas;
            _totalRegistros = respuesta.Total;

            ListaSets.ItemsSource = respuesta.Resultados;

            // Volver al principio de los resultados
            if (ListaSets.Items.Count > 0)
            {
                ListaSets.ScrollIntoView(
                    ListaSets.Items[0]);
            }

            TxtPagina.Text =
                $"Página {_paginaActual} de {_totalPaginas}";

            int mostrados = respuesta.Resultados.Count;

            int inicio = mostrados == 0
                ? 0
                : (_paginaActual - 1) * TamanoPagina + 1;

            int fin = inicio == 0
                ? 0
                : inicio + mostrados - 1;

            TxtResumen.Text =
                $"Mostrando {inicio:N0}-{fin:N0} " +
                $"de {_totalRegistros:N0} sets";

            string nombreOrigen = origen == "csv" ? "CSV" : "MySQL";
            TxtEstado.Text = _totalRegistros == 0
                ? $"No se encontraron sets LEGO ({nombreOrigen})."
                : $"Mostrando {mostrados} sets LEGO ({nombreOrigen}). " +
                  "Haz doble clic para ver el detalle.";
        }
        catch (Exception ex)
        {
            MostrarError(ex);
        }
        finally
        {
            _cargando = false;
            ChkCsv.IsEnabled = !string.IsNullOrWhiteSpace(_jwtToken);

            BtnAnterior.IsEnabled = !string.IsNullOrWhiteSpace(_jwtToken) &&
                _paginaActual > 1;

            BtnSiguiente.IsEnabled = !string.IsNullOrWhiteSpace(_jwtToken) &&
                _paginaActual < _totalPaginas;
        }
    }

    // ======================================
    // ABRIR POPUP DE DETALLE
    // ======================================

    private async void ListaSets_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (ListaSets.SelectedItem is not SetLego set)
            return;

        try
        {
            TxtEstado.Text =
                "Cargando información del set LEGO...";

            string numero =
                Uri.EscapeDataString(set.NumeroSet);

            using var httpDetalle = await _httpClient.GetAsync(
                $"/api/sets/detalle/{numero}?origen={(ChkCsv.IsChecked == true ? "csv" : "mysql")}");
            if (!ComprobarAutorizacion(httpDetalle)) return;
            httpDetalle.EnsureSuccessStatusCode();
            var detalle = await httpDetalle.Content.ReadFromJsonAsync<DetalleSetLego>();

            if (detalle == null)
            {
                MessageBox.Show(
                    "No se encontró la información del set.",
                    "LEGO Explorer");
                return;
            }

            // Descripción basada en datos reales
            detalle.Descripcion =
                $"El set {detalle.Nombre} pertenece a la " +
                $"temática {detalle.NombreTema}. " +
                $"Fue publicado en {detalle.Anio} y " +
                $"contiene {detalle.NumeroPiezas:N0} piezas. " +
                "Los datos proceden del catálogo " +
                "Rebrickable.";

            // Asociar los datos al popup
            OverlayDetalle.DataContext = detalle;

            // Mostrar fondo oscuro y ficha
            OverlayDetalle.Visibility = Visibility.Visible;

            TxtEstado.Text =
                $"Consultando: {detalle.Nombre}";
        }
        catch (Exception ex)
        {
            MostrarError(ex);
        }
    }

    // ======================================
    // CERRAR POPUP
    // ======================================

    private void CerrarDetalle_Click(
        object sender,
        RoutedEventArgs e)
    {
        OverlayDetalle.Visibility = Visibility.Collapsed;
        OverlayDetalle.DataContext = null;

        ListaSets.SelectedItem = null;
    }

    // ======================================
    // CERRAR POPUP CON ESC
    // ======================================

    private void Window_PreviewKeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Escape &&
            OverlayGestion.Visibility == Visibility.Visible)
        {
            BtnCerrarGestion_Click(sender, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape &&
            OverlayAutenticacion.Visibility == Visibility.Visible)
        {
            BtnCerrarAutenticacion_Click(sender, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape &&
            OverlayChat.Visibility == Visibility.Visible)
        {
            BtnCerrarChat_Click(sender, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape &&
            OverlayDetalle.Visibility == Visibility.Visible)
        {
            CerrarDetalle_Click(
                sender,
                new RoutedEventArgs());

            e.Handled = true;
        }
    }

    // ======================================
    // USUARIOS: INICIAR SESIÓN Y REGISTRO
    // ======================================

    // ======================================
    // MENSAJES DE AUTENTICACIÓN
    // Verde: éxito. Rojo: error. Gris: progreso.
    // ======================================

    private void MostrarMensajeAutenticacion(
        string mensaje,
        System.Windows.Media.Brush? color = null)
    {
        TxtErrorAutenticacion.Text = mensaje;
        TxtErrorAutenticacion.Foreground =
            color ?? System.Windows.Media.Brushes.Firebrick;
    }

    private void BtnAbrirLogin_Click(object sender, RoutedEventArgs e)
    {
        TxtTituloAutenticacion.Text = "Iniciar sesión";
        PanelLogin.Visibility = Visibility.Visible;
        PanelRegistro.Visibility = Visibility.Collapsed;
        MostrarMensajeAutenticacion("");
        OverlayAutenticacion.Visibility = Visibility.Visible;
        TxtLoginIdentificador.Focus();
    }

    private void BtnAbrirRegistro_Click(object sender, RoutedEventArgs e)
    {
        TxtTituloAutenticacion.Text = "Crear cuenta";
        PanelLogin.Visibility = Visibility.Collapsed;
        PanelRegistro.Visibility = Visibility.Visible;
        MostrarMensajeAutenticacion("");
        TxtRegistroUsuario.Clear();
        TxtRegistroEmail.Clear();
        PwdRegistro.Clear();
        PwdRegistroConfirmacion.Clear();
        OverlayAutenticacion.Visibility = Visibility.Visible;
        TxtRegistroUsuario.Focus();
    }

    private void BtnCerrarAutenticacion_Click(object sender, RoutedEventArgs e)
    {
        if (_autenticacionEnCurso)
            return;

        // Sin JWT no se puede ocultar la pantalla de acceso.
        if (string.IsNullOrWhiteSpace(_jwtToken)) return;
        OverlayAutenticacion.Visibility = Visibility.Collapsed;
        PwdLogin.Clear();
        PwdRegistro.Clear();
        PwdRegistroConfirmacion.Clear();
        MostrarMensajeAutenticacion("");
    }

    private async void BtnConfirmarLogin_Click(object sender, RoutedEventArgs e)
    {
        if (_autenticacionEnCurso)
            return;

        string identificador = TxtLoginIdentificador.Text.Trim();
        string password = PwdLogin.Password;

        if (string.IsNullOrWhiteSpace(identificador) ||
            string.IsNullOrEmpty(password))
        {
            MostrarMensajeAutenticacion("Introduce usuario/correo y contraseña.");
            return;
        }

        _autenticacionEnCurso = true;
        BtnConfirmarLogin.IsEnabled = false;
        MostrarMensajeAutenticacion("Comprobando credenciales...", System.Windows.Media.Brushes.DimGray);

        try
        {
            using var respuesta = await _httpClientUsuarios.PostAsJsonAsync(
                "/api/usuarios/login", new { identificador, password });

            if (!respuesta.IsSuccessStatusCode)
            {
                MostrarMensajeAutenticacion(respuesta.StatusCode ==
                    HttpStatusCode.Unauthorized
                    ? "Usuario o contraseña incorrectos."
                    : await LeerErrorUsuariosAsync(respuesta));
                return;
            }

            var datos = await respuesta.Content
                .ReadFromJsonAsync<RespuestaLoginUsuario>();

            if (datos?.Usuario == null || string.IsNullOrWhiteSpace(datos.Token))
                throw new InvalidOperationException("El Backend no devolvió el token JWT o el usuario.");

            ConfigurarToken(datos.Token);
            TxtUsuarioConectado.Text = $"Hola, {datos.Usuario.NombreUsuario.ToUpperInvariant()}";
            BtnLogin.Visibility = Visibility.Collapsed;
            BtnRegistro.Visibility = Visibility.Collapsed;
            BtnLogout.Visibility = Visibility.Visible;
            BtnGestionSets.Visibility = Visibility.Visible;
            BtnGestionSets.IsEnabled = ChkCsv.IsChecked != true;
            MostrarMensajeAutenticacion("");
            OverlayAutenticacion.Visibility = Visibility.Collapsed;
            PwdLogin.Clear();
            PwdRegistro.Clear();
            PwdRegistroConfirmacion.Clear();
            await CargarPaginaAsync(1);
        }
        catch (Exception ex)
        {
            MostrarMensajeAutenticacion("No se pudo iniciar sesión: " + ex.Message);
        }
        finally
        {
            _autenticacionEnCurso = false;
            BtnConfirmarLogin.IsEnabled = true;
        }
    }

    private async void BtnConfirmarRegistro_Click(object sender, RoutedEventArgs e)
    {
        if (_autenticacionEnCurso)
            return;

        string nombreUsuario = TxtRegistroUsuario.Text.Trim();
        string email = TxtRegistroEmail.Text.Trim();
        string password = PwdRegistro.Password;
        string confirmacion = PwdRegistroConfirmacion.Password;

        if (string.IsNullOrWhiteSpace(nombreUsuario) ||
            string.IsNullOrWhiteSpace(email))
        {
            MostrarMensajeAutenticacion("Introduce nombre y correo electrónico.");
            return;
        }
        if (password.Length != 6)
        {
            MostrarMensajeAutenticacion("La contraseña debe tener exactamente 6 caracteres.");
            return;
        }
        if (password != confirmacion)
        {
            MostrarMensajeAutenticacion("Las contraseñas no coinciden.");
            return;
        }

        _autenticacionEnCurso = true;
        BtnConfirmarRegistro.IsEnabled = false;
        MostrarMensajeAutenticacion("Creando cuenta...", System.Windows.Media.Brushes.DimGray);

        try
        {
            using var respuesta = await _httpClientUsuarios.PostAsJsonAsync(
                "/api/usuarios/registro", new { nombreUsuario, email, password });

            if (!respuesta.IsSuccessStatusCode)
            {
                MostrarMensajeAutenticacion(await LeerErrorUsuariosAsync(respuesta));
                return;
            }

            // Preparar el login con el usuario recién registrado
            TxtLoginIdentificador.Text = nombreUsuario;

            // Limpiar todos los campos del registro
            TxtRegistroUsuario.Clear();
            TxtRegistroEmail.Clear();
            PwdLogin.Clear();
            PwdRegistro.Clear();
            PwdRegistroConfirmacion.Clear();

            // Limpiar la contraseña del login
            PwdLogin.Clear();
            PanelRegistro.Visibility = Visibility.Collapsed;
            PanelLogin.Visibility = Visibility.Visible;
            TxtTituloAutenticacion.Text = "Iniciar sesión";
            MostrarMensajeAutenticacion("Cuenta creada correctamente. Inicia sesión con tu contraseña.", System.Windows.Media.Brushes.ForestGreen);
            TxtLoginIdentificador.Focus();
        }
        catch (Exception ex)
        {
            MostrarMensajeAutenticacion("No se pudo registrar: " + ex.Message);
        }
        finally
        {
            _autenticacionEnCurso = false;
            BtnConfirmarRegistro.IsEnabled = true;
        }
    }

    private async void BtnCerrarSesion_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_jwtToken))
        {
            VolverAlLogin();
            return;
        }
        BtnLogout.IsEnabled = false;
        try
        {
            // Revocar token JWT en el Backend antes de descartarlo.
            using var respuesta = await _httpClientUsuarios.PostAsync(
                "/api/usuarios/logout", null);
            if (!respuesta.IsSuccessStatusCode && respuesta.StatusCode != HttpStatusCode.Unauthorized)
                MessageBox.Show(await LeerErrorUsuariosAsync(respuesta),
                    "LEGO Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo confirmar el cierre de sesión en el servidor: " + ex.Message,
                "LEGO Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            // La sesión local siempre termina, aunque haya un error de red.
            VolverAlLogin();
            BtnLogout.IsEnabled = true;
        }
    }

    private static async Task<string> LeerErrorUsuariosAsync(
        HttpResponseMessage respuesta)
    {
        try
        {
            using var documento = JsonDocument.Parse(
                await respuesta.Content.ReadAsStringAsync());

            if (documento.RootElement.TryGetProperty("mensaje", out var mensaje))
                return mensaje.GetString() ?? "Error en usuarios.";
        }
        catch (JsonException)
        {
            // La respuesta puede ser un ProblemDetails u otro formato.
        }

        return $"Error HTTP {(int)respuesta.StatusCode} al consultar usuarios.";
    }

    // ======================================
    // GESTIÓN DE SETS (requiere sesión activa)
    // ======================================

    private void BtnAbrirGestion_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_jwtToken))
            return;

        OverlayGestion.Visibility = Visibility.Visible;
        SeleccionarModoGestion("crear");
    }

    private void BtnCerrarGestion_Click(object sender, RoutedEventArgs e)
    {
        if (_gestionEnCurso)
            return;

        OverlayGestion.Visibility = Visibility.Collapsed;
        LimpiarGestion();
    }

    private void BtnGestionCrear_Click(object sender, RoutedEventArgs e)
        => SeleccionarModoGestion("crear");

    private void BtnGestionEditar_Click(object sender, RoutedEventArgs e)
        => SeleccionarModoGestion("editar");

    private void BtnGestionEliminar_Click(object sender, RoutedEventArgs e)
        => SeleccionarModoGestion("eliminar");

    private void LimpiarGestion()
    {
        _setGestionCargado = null;
        TxtGestionNumero.Clear();
        TxtGestionNombre.Clear();
        TxtGestionAnio.Clear();
        TxtGestionTema.Clear();
        TxtGestionPiezas.Clear();
        TxtGestionImagen.Clear();
        TxtGestionDetalle.Text = "";
        MostrarMensajeGestion("");
    }

    private void SeleccionarModoGestion(string modo)
    {
        if (_gestionEnCurso)
            return;

        _modoGestion = modo;
        LimpiarGestion();
        bool crear = modo == "crear";
        bool editar = modo == "editar";
        bool eliminar = modo == "eliminar";

        TxtGestionModo.Text = crear ? "Añadir un nuevo set"
            : editar ? "Editar un set existente" : "Eliminar un set existente";
        BtnGestionCargar.Visibility = crear ? Visibility.Collapsed : Visibility.Visible;
        PanelGestionDatos.Visibility = eliminar ? Visibility.Collapsed : Visibility.Visible;
        BtnGestionGuardar.Content = crear ? "AÑADIR SET"
            : editar ? "GUARDAR CAMBIOS" : "ELIMINAR SET";
        BtnGestionGuardar.IsEnabled = crear;
        BtnGestionCrear.IsEnabled = !crear;
        BtnGestionEditar.IsEnabled = !editar;
        BtnGestionEliminar.IsEnabled = !eliminar;
        TxtGestionNumero.IsReadOnly = false;
        TxtGestionNombre.IsReadOnly = false;
        TxtGestionAnio.IsReadOnly = false;
        TxtGestionTema.IsReadOnly = false;
        TxtGestionPiezas.IsReadOnly = false;
        TxtGestionImagen.IsReadOnly = false;
        TxtGestionNumero.Focus();
    }

    private void MostrarMensajeGestion(string mensaje, bool exito = false)
    {
        TxtGestionMensaje.Text = mensaje;
        TxtGestionMensaje.Foreground = exito
            ? System.Windows.Media.Brushes.ForestGreen
            : System.Windows.Media.Brushes.Firebrick;
    }

    private async void BtnGestionCargar_Click(object sender, RoutedEventArgs e)
    {
        if (_gestionEnCurso)
            return;

        string numero = TxtGestionNumero.Text.Trim();
        if (string.IsNullOrEmpty(numero))
        {
            MostrarMensajeGestion("Introduce la referencia del set que quieres consultar.");
            return;
        }

        _gestionEnCurso = true;
        BtnGestionCargar.IsEnabled = false;
        BtnGestionGuardar.IsEnabled = false;
        _setGestionCargado = null;
        MostrarMensajeGestion("");
        TxtGestionDetalle.Text = "Buscando set...";
        try
        {
            // Consulta privada con JWT; gestión siempre sobre MySQL.
            using var respuesta = await _httpClientUsuarios.GetAsync(
                "/api/sets/" + Uri.EscapeDataString(numero));
            if (!ComprobarAutorizacion(respuesta)) return;
            if (respuesta.StatusCode == HttpStatusCode.NotFound)
            {
                TxtGestionDetalle.Text = "";
                MostrarMensajeGestion("No existe un set con esa referencia.");
                return;
            }
            respuesta.EnsureSuccessStatusCode();

            var set = await respuesta.Content.ReadFromJsonAsync<SetLego>();
            if (set == null)
                throw new InvalidOperationException("No se pudo leer el set.");

            _setGestionCargado = set.NumeroSet;
            TxtGestionNumero.Text = set.NumeroSet;
            TxtGestionNumero.IsReadOnly = true;
            TxtGestionNombre.Text = set.Nombre;
            TxtGestionAnio.Text = set.Anio.ToString();
            TxtGestionTema.Text = set.IdTema.ToString();
            TxtGestionPiezas.Text = set.NumeroPiezas.ToString();
            TxtGestionImagen.Text = set.ImagenUrl ?? "";
            TxtGestionDetalle.Text = $"Set encontrado: {set.Nombre} ({set.NumeroSet}). " +
                (_modoGestion == "eliminar" ? "Confirma su eliminación." : "Puedes editar sus datos.");
            BtnGestionGuardar.IsEnabled = true;
        }
        catch (Exception ex)
        {
            TxtGestionDetalle.Text = "";
            MostrarMensajeGestion("No se pudo consultar el set: " + ex.Message);
        }
        finally
        {
            _gestionEnCurso = false;
            BtnGestionCargar.IsEnabled = true;
        }
    }

    private async void BtnGestionGuardar_Click(object sender, RoutedEventArgs e)
    {
        if (_gestionEnCurso)
            return;

        string numero = TxtGestionNumero.Text.Trim();
        bool crear = _modoGestion == "crear";
        bool editar = _modoGestion == "editar";
        bool eliminar = _modoGestion == "eliminar";

        if (string.IsNullOrEmpty(numero))
        {
            MostrarMensajeGestion("La referencia es obligatoria.");
            return;
        }

        if (!crear && _setGestionCargado != numero)
        {
            MostrarMensajeGestion("Primero debes cargar el set que quieres gestionar.");
            return;
        }

        object? datos = null;
        if (!eliminar)
        {
            if (string.IsNullOrWhiteSpace(TxtGestionNombre.Text) ||
                !int.TryParse(TxtGestionAnio.Text, out int anio) ||
                !int.TryParse(TxtGestionTema.Text, out int idTema) ||
                !int.TryParse(TxtGestionPiezas.Text, out int piezas) ||
                anio < 1900 || anio > 2100 || idTema <= 0 || piezas < 0)
            {
                MostrarMensajeGestion("Revisa el nombre, el año (1900-2100), la temática y las piezas.");
                return;
            }

            string url = TxtGestionImagen.Text.Trim();
            if (url.Length > 0 &&
                (!Uri.TryCreate(url, UriKind.Absolute, out var imagen) ||
                imagen.Scheme != Uri.UriSchemeHttps))
            {
                MostrarMensajeGestion("La imagen debe ser una URL HTTPS válida.");
                return;
            }

            datos = new
            {
                numeroSet = numero,
                nombre = TxtGestionNombre.Text.Trim(),
                anio,
                idTema,
                numeroPiezas = piezas,
                imagenUrl = url
            };
        }

        if (eliminar && MessageBox.Show(
            $"¿Eliminar DEFINITIVAMENTE el set '{TxtGestionNombre.Text}' ({numero})?",
            "Confirmar eliminación", MessageBoxButton.YesNo,
            MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _gestionEnCurso = true;
        BtnGestionGuardar.IsEnabled = false;
        MostrarMensajeGestion("");
        try
        {
            // JWT Bearer no requiere token CSRF.
            string ruta = "/api/sets/gestionar" +
                (crear ? "" : "/" + Uri.EscapeDataString(numero));
            using var peticion = new HttpRequestMessage(
                crear ? HttpMethod.Post : editar ? HttpMethod.Put : HttpMethod.Delete,
                ruta);
            if (datos != null)
                peticion.Content = JsonContent.Create(datos);

            using var respuesta = await _httpClientUsuarios.SendAsync(peticion);
            if (!ComprobarAutorizacion(respuesta)) return;
            if (!respuesta.IsSuccessStatusCode)
            {
                MostrarMensajeGestion(await LeerErrorUsuariosAsync(respuesta));
                return;
            }

            string mensaje = crear ? "Set añadido correctamente."
                : editar ? "Set actualizado correctamente." : "Set eliminado correctamente.";
            LimpiarGestion();
            MostrarMensajeGestion(mensaje, exito: true);
            BtnGestionGuardar.IsEnabled = crear;
            await CargarPaginaAsync(_paginaActual);
        }
        catch (Exception ex)
        {
            MostrarMensajeGestion("No se pudo guardar la operación: " + ex.Message);
        }
        finally
        {
            _gestionEnCurso = false;
            if (crear)
                BtnGestionGuardar.IsEnabled = true;
        }
    }

    // ======================================
    // ASISTENTE LEGO IA
    // ======================================

    private void BtnAbrirChat_Click(
        object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_jwtToken)) { VolverAlLogin(); return; }
        OverlayChat.Visibility = Visibility.Visible;
        TxtPreguntaChat.Focus();
        ScrollChat.ScrollToEnd();
    }

    private void BtnCerrarChat_Click(
        object sender, RoutedEventArgs e)
    {
        OverlayChat.Visibility = Visibility.Collapsed;
    }

    private async void BtnEnviarChat_Click(
        object sender, RoutedEventArgs e)
    {
        await EnviarPreguntaChatAsync();
    }

    private async void TxtPreguntaChat_KeyDown(
        object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_chatEnviando)
        {
            e.Handled = true;
            await EnviarPreguntaChatAsync();
        }
    }

    private async Task EnviarPreguntaChatAsync()
    {
        if (_chatEnviando || string.IsNullOrWhiteSpace(_jwtToken))
            return;

        string pregunta = TxtPreguntaChat.Text.Trim();
        if (string.IsNullOrWhiteSpace(pregunta))
            return;

        _chatEnviando = true;
        BtnEnviarChat.IsEnabled = false;
        TxtPreguntaChat.IsEnabled = false;
        BtnEnviarChat.Content = "CONSULTANDO...";

        TxtPreguntaChat.Clear();
        AgregarMensajeChat("Tú", pregunta);

        try
        {
            using var respuesta = await _httpClientChat.PostAsJsonAsync(
                "/api/chat/preguntar", new { pregunta });

            if (!ComprobarAutorizacion(respuesta)) return;
            respuesta.EnsureSuccessStatusCode();

            var datos = await respuesta.Content
                .ReadFromJsonAsync<RespuestaChat>();

            if (string.IsNullOrWhiteSpace(datos?.Respuesta))
                throw new InvalidOperationException(
                    "El asistente no devolvió una respuesta.");

            AgregarMensajeChat("Asistente Lego IA", datos.Respuesta);
        }
        catch (Exception ex)
        {
            AgregarMensajeChat("Error",
                "No se pudo consultar el asistente. " +
                "Comprueba que LEGO.Backend y LM Studio están " +
                "en ejecución. Detalle: " + ex.Message);
        }
        finally
        {
            _chatEnviando = false;
            TxtPreguntaChat.IsEnabled = true;
            BtnEnviarChat.IsEnabled = true;
            BtnEnviarChat.Content = "ENVIAR";

            if (OverlayChat.Visibility == Visibility.Visible)
                TxtPreguntaChat.Focus();
        }
    }

    private void AgregarMensajeChat(string autor, string mensaje)
    {
        TxtConversacionChat.Text +=
            $"\n\n{autor}:\n{mensaje}";
        ScrollChat.ScrollToEnd();
    }

    // ======================================
    // CONTROL DE ERRORES
    // ======================================

    private void MostrarError(Exception ex)
    {
        TxtEstado.Text = "Error al consultar LEGO.Backend";

        MessageBox.Show(
            "No se pudo realizar la consulta.\n\n" +
            "Comprueba que LEGO.Backend está ejecutándose " +
            "en http://localhost:5199.\n\n" +
            ex.Message,
            "LEGO Explorer",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    protected override void OnClosed(EventArgs e)
    {
        _httpClient.Dispose();
        _httpClientChat.Dispose();
        _httpClientUsuarios.Dispose();
        _handlerUsuarios.Dispose();
        base.OnClosed(e);
    }
}

// ==========================================
// RESPUESTA PAGINADA DE LA API
// ==========================================

public class RespuestaPaginada
{
    public int Pagina { get; set; }
    public int Tamano { get; set; }
    public int Total { get; set; }
    public int TotalPaginas { get; set; }

    public bool TieneAnterior { get; set; }
    public bool TieneSiguiente { get; set; }

    public List<SetLego> Resultados { get; set; } = new();
}

// ==========================================
// RESPUESTA DEL CHATBOT LEGO
// ==========================================

public class RespuestaChat
{
    public string Respuesta { get; set; } = "";
}

// ==========================================
// LOGIN DE USUARIOS (RESPUESTA DEL BACKEND)
// ==========================================
public class RespuestaLoginUsuario
{
    public string Mensaje { get; set; } = "";
    public string Token { get; set; } = "";
    public string TokenType { get; set; } = "Bearer";
    public DateTime? ExpiresAtUtc { get; set; }
    public UsuarioAutenticado? Usuario { get; set; }
}

public class UsuarioAutenticado
{
    public long Id { get; set; }
    public string NombreUsuario { get; set; } = "";
    public string Email { get; set; } = "";
    public bool Activo { get; set; }
}
