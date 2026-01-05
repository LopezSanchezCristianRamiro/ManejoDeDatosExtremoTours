using AplicacionFormularioExtremoToursBackend.Abstractions;
using AplicacionFormularioExtremoToursBackend.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls; // para Button
using System.Windows.Input;    // para CommitEdit

namespace AplicacionFormularioExtremoTours
{
    public partial class EditarReservaView : Window
    {
        private readonly ISupabaseService _svc;
        private readonly long _idReserva;

        public EditarReservaVM VM { get; } = new EditarReservaVM();

        public EditarReservaView(ISupabaseService svc, long idReserva)
        {
            InitializeComponent();
            _svc = svc;
            _idReserva = idReserva;
            DataContext = VM;

            Loaded += async (_, __) => await CargarAsync();
        }

        private async Task CargarAsync()
        {
            try
            {
                var data = await _svc.ObtenerReservaConTuristasPorIdAsync(_idReserva);

                VM.Reserva = new ReservaCabeceraEdit
                {
                    IdReserva = data.IdReserva,
                    Contacto = data.Contacto,
                    Nota = data.Notas ?? data.Nota,
                    Total = data.MontoTotal ?? data.Total,
                    Hotel = data.Hotel,
                    FechaInicio = data.FechaInicio ?? data.Fecha,
                    FechaFin = data.FechaFin
                };

                // snapshot original para detec. de cambios
                VM.ReservaOriginal = VM.Reserva.DeepClone();

                VM.Turistas.Clear();
                VM.TuristasEliminados.Clear();

                foreach (var t in data.Turistas)
                {
                    var item = new TuristaGridItem
                    {
                        IdTurista = t.IdTurista,
                        IdPersona = t.IdPersona,
                        Nombres = t.Nombres,
                        PrimerApellido = t.PrimerApellido,
                        SegundoApellido = t.SegundoApellido,
                        Nacionalidad = t.Nacionalidad,
                        DocumentoIdentidad = string.IsNullOrWhiteSpace(t.DocumentoIdentidad) ? t.CI : t.DocumentoIdentidad,
                        RestriccionAlimento = t.RestriccionAlimento
                    };
                    VM.Turistas.Add(item);
                }

                // snapshot de turistas
                VM.TuristasOriginal = VM.Turistas.Select(x => x.DeepClone()).ToList();

                VM.NuevoTurista = new TuristaGridItem();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al cargar la reserva: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                DialogResult = false;
                Close();
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private async void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            // forza commit de ediciones en DataGrid
            dgTuristas.CommitEdit(DataGridEditingUnit.Cell, true);
            dgTuristas.CommitEdit(DataGridEditingUnit.Row, true);
            FocusManager.SetFocusedElement(this, (IInputElement)this); // quita foco de celdas

            if (string.IsNullOrWhiteSpace(VM.Reserva.Contacto))
            {
                MessageBox.Show("El campo Contacto es obligatorio.", "Validación", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            VM.IsBusy = true;
            try
            {
                // 1) Actualizar cabecera
                var okCab = await _svc.ActualizarReservaAsync(new ReservaUpdate
                {
                    IdReserva = VM.Reserva.IdReserva,

                    // Reales
                    Contacto = VM.Reserva.Contacto?.Trim(),
                    Nota = VM.Reserva.Nota,
                    Total = VM.Reserva.Total,
                    Hotel = VM.Reserva.Hotel,
                    FechaInicio = VM.Reserva.FechaInicio,
                    FechaFin = VM.Reserva.FechaFin,

                    // Compatibilidad
                    Plan = VM.Reserva.Contacto,
                    Fecha = VM.Reserva.FechaInicio,
                    MontoTotal = VM.Reserva.Total,
                    Notas = VM.Reserva.Nota
                });

                if (!okCab) throw new Exception("No se pudo actualizar la cabecera de la reserva.");

                // 2) Actualizar turistas de forma INCREMENTAL (update/insert/delete)
                var lista = VM.Turistas
                    .Where(t => !string.IsNullOrWhiteSpace(t.Nombres))
                    .Select(t => new TuristaUpdate
                    {
                        IdTurista = t.IdTurista,
                        IdPersona = t.IdPersona,
                        Nombres = t.Nombres?.Trim(),
                        PrimerApellido = t.PrimerApellido?.Trim(),
                        SegundoApellido = t.SegundoApellido?.Trim(),
                        Nacionalidad = t.Nacionalidad?.Trim(),
                        DocumentoIdentidad = t.DocumentoIdentidad?.Trim(),
                        RestriccionAlimento = t.RestriccionAlimento?.Trim(),
                        CI = t.DocumentoIdentidad?.Trim() // compat
                    }).ToList();

                var okTur = await _svc.ReemplazarTuristasDeReservaAsync(VM.Reserva.IdReserva, lista, VM.TuristasEliminados.ToList());
                if (!okTur) throw new Exception("No se pudo actualizar la lista de turistas.");

                // 3) Actualizar documento SOLO si hubo cambios que lo afecten
                bool docCambios = DocumentoNecesitaActualizacion(
                 VM.ReservaOriginal, VM.Reserva,
                 VM.TuristasOriginal, VM.Turistas);

                if (docCambios)
                {
                    var r = await _svc.ObtenerReservaPorIdAsync(VM.Reserva.IdReserva);

                    if (!string.IsNullOrWhiteSpace(r?.DocumentoURL))
                    {
                        // Actualiza el MISMO archivo en Drive:
                        // - refresca tokens (CONTACTO, HOTEL, NOTA, FECHAS, TOTAL, ENCARGADO)
                        // - regenera SOLO la tabla de turistas
                        // - NO toca itinerario/servicios/no incluidos/recomendaciones
                        var ok = await _svc.ActualizarDocumentoReservaEnSitioAsync(VM.Reserva.IdReserva);
                        if (!ok) throw new Exception("No se pudo actualizar el documento existente.");
                    }
                    else
                    {
                        // Primera vez: crea el documento nuevo y guarda la URL
                        var url = await _svc.GenerarDocumentoReservaAsync(
                            VM.Reserva.IdReserva,
                            detallePlan: VM.Reserva.Contacto ?? "",
                            noIncluye: "",
                            recomendaciones: VM.Reserva.Nota ?? "",
                            itinerarioPlano: ""
                        );

                        if (!string.IsNullOrWhiteSpace(url))
                            await _svc.ActualizarReservaDocumentoUrlAsync(VM.Reserva.IdReserva, url!);
                    }
                }

                MessageBox.Show("Cambios guardados correctamente.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al guardar: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                VM.IsBusy = false;
            }
        }

        private bool DocumentoNecesitaActualizacion(
            ReservaCabeceraEdit original, ReservaCabeceraEdit actual,
            IList<TuristaGridItem> turistasOriginal, IList<TuristaGridItem> turistasActual)
        {
            // campos que aparecen en el voucher
            if (!string.Equals(original.Contacto ?? "", actual.Contacto ?? "", StringComparison.Ordinal)) return true;
            if (!string.Equals(original.Nota ?? "", actual.Nota ?? "", StringComparison.Ordinal)) return true;
            if ((original.Total ?? 0m) != (actual.Total ?? 0m)) return true;
            if (!string.Equals(original.Hotel ?? "", actual.Hotel ?? "", StringComparison.Ordinal)) return true;
            if (original.FechaInicio?.Date != actual.FechaInicio?.Date) return true;
            if (original.FechaFin?.Date != actual.FechaFin?.Date) return true;

            // turistas (nombre/doc/nacionalidad/restricción)
            // comparar por IdTurista cuando exista, sino por huella (Nombre+Doc).
            string Key(TuristaGridItem t) =>
                $"{t.IdTurista?.ToString() ?? ""}|{(t.Nombres ?? "").Trim()}|{(t.PrimerApellido ?? "").Trim()}|{(t.SegundoApellido ?? "").Trim()}|{(t.DocumentoIdentidad ?? "").Trim()}|{(t.Nacionalidad ?? "").Trim()}|{(t.RestriccionAlimento ?? "").Trim()}";

            var setA = new HashSet<string>(turistasOriginal.Select(Key));
            var setB = new HashSet<string>(turistasActual.Select(Key));
            if (!setA.SetEquals(setB)) return true;

            return false;
        }

        private void BtnAgregarALaLista_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(VM.NuevoTurista?.Nombres))
            {
                MessageBox.Show("Completa al menos el nombre del turista.", "Validación", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            VM.Turistas.Add(new TuristaGridItem
            {
                Nombres = VM.NuevoTurista.Nombres?.Trim(),
                PrimerApellido = VM.NuevoTurista.PrimerApellido?.Trim(),
                SegundoApellido = VM.NuevoTurista.SegundoApellido?.Trim(),
                Nacionalidad = VM.NuevoTurista.Nacionalidad?.Trim(),
                DocumentoIdentidad = VM.NuevoTurista.DocumentoIdentidad?.Trim(),
                RestriccionAlimento = VM.NuevoTurista.RestriccionAlimento?.Trim()
            });

            VM.NuevoTurista = new TuristaGridItem();
        }

        // marcar para eliminar (se elimina al Guardar). Remuevo de la grilla para feedback visual.
        private void BtnQuitarTurista_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is TuristaGridItem item)
            {
                if (item.IdTurista.HasValue)
                    VM.TuristasEliminados.Add(item.IdTurista.Value);

                VM.Turistas.Remove(item);
            }
        }

        // Forzar commit suave en edición de celdas (para que UpdateSourceTrigger=PropertyChanged no pierda cambios)
        private void dgTuristas_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction == DataGridEditAction.Commit)
            {
                dgTuristas.Dispatcher.InvokeAsync(() =>
                {
                    dgTuristas.CommitEdit(DataGridEditingUnit.Row, true);
                });
            }
        }

