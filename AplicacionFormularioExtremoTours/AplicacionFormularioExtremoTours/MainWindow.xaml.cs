using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AplicacionFormularioExtremoToursBackend.Abstractions;

namespace AplicacionFormularioExtremoTours
{
    public partial class MainWindow : Window
    {
        private readonly long _userId;
        private readonly string _userName;
        private readonly string _rol;

        public MainWindow(long userId, string userName, string rol)
        {
            InitializeComponent();

            _userId = userId;
            _userName = userName;
            _rol = string.IsNullOrWhiteSpace(rol) ? "Usuario" : rol;

            // Mostrar usuario (píldora superior)
            txtUserNameTop.Text = $"{_userName} ({_rol})";

            // Solo admin ve el botón "Usuarios"
            if (btnUsuarios != null)
            {
                var esAdmin =
                    string.Equals(_rol, "Administrador", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(_rol, "ADMIN", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(_rol, "admin", StringComparison.OrdinalIgnoreCase);

                btnUsuarios.Visibility = esAdmin ? Visibility.Visible : Visibility.Collapsed;
            }

            // Cargar la vista de reservas al abrir
            Loaded += async (_, __) => await MostrarListadoReservasAsync();
        }

        /* =================== Navegación principal =================== */

        private async Task MostrarListadoReservasAsync()
        {
            // Crea la vista listado  (AQUÍ SE ARREGLA: se pasa _rol)
            var view = new ReservasView(App.SupabaseService, _userId, _userName, _rol);

            // Eventos para navegar desde el listado
            view.NuevaReservaRequested += () => MostrarFormularioReserva(null);
            view.EditarReservaRequested += id => AbrirEditarReservaWindow(id);

            MainContent.Content = view;
            await view.CargarAsync();
        }

        private void MostrarFormularioReserva(long? idReserva)
        {
            async void OnSaved() => await MostrarListadoReservasAsync();

            // Si implementas edición en el mismo formulario, pásale el idReserva
            var form = new ReservaFormView(_userId, App.SupabaseService, OnSaved, idReserva);
            MainContent.Content = form;
        }

        private async void AbrirEditarReservaWindow(long idReserva)
        {
            // Si tienes una ventana de edición modal
            var w = new EditarReservaView(App.SupabaseService, idReserva)
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var result = w.ShowDialog();
            if (result == true)
                await MostrarListadoReservasAsync();
        }

        /* =================== Sidebar buttons =================== */

        private async void BtnInicio_Click(object sender, RoutedEventArgs e)
            => await MostrarListadoReservasAsync();

        private async void BtnReservas_Click(object sender, RoutedEventArgs e)
            => await MostrarListadoReservasAsync();

        private async void BtnUsuarios_Click(object sender, RoutedEventArgs e)
        {
            // Navega a UsuariosView
            var v = new UsuariosView(App.SupabaseService, _rol);
            MainContent.Content = v;
            await v.CargarAsync();
        }

        private void BtnReportes_Click(object sender, RoutedEventArgs e)
            => MessageBox.Show("Vista de Reportes (pendiente).");

        private void BtnConfig_Click(object sender, RoutedEventArgs e)
            => MessageBox.Show("Configuración (pendiente).");

        /* =================== Topbar / Ventana =================== */

        private void TitleBar_DragMove(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void BtnMin_Click(object sender, RoutedEventArgs e)
            => WindowState = WindowState.Minimized;

        private void BtnMax_Click(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
                BtnMax.Content = "▢";
            }
            else
            {
                WindowState = WindowState.Maximized;
                BtnMax.Content = "❐";
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
            => Application.Current.Shutdown();

        /* =================== Menú de usuario =================== */

        private void btnUser_Click(object sender, RoutedEventArgs e)
        {
            if (btnUser.ContextMenu != null)
            {
                btnUser.ContextMenu.PlacementTarget = btnUser;
                btnUser.ContextMenu.IsOpen = true;
            }
        }

        private async void Menu_VerMisDatos_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var perfil = await App.SupabaseService.ObtenerPerfilAsync(_userId);
                var w = new PerfilWindow(perfil!, _userName, _userId, App.SupabaseService)
                {
                    WindowState = WindowState.Maximized
                };
                w.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudieron cargar los datos: {ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Menu_CerrarSesion_Click(object sender, RoutedEventArgs e)
        {
            var login = new LoginWindow();
            Application.Current.MainWindow = login;
            login.Show();
            Close();
        }
    }
}
