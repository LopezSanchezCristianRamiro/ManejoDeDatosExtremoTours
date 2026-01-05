using AplicacionFormularioExtremoToursBackend.Abstractions;
using AplicacionFormularioExtremoToursBackend.Models.Db;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace AplicacionFormularioExtremoTours
{
    public partial class ReservaFormView : UserControl
    {
        private readonly ISupabaseService _svc;
        private readonly long _userId;
        private readonly Action _onSaved;
        private readonly long? _idReserva;

        public ObservableCollection<TuristaVM> Turistas { get; } = new();
        public ObservableCollection<ItinerarioDiaVM> Itinerario { get; } = new();

        public ReservaFormView(long userId, ISupabaseService svc, Action onSaved, long? idReserva = null)
        {
            InitializeComponent();
            _svc = svc;
            _userId = userId;
            _onSaved = onSaved;
            _idReserva = idReserva;

            Loaded += async (_, __) =>
            {
                dgTuristas.ItemsSource = Turistas;

                icItinerario.ItemsSource = Itinerario;
                cbDias.ItemsSource = Enumerable.Range(1, 15).ToList();
                cbDias.SelectionChanged += CbDias_SelectionChanged;

                if (dpInicio.SelectedDate is null) dpInicio.SelectedDate = DateTime.Today;
                if (dpFin.SelectedDate is null) dpFin.SelectedDate = DateTime.Today;

                dpFin.DisplayDateStart = dpInicio.SelectedDate;
                dpInicio.SelectedDateChanged += (s, e) =>
                {
                    dpFin.DisplayDateStart = dpInicio.SelectedDate;
                    if (dpFin.SelectedDate.HasValue &&
                        dpInicio.SelectedDate.HasValue &&
                        dpFin.SelectedDate.Value < dpInicio.SelectedDate.Value)
                    {
                        dpFin.SelectedDate = dpInicio.SelectedDate;
                    }
                    UpdateItinerarioFromDates();
                };
                dpFin.SelectedDateChanged += (s, e) =>
                {
                    if (dpFin.SelectedDate.HasValue &&
                        dpInicio.SelectedDate.HasValue &&
                        dpFin.SelectedDate.Value < dpInicio.SelectedDate.Value)
                    {
                        dpFin.SelectedDate = dpInicio.SelectedDate;
                    }
                    UpdateItinerarioFromDates();
                };

                UpdateItinerarioFromDates();

                if (_idReserva.HasValue)
                    await CargarReservaAsync(_idReserva.Value);
            };
        }

        // ------------ construir y parsear "contacto" ------------
        private static readonly Regex _rgxEmail = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.IgnoreCase);
        private static readonly Regex _rgxPhone = new(@"^[\+\d][\d\s\-()]{5,}$");

        private string ConstruirContactoUnico(string nombre, string metodo)
        {
            nombre = (nombre ?? "").Trim();
            metodo = (metodo ?? "").Trim();

            string etiqueta = _rgxEmail.IsMatch(metodo) ? "Email" :
                              _rgxPhone.IsMatch(metodo) ? "Cel" : "Contacto";

            return string.IsNullOrWhiteSpace(nombre)
                ? metodo
                : $"{nombre} - {etiqueta}: {metodo}";
        }

        private void ParsearContactoAControles(string contactoPlano)
        {
            if (string.IsNullOrWhiteSpace(contactoPlano))
            {
                txtNombreContacto.Text = "";
                txtMetodoContacto.Text = "";
                return;
            }

            var txt = contactoPlano.Trim();
            var idx = txt.IndexOf(" - ", StringComparison.Ordinal);
            if (idx > 0)
            {
                txtNombreContacto.Text = txt.Substring(0, idx).Trim();
                var resto = txt.Substring(idx + 3).Trim();
                var idx2 = resto.IndexOf(':');
                if (idx2 > 0) resto = resto.Substring(idx2 + 1).Trim();
                txtMetodoContacto.Text = resto;
            }
            else
            {
                if (_rgxEmail.IsMatch(txt) || _rgxPhone.IsMatch(txt))
                {
                    txtNombreContacto.Text = "";
                    txtMetodoContacto.Text = txt;
                }
                else
                {
                    txtNombreContacto.Text = txt;
                    txtMetodoContacto.Text = "";
                }
            }
        }
        // ---------------------------------------------------------

        private void CbDias_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cbDias.SelectedItem is int nDias)
                RegenerarItinerario(nDias);
        }

        private void RegenerarItinerario(int nDias)
        {
            if (nDias < 1) nDias = 1;
            Itinerario.Clear();
            for (int i = 1; i <= nDias; i++)
                Itinerario.Add(new ItinerarioDiaVM { Dia = i, Titulo = $"DÍA {i}", Contenido = string.Empty });
        }

        private void UpdateItinerarioFromDates()
        {
            var ini = dpInicio.SelectedDate ?? DateTime.Today;
            var fin = dpFin.SelectedDate ?? ini;
            int dias = Math.Max(1, (fin - ini).Days + 1);
            dias = Math.Min(15, dias);
            if (Itinerario.Count != dias)
                RegenerarItinerario(dias);
        }

        private async Task CargarReservaAsync(long idReserva)
        {
            try
            {
                var r = await _svc.ObtenerReservaPorIdAsync(idReserva);
                if (r == null)
                {
                    MessageBox.Show("No se encontró la reserva.", "Aviso",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                ParsearContactoAControles(r.Contacto ?? "");
                txtNota.Text = r.Nota ?? "";
                txtHotel.Text = r.Hotel ?? "";
                txtTotal.Text = r.Total?.ToString() ?? "";

                dpInicio.SelectedDate = r.FechaInicio == default ? DateTime.Today : r.FechaInicio;
                dpFin.SelectedDate = r.FechaFin == default ? DateTime.Today : r.FechaFin;

                UpdateItinerarioFromDates();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al cargar: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnItinerarioDesdeFechas_Click(object sender, RoutedEventArgs e)
        {
            UpdateItinerarioFromDates();
        }

        private void BtnAgregarTurista_Click(object sender, RoutedEventArgs e)
        {
            var nombres = tNombres?.Text?.Trim() ?? "";
            var pAp = tPrimerApellido?.Text?.Trim() ?? "";
            var sAp = tSegundoApellido?.Text?.Trim();
            var nac = tNacionalidad?.Text?.Trim() ?? "";
            var doc = tDocumento?.Text?.Trim() ?? "";
            var restr = tRestriccion?.Text?.Trim();

            if (string.IsNullOrWhiteSpace(nombres) ||
                string.IsNullOrWhiteSpace(pAp) ||
                string.IsNullOrWhiteSpace(nac) ||
                string.IsNullOrWhiteSpace(doc))
            {
                MessageBox.Show("Completa Nombres, Primer Apellido, Nacionalidad y Documento.",
                    "Validación", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Turistas.Add(new TuristaVM
            {
                Nombres = nombres,
                PrimerApellido = pAp,
                SegundoApellido = sAp,
                Nacionalidad = nac,
                DocumentoIdentidad = doc,
                RestriccionAlimento = restr
            });

            tNombres.Text = "";
            tPrimerApellido.Text = "";
            tSegundoApellido.Text = "";
            tNacionalidad.Text = "";
            tDocumento.Text = "";
            tRestriccion.Text = "";
        }

        private void BtnQuitarTurista_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is TuristaVM vm)
                Turistas.Remove(vm);
        }

        private async void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidarFormulario()) return;

            try
            {
                if (_idReserva.HasValue)
                {
                    MessageBox.Show("Edición no implementada aún. Actualmente sólo crea reservas nuevas.",
                        "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Mostrar overlay y bloquear
                OverlayGuardando.Visibility = Visibility.Visible;
                btnGuardar.IsEnabled = false;

                var contactoUnico = ConstruirContactoUnico(
                    txtNombreContacto.Text, txtMetodoContacto.Text);

                var reserva = new ReservaRow
                {
                    Contacto = contactoUnico,
                    Nota = txtNota.Text?.Trim(),
                    Total = ObtenerTotalSeguro(),
                    Hotel = string.IsNullOrWhiteSpace(txtHotel.Text) ? "Sin hotel" : txtHotel.Text.Trim(),
                    Estado = 1,
                    FechaInicio = dpInicio.SelectedDate ?? DateTime.Today,
                    FechaFin = dpFin.SelectedDate ?? DateTime.Today,
                    IdUsuario = _userId
                };

                var idReserva = await _svc.InsertarReservaAsync(reserva);

                foreach (var t in Turistas)
                {
                    var persona = new PersonaRow
                    {
                        Nombres = t.Nombres,
                        PrimerApellido = t.PrimerApellido,
                        SegundoApellido = t.SegundoApellido,
                        Ci = t.DocumentoIdentidad
                    };
                    var idPersona = await _svc.InsertarPersonaAsync(persona);

                    var turista = new TuristaRow
                    {
                        IdReserva = idReserva,
                        IdPersona = idPersona,
                        Nacionalidad = t.Nacionalidad,
                        DocumentoIdentidad = t.DocumentoIdentidad,
                        RestriccionAlimento = t.RestriccionAlimento
                    };
                    await _svc.InsertarTuristaAsync(turista);
                }

                var detallePlan = (txtDetallePlan.Text ?? string.Empty).Trim();
                var noIncluye = (txtNoIncluye.Text ?? string.Empty).Trim();
                var recomendaciones = (txtRecomendaciones.Text ?? string.Empty).Trim();
                var itinerarioTexto = ConstruirItinerarioPlano();

                string? urlDocumento = await _svc.GenerarDocumentoReservaAsync(
                    idReserva, detallePlan, noIncluye, recomendaciones, itinerarioTexto);

                if (!string.IsNullOrWhiteSpace(urlDocumento))
                    await _svc.ActualizarReservaDocumentoUrlAsync(idReserva, urlDocumento);

                MessageBox.Show("Reserva creada correctamente.", "OK",
                    MessageBoxButton.OK, MessageBoxImage.Information);

                _onSaved?.Invoke();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al guardar: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                OverlayGuardando.Visibility = Visibility.Collapsed;
                btnGuardar.IsEnabled = true;
            }
        }

        private string ConstruirItinerarioPlano()
        {
            if (Itinerario.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            foreach (var d in Itinerario)
            {
                sb.AppendLine($"DÍA {d.Dia}");
                if (!string.IsNullOrWhiteSpace(d.Contenido))
                    sb.AppendLine(d.Contenido.Trim());
                sb.AppendLine();
            }
            return sb.ToString().Trim();
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) => _onSaved?.Invoke();

        private bool ValidarFormulario()
        {
            if (string.IsNullOrWhiteSpace(txtNombreContacto.Text))
            {
                MessageBox.Show("El nombre del contacto es requerido.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (string.IsNullOrWhiteSpace(txtMetodoContacto.Text))
            {
                MessageBox.Show("El método de contacto (correo o celular) es requerido.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var metodo = txtMetodoContacto.Text.Trim();
            if (!(_rgxEmail.IsMatch(metodo) || _rgxPhone.IsMatch(metodo)))
            {
                if (MessageBox.Show(
                        "El método de contacto no parece un correo ni un número válido. ¿Deseas continuar de todas formas?",
                        "Validación",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question) == MessageBoxResult.No)
                    return false;
            }

            if (string.IsNullOrWhiteSpace(txtNota.Text))
            {
                MessageBox.Show("Nota es requerida.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var totalTxt = txtTotal?.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(totalTxt) &&
                !decimal.TryParse(totalTxt, NumberStyles.Number, CultureInfo.InvariantCulture, out _) &&
                !decimal.TryParse(totalTxt, NumberStyles.Number, CultureInfo.CurrentCulture, out _))
            {
                MessageBox.Show("Total inválido.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var ini = dpInicio.SelectedDate ?? DateTime.Today;
            var fin = dpFin.SelectedDate ?? DateTime.Today;
            if (fin < ini)
            {
                MessageBox.Show("Fecha fin no puede ser menor a fecha inicio.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (Turistas.Count == 0)
            {
                MessageBox.Show("Debes agregar al menos un turista a la reserva.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            return true;
        }

        private decimal ObtenerTotalSeguro()
        {
            var txt = txtTotal?.Text?.Trim();
            if (decimal.TryParse(txt, NumberStyles.Number, CultureInfo.InvariantCulture, out var v))
                return v;

            if (decimal.TryParse(txt, NumberStyles.Number, CultureInfo.CurrentCulture, out v))
                return v;

            return 0m;
        }
    }

    public class TuristaVM
    {
        public string Nombres { get; set; } = "";
        public string PrimerApellido { get; set; } = "";
        public string? SegundoApellido { get; set; }
        public string Nacionalidad { get; set; } = "";
        public string DocumentoIdentidad { get; set; } = "";
        public string? RestriccionAlimento { get; set; }
    }

    public class ItinerarioDiaVM
    {
        public int Dia { get; set; }
        public string Titulo { get; set; } = "";
        public string? Contenido { get; set; }
    }

    // int -> bool (true si > 0)
    public class GreaterThanZeroConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                if (value == null) return false;
                if (value is int i) return i > 0;
                if (int.TryParse(value.ToString(), out var n)) return n > 0;
            }
            catch { }
            return false;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            Binding.DoNothing;
    }
}
