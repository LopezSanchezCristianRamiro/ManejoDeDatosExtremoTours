using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using AplicacionFormularioExtremoTours.Models;
using AplicacionFormularioExtremoToursBackend.Abstractions;

namespace AplicacionFormularioExtremoTours
{
    public partial class UsuariosView : UserControl
    {
        private readonly ISupabaseService _svc;
        private readonly string _rolActual;

        public UsuariosView(ISupabaseService svc, string rolActual)
        {
            InitializeComponent();
            _svc = svc;
            _rolActual = rolActual;

            Loaded += async (_, __) => await RecargarAsync();
        }

        public Task CargarAsync() => RecargarAsync();

        // NUEVO: estado del checkbox (si no existe aún, queda false)
        private bool VerInactivos => ChkVerInactivos?.IsChecked == true;

        private async Task RecargarAsync(string filtro = "")
        {
            var lista = await _svc.ObtenerUsuariosConPersonaAsync(filtro, VerInactivos);
            GridUsuarios.ItemsSource = lista;
        }

        private async void BtnRefresh_Click(object sender, RoutedEventArgs e)
            => await RecargarAsync(TxtBuscar.Text?.Trim() ?? "");

        private async void BtnBuscar_Click(object sender, RoutedEventArgs e)
            => await RecargarAsync(TxtBuscar.Text?.Trim() ?? "");

        // NUEVO: cuando cambia el checkbox recarga automáticamente
        private async void ChkVerInactivos_Changed(object sender, RoutedEventArgs e)
            => await RecargarAsync(TxtBuscar.Text?.Trim() ?? "");

        private async void BtnNuevo_Click(object sender, RoutedEventArgs e)
        {
            var owner = Window.GetWindow(this);
            var w = new UsuariosAdminWindow(_svc, _rolActual) { Owner = owner };
            w.ShowDialog();

            await RecargarAsync(TxtBuscar.Text?.Trim() ?? "");
        }

        private async void BtnEditar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.Tag is not UserPersonaVM row) return;

            var owner = Window.GetWindow(this);
            var w = new UsuarioFormWindow(row) { Owner = owner };
            var ok = w.ShowDialog();

            if (ok == true)
                await RecargarAsync(TxtBuscar.Text?.Trim() ?? "");
        }

        private async void BtnAccion_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.Tag is not UserPersonaVM row)
                return;

            // ESTADO 0 = desactivado -> ACTIVAR
            if ((row.Estado ?? 0) == 0)
            {
                if (MessageBox.Show(
                        $"¿Desea ACTIVAR la cuenta de '{row.NombreUsuario}'?",
                        "Confirmar activación",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                var ok = await _svc.ActivarUsuarioAsync(row.IdUsuario);
                if (!ok)
                {
                    MessageBox.Show("No se pudo activar la cuenta.", "Aviso",
                                    MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                MessageBox.Show("Cuenta activada correctamente.", "OK",
                                MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                // ESTADO 1 = activo -> BORRAR (o desactivar)
                if (MessageBox.Show(
                        $"¿Eliminar al usuario '{row.NombreUsuario}'?",
                        "Confirmar eliminación",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                var ok = await _svc.BorrarUsuarioAsync(row.IdUsuario);
                if (!ok)
                {
                    MessageBox.Show("No se pudo borrar.", "Aviso",
                                    MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }

            var filtro = TxtBuscar.Text?.Trim() ?? "";
            await RecargarAsync(filtro);
        }
    }
}
