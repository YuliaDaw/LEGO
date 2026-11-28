
using LEGO.Modelo;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;
using System.Windows.Input;

namespace LEGO.Frontend.WPF;

public partial class MainWindow : Window
{
    private readonly HttpClient _httpClient;
    private readonly HttpClient _httpClientChat;
    private bool _chatEnviando = false;

    private const string ApiUrl = "http://localhost:5199";
    private const int TamanoPagina = 24;

    private int _paginaActual = 1;
    private int _totalPaginas = 0;
    private int _totalRegistros = 0;

    private string _busqueda = "";
    private int? _anio;
    private int? _minPiezas;

    private bool _cargando = false;

    // Set seleccionado para el popup
    private DetalleSetLego? _detalleActual;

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

        TxtEstado.Text = "Preparando catálogo LEGO...";
    }

    // ======================================
    // CARGA INICIAL
    // ======================================

    private async void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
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
        if (_cargando)
            return;

        _cargando = true;

        BtnAnterior.IsEnabled = false;
        BtnSiguiente.IsEnabled = false;

        TxtEstado.Text = "Cargando sets LEGO...";

        try
        {
            string url =
                $"/api/sets/pagina?pagina={pagina}" +
                $"&tamano={TamanoPagina}";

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

            var respuesta = await _httpClient
                .GetFromJsonAsync<RespuestaPaginada>(url);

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

            TxtEstado.Text = _totalRegistros == 0
                ? "No se encontraron sets LEGO."
                : $"Mostrando {mostrados} sets LEGO. " +
                  "Haz doble clic para ver el detalle.";
        }
        catch (Exception ex)
        {
            MostrarError(ex);
        }
        finally
        {
            _cargando = false;

            BtnAnterior.IsEnabled =
                _paginaActual > 1;

            BtnSiguiente.IsEnabled =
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

            var detalle = await _httpClient
                .GetFromJsonAsync<DetalleSetLego>(
                    $"/api/sets/detalle/{numero}");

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

            _detalleActual = detalle;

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

        _detalleActual = null;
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
    // ABRIR REBRICKABLE
    // ======================================

    private void AbrirRebrickable_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_detalleActual == null)
            return;

        string url = _detalleActual.UrlRebrickable;

        if (!Uri.TryCreate(
                url,
                UriKind.Absolute,
                out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.Host != "rebrickable.com")
        {
            MessageBox.Show(
                "El enlace de Rebrickable no es válido.",
                "LEGO Explorer");

            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "No se pudo abrir Rebrickable.\n\n" +
                ex.Message,
                "LEGO Explorer",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    // ======================================
    // ASISTENTE LEGO IA
    // ======================================

    private void BtnAbrirChat_Click(
        object sender, RoutedEventArgs e)
    {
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
        if (_chatEnviando)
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