        // Asegura que cambios de celda actual se apliquen al mover foco
        private void dgTuristas_CurrentCellChanged(object sender, EventArgs e)
        {
            if (dgTuristas.CommitEdit(DataGridEditingUnit.Row, true))
                dgTuristas.Items.Refresh();
        }
    }

    // ======== VM / DTOs de la vista ========

    public class EditarReservaVM : BindableBase
    {
        private bool _isBusy;
        public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value, nameof(IsBusy)); }

        private ReservaCabeceraEdit _reserva = new();
        public ReservaCabeceraEdit Reserva { get => _reserva; set => Set(ref _reserva, value, nameof(Reserva)); }

        // snapshot
        public ReservaCabeceraEdit ReservaOriginal { get; set; } = new ReservaCabeceraEdit();

        private TuristaGridItem _nuevo = new();
        public TuristaGridItem NuevoTurista { get => _nuevo; set => Set(ref _nuevo, value, nameof(NuevoTurista)); }

        private ObservableCollection<TuristaGridItem> _turistas = new();
        public ObservableCollection<TuristaGridItem> Turistas
        {
            get => _turistas;
            set => Set(ref _turistas, value, nameof(Turistas));
        }

        // snapshot turistas
        public List<TuristaGridItem> TuristasOriginal { get; set; } = new List<TuristaGridItem>();

        // eliminados (Ids) para procesar al guardar
        public HashSet<long> TuristasEliminados { get; } = new HashSet<long>();
    }

    public static class CloneExtensions
    {
        public static ReservaCabeceraEdit DeepClone(this ReservaCabeceraEdit r) => new ReservaCabeceraEdit
        {
            IdReserva = r.IdReserva,
            Contacto = r.Contacto,
            Nota = r.Nota,
            Total = r.Total,
            Hotel = r.Hotel,
            FechaInicio = r.FechaInicio,
            FechaFin = r.FechaFin
        };

        public static TuristaGridItem DeepClone(this TuristaGridItem t) => new TuristaGridItem
        {
            IdTurista = t.IdTurista,
            IdPersona = t.IdPersona,
            Nombres = t.Nombres,
            PrimerApellido = t.PrimerApellido,
            SegundoApellido = t.SegundoApellido,
            Nacionalidad = t.Nacionalidad,
            DocumentoIdentidad = t.DocumentoIdentidad,
            RestriccionAlimento = t.RestriccionAlimento
        };
    }

    public class ReservaCabeceraEdit
    {
        public long IdReserva { get; set; }
        public string? Contacto { get; set; }
        public string? Nota { get; set; }
        public decimal? Total { get; set; }
        public string? Hotel { get; set; }
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaFin { get; set; }
    }

    public class TuristaGridItem
    {
        public long? IdTurista { get; set; }
        public long? IdPersona { get; set; }
        public string? Nombres { get; set; }
        public string? PrimerApellido { get; set; }
        public string? SegundoApellido { get; set; }
        public string? Nacionalidad { get; set; }
        public string? DocumentoIdentidad { get; set; }
        public string? RestriccionAlimento { get; set; }
    }

    // Implementación mínima de INotifyPropertyChanged para enlazar
    public abstract class BindableBase : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        protected void Raise(string name) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
        protected bool Set<T>(ref T field, T value, string name)
        {
            if (Equals(field, value)) return false;
            field = value;
            Raise(name);
            return true;
        }
    }
}
