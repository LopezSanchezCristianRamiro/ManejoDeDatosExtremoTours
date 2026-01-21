using AplicacionFormularioExtremoToursBackend.Abstractions;
using AplicacionFormularioExtremoToursBackend.Models;
using AplicacionFormularioExtremoToursBackend.Models.Db;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace AplicacionFormularioExtremoTours
{
    public partial class ReservasView : UserControl
    {
        private readonly ISupabaseService _svc;
        private readonly long _userId;
        private readonly string _userName;

        public ObservableCollection<ReservaRowVM> Reservas { get; } = new();

        public bool EsAdmin { get; private set; }

        private ICollectionView _vista;
        private string _q = string.Empty;
        private DateTime? _desde = null;
        private DateTime? _hasta = null;
        private bool _soloHoy = false;
        private bool _verInactivas = false; // false = activas (estado 1), true = desactivadas (estado 0)

        public ICommand EditarCommand { get; }
        public ICommand BorrarCommand { get; }
        public ICommand VerDocumentoCommand { get; }

        public event Action? NuevaReservaRequested;
        public event Action<long>? EditarReservaRequested;

        public ReservasView(ISupabaseService svc, long userId, string userName, string rolActual)
        {
            InitializeComponent();

            EsAdmin = string.Equals(rolActual, "Administrador", StringComparison.OrdinalIgnoreCase);

            _svc = svc;
            _userId = userId;
            _userName = userName;

            DataContext = this;

            // ===== Commands =====
            EditarCommand = new RelayCommand(async o =>
            {
                if (o is ReservaRowVM vm)
                    EditarReservaRequested?.Invoke(vm.IdReserva);
                await Task.CompletedTask;
            });

            BorrarCommand = new RelayCommand(async o =>
            {
                if (o is not ReservaRowVM vm) return;

                // ===== Caso 1: reserva desactivada -> ACTIVAR =====
                if (vm.Estado == 0)
                {
                    var r = MessageBox.Show(
                        $"¿Activar la reserva #{vm.IdReserva}?\n\n" +
                        $"Contacto: {vm.Contacto}",
                        "Confirmar activación",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (r != MessageBoxResult.Yes) return;

                    try
                    {
                        var ok = await _svc.ActualizarEstadoReservaAsync(vm.IdReserva, 1);
                        if (!ok)
                        {
                            MessageBox.Show("No se pudo activar la reserva.", "Aviso",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                            return;
                        }

                        await CargarAsync();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"No se pudo activar la reserva: {ex.Message}", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }

                    return;
                }

                // ===== Caso 2: reserva activa -> BORRAR (lo que ya tenías) =====
                var resp = MessageBox.Show(
                    $"¿Borrar la reserva #{vm.IdReserva}?\n\n" +
                    $"Contacto: {vm.Contacto}\n" +
                    $"Fechas: {vm.FechaInicio:yyyy-MM-dd} → {vm.FechaFin:yyyy-MM-dd}",
                    "Confirmar",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (resp != MessageBoxResult.Yes) return;

                var owner = Window.GetWindow(this);
                var dlg = new PasswordDialog(
                    $"Para borrar la reserva #{vm.IdReserva}, ingresa tu contraseña de {_userName}:")
                {
                    Owner = owner
                };

                var okDlg = dlg.ShowDialog();
                if (okDlg != true) return;

                var password = dlg.Password?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(password))
                {
                    MessageBox.Show("Debes ingresar tu contraseña.", "Validación",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                try
                {
                    var loggedId = await _svc.LoginAsync(_userName, password);
                    if (!loggedId.HasValue || loggedId.Value != _userId)
                    {
                        MessageBox.Show("Contraseña incorrecta.", "Acceso denegado",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    await _svc.BorrarReservaPorRpcAsync(vm.IdReserva);
                    await CargarAsync();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"No se pudo borrar: {ex.Message}", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });

            VerDocumentoCommand = new RelayCommand(async o =>
            {
                if (o is not ReservaRowVM vm) return;

                try
                {
                    var row = await _svc.ObtenerReservaPorIdAsync(vm.IdReserva);
                    var url = row?.DocumentoURL;

                    if (string.IsNullOrWhiteSpace(url))
                    {
                        MessageBox.Show("Esta reserva no tiene documento generado aún.",
                            "Sin documento", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }

                    try
                    {
                        var psi = new ProcessStartInfo(url) { UseShellExecute = true };
                        Process.Start(psi);
                    }
                    catch (Exception ex2)
                    {
                        MessageBox.Show($"No se pudo abrir el enlace:\n{ex2.Message}",
                            "Error al abrir", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"No se pudo consultar el documento:\n{ex.Message}",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }

                await Task.CompletedTask;
            });

            // ===== Colección y vista filtrada =====
            _vista = CollectionViewSource.GetDefaultView(Reservas);
            _vista.Filter = FiltrarReserva;

            // Hook para “fechas en vivo” (DatePickerTextBox interno)
            Loaded += ReservasView_Loaded;

            _ = CargarAsync();
        }

        private void ReservasView_Loaded(object sender, RoutedEventArgs e)
        {
            // Enlazar al TextChanged del DatePickerTextBox (para filtrar mientras se teclea la fecha)
            HookDatePickerLive(DpDesde, d => _desde = d);
            HookDatePickerLive(DpHasta, d => _hasta = d);
        }

        private void HookDatePickerLive(DatePicker dp, Action<DateTime?> setter)
        {
            var tb = FindDescendant<DatePickerTextBox>(dp);
            if (tb != null)
            {
                tb.TextChanged += (s, e) =>
                {
                    if (DateTime.TryParse(tb.Text, out var d))
                        setter(d.Date);
                    else
                        setter(null);

                    AplicarFiltros();
                };
            }
        }

        public async Task CargarAsync()
        {
            try
            {
                IsEnabled = false;

                var lista = await _svc.ObtenerReservasConTuristasAsync();

                Reservas.Clear();

                // Estado objetivo según checkbox: 1 = activas, 0 = desactivadas
                var estadoObjetivo = _verInactivas ? 0 : 1;

                foreach (var dto in lista)
                {
                    // Si el DTO tiene estado, filtramos aquí
                    // (si por alguna razón dto.Estado es null, lo tratamos como 1)
                    int estadoDto = dto.Estado ?? 1;
                    if (estadoDto != estadoObjetivo)
                        continue;

                    // Contacto como NOTAS completas (sin truncar)
                    var contactoNotas = dto.Contacto ?? string.Empty;

                    var vm = new ReservaRowVM
                    {
                        IdReserva = dto.IdReserva,
                        Contacto = contactoNotas,
                        Nota = dto.Nota ?? string.Empty,
                        Total = (decimal)(dto.Total ?? 0m),
                        Hotel = dto.Hotel ?? string.Empty,
                        FechaInicio = dto.FechaInicio ?? DateTime.Today,
                        FechaFin = dto.FechaFin ?? dto.FechaInicio ?? DateTime.Today,
                        EncargadoNombre = dto.EncargadoNombre ?? string.Empty,
                        Turistas = dto.Turistas?.ToList() ?? new List<string>(),
                        Estado = estadoDto
                    };

                    if (vm.Turistas?.Any() == true)
                        vm.TuristasTexto = string.Join(", ", vm.Turistas.Where(t => !string.IsNullOrWhiteSpace(t)));

                    Reservas.Add(vm);
                }

                _vista.Refresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al cargar reservas: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsEnabled = true;
            }
        }

        /* ================= Filtros (en vivo) ================= */
        private bool FiltrarReserva(object obj)
        {
            if (obj is not ReservaRowVM r) return false;

            // 0) Estado (activas / desactivadas)
            if (_verInactivas)
            {
                if (r.Estado != 0) return false;
            }
            else
            {
                if (r.Estado != 1) return false;
            }

            // 1) Fechas
            var fecha = r.FechaInicio.Date;

            if (_soloHoy)
            {
                if (fecha != DateTime.Today) return false;
            }
            else
            {
                if (_desde.HasValue && fecha < _desde.Value.Date) return false;
                if (_hasta.HasValue && fecha > _hasta.Value.Date) return false;
            }

            // 2) Texto (busca en Contacto-notas, Encargado, Hotel y Turistas)
            if (!string.IsNullOrWhiteSpace(_q))
            {
                var q = _q.Trim().ToLowerInvariant();

                bool hit =
                    (r.Contacto?.ToLowerInvariant().Contains(q) ?? false) ||
                    (r.EncargadoNombre?.ToLowerInvariant().Contains(q) ?? false) ||
                    (r.Hotel?.ToLowerInvariant().Contains(q) ?? false) ||
                    (r.Turistas != null && r.Turistas.Any(t => (t ?? string.Empty).ToLowerInvariant().Contains(q)));

                if (!hit) return false;
            }

            return true;
        }

        private void AplicarFiltros()
        {
            _vista.Refresh();
        }

        // ===== Eventos de filtros (en vivo) =====
        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e)
        {
            _q = TxtBuscar.Text;
            AplicarFiltros();
        }

        private void DpDesde_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            _desde = DpDesde.SelectedDate;
            AplicarFiltros();
        }

        private void DpHasta_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            _hasta = DpHasta.SelectedDate;
            AplicarFiltros();
        }

        private void TgHoy_Checked(object sender, RoutedEventArgs e)
        {
            _soloHoy = true;
            DpDesde.IsEnabled = false;
            DpHasta.IsEnabled = false;
            AplicarFiltros();
        }

        private void TgHoy_Unchecked(object sender, RoutedEventArgs e)
        {
            _soloHoy = false;
            DpDesde.IsEnabled = true;
            DpHasta.IsEnabled = true;
            AplicarFiltros();
        }

        private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
        {
            TxtBuscar.Text = string.Empty;
        }

        private void BtnClearFilters_Click(object sender, RoutedEventArgs e)
        {
            TgHoy.IsChecked = false;
            _soloHoy = false;

            DpDesde.SelectedDate = null;
            DpHasta.SelectedDate = null;
            _desde = _hasta = null;

            TxtBuscar.Text = string.Empty;
            _q = string.Empty;

            DpDesde.IsEnabled = true;
            DpHasta.IsEnabled = true;

            AplicarFiltros();
        }

        private async void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            await CargarAsync();
        }

        private void BtnNueva_Click(object sender, RoutedEventArgs e)
        {
            NuevaReservaRequested?.Invoke();
        }

        // ===== Checkbox de reservas activas / desactivadas =====
        private async void ChkVerReservasInactivas_Changed(object sender, RoutedEventArgs e)
        {
            _verInactivas = (sender as ToggleButton)?.IsChecked == true;
            // Recargamos desde BD para respetar el estado actual de cada reserva
            await CargarAsync();
        }

        // ================== SCROLL SUAVE EN DATAGRID (rueda) ==================
        private void DataGrid_SmoothWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is not DataGrid grid) return;

            var sv = FindDescendant<ScrollViewer>(grid);
            if (sv == null) return;

            double step = e.Delta / 6.0;
            double target = sv.VerticalOffset - step;

            if (target < 0) target = 0;
            if (target > sv.ScrollableHeight) target = sv.ScrollableHeight;

            sv.ScrollToVerticalOffset(target);
            e.Handled = true;
        }

        // Helper para encontrar descendientes
        private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T t) return t;
                var result = FindDescendant<T>(child);
                if (result != null) return result;
            }
            return null;
        }
    }

    public class ReservaRowVM
    {
        public long IdReserva { get; set; }

        public string Contacto { get; set; } = ""; // NOTAS (texto largo)
        public string Nota { get; set; } = "";
        public decimal Total { get; set; }
        public string Hotel { get; set; } = "";
        public DateTime FechaInicio { get; set; }
        public DateTime FechaFin { get; set; }
        public string EncargadoNombre { get; set; } = "";
        public List<string> Turistas { get; set; } = new();
        public string TuristasTexto { get; set; } = "";
        public string? DocumentoUrl { get; set; }

        // 0 = desactivada, 1 = activa
        public int Estado { get; set; } = 1;
    }

    public class RelayCommand : ICommand
    {
        private readonly Func<object?, Task>? _executeAsync;
        private readonly Predicate<object?>? _canExecute;

        public RelayCommand(Func<object?, Task> executeAsync, Predicate<object?>? canExecute = null)
        {
            _executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
            _canExecute = canExecute;
        }

        public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

        public async void Execute(object? parameter)
        {
            if (_executeAsync != null)
                await _executeAsync(parameter);
        }

        public event EventHandler? CanExecuteChanged
        {
            add { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }
    }

    public class MetodoContactoConverter : IValueConverter, IMultiValueConverter
    {
        private static readonly Regex EmailRx =
            new Regex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PhoneRx =
            new Regex(@"\b(?:\+?\d[\d\s\-]{5,}\d)\b", RegexOptions.Compiled);

        private enum Tipo { Ninguno, Email, Telefono, WhatsApp }

        private static (Tipo tipo, string texto) Detectar(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return (Tipo.Ninguno, "—");

            var txt = s.Trim();

            var mEmail = EmailRx.Match(txt);
            if (mEmail.Success)
                return (Tipo.Email, $"Email: {mEmail.Value}");

            // WhatsApp por palabra clave
            if (txt.IndexOf("whatsapp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                Regex.IsMatch(txt, @"\bWA\b", RegexOptions.IgnoreCase))
            {
                // Busca también número para mostrarlo
                var mWa = PhoneRx.Match(txt);
                var val = mWa.Success ? mWa.Value : "WhatsApp";
                return (Tipo.WhatsApp, mWa.Success ? $"WhatsApp: {val}" : "WhatsApp");
            }

            var mPhone = PhoneRx.Match(txt);
            if (mPhone.Success)
                return (Tipo.Telefono, $"Cel: {mPhone.Value}");

            return (Tipo.Ninguno, "—");
        }

        // IValueConverter: devuelve el texto "Email: ..." / "Cel: ..." / "WhatsApp" / "—"
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var s = value as string;
            var (_, texto) = Detectar(s);
            return texto;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

        // IMultiValueConverter: se usa para decidir el icono (glifo) en XAML
        // values[0] = Contacto (string); values[1] = TextBlock (self) que pide el glifo
        public object Convert(object[] values, Type targetTypes, object parameter, CultureInfo culture)
        {
            var s = values != null && values.Length > 0 ? values[0] as string : null;
            var (tipo, _) = Detectar(s);

            // Segoe MDL2 Assets:
            //  (E74A) = Mail;  (E090) = Phone
            return tipo == Tipo.Email ? "" :
                   tipo == Tipo.Telefono || tipo == Tipo.WhatsApp ? "" : "";
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => Array.Empty<object>();
    }

    public class ContactoSoloNotasConverter : IValueConverter
    {
        private static readonly Regex EmailRx =
            new Regex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PhoneRx =
            new Regex(@"\b(?:\+?\d[\d\s\-]{5,}\d)\b", RegexOptions.Compiled);

        private static readonly Regex TagsRx =
            new Regex(@"\b(cel|celular|telf|telefono|tel|whatsapp|wa|email|correo)\b[:\s\-]*",
                      RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var s = value as string;
            if (string.IsNullOrWhiteSpace(s)) return "—";

            var limpio = EmailRx.Replace(s, "");
            limpio = PhoneRx.Replace(limpio, "");
            limpio = TagsRx.Replace(limpio, "");

            // Limpia separadores repetidos y espacios
            limpio = Regex.Replace(limpio, @"\s*[-–|•,:;]\s*", " ");
            limpio = Regex.Replace(limpio, @"\s{2,}", " ").Trim();

            return string.IsNullOrWhiteSpace(limpio) ? "—" : limpio;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
    public class EstadoReservaToAccionTextoConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var estado = 1;
            if (value is int i) estado = i;
            return estado == 0 ? "Activar" : "Borrar";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
