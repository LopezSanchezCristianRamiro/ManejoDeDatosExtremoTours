using System;
using System.Windows;
using System.Windows.Input;

namespace AplicacionFormularioExtremoTours
{
    public partial class LoginWindow : Window
    {
        private bool _mostrarContrasena = false;
        private bool _sync = false;

        public LoginWindow()
        {
            InitializeComponent();
        }

        // ===== Barra personalizada =====
        private void TitleBar_DragMove(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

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

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

        // ===== Placeholders =====
        private void txtUsuario_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            UserPlaceholder.Visibility = string.IsNullOrWhiteSpace(txtUsuario.Text)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void pwdOculta_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (_mostrarContrasena || _sync) return;
            _sync = true;
            txtVisible.Text = pwdOculta.Password;
            _sync = false;

            PwdPlaceholder.Visibility = string.IsNullOrEmpty(pwdOculta.Password)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void txtVisible_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (!_mostrarContrasena || _sync) return;
            _sync = true;
            pwdOculta.Password = txtVisible.Text;
            _sync = false;

            PwdPlaceholder.Visibility = string.IsNullOrEmpty(txtVisible.Text)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        // ===== Mostrar / ocultar contraseña =====
        private void btnVer_Click(object sender, RoutedEventArgs e)
        {
            _mostrarContrasena = !_mostrarContrasena;

            if (_mostrarContrasena)
            {
                txtVisible.Text = pwdOculta.Password;
                txtVisible.Visibility = Visibility.Visible;
                pwdOculta.Visibility = Visibility.Collapsed;
                (sender as System.Windows.Controls.Button)!.Content = "🙈";
                PwdPlaceholder.Visibility = string.IsNullOrEmpty(txtVisible.Text)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                pwdOculta.Password = txtVisible.Text;
                pwdOculta.Visibility = Visibility.Visible;
                txtVisible.Visibility = Visibility.Collapsed;
                (sender as System.Windows.Controls.Button)!.Content = "👁";
                PwdPlaceholder.Visibility = string.IsNullOrEmpty(pwdOculta.Password)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // ===== Login =====
        private async void BtnIngresar_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var user = txtUsuario.Text?.Trim() ?? "";
                var pass = _mostrarContrasena ? (txtVisible.Text ?? "") : (pwdOculta.Password ?? "");

                if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
                {
                    lblEstado.Text = "Ingrese usuario y contraseña.";
                    return;
                }

                lblEstado.Text = "Verificando...";
                var id = await App.SupabaseService.LoginAsync(user, pass);

                if (id.HasValue)
                {
                    // Traer perfil para obtener nombre y ROL
                    var perfil = await App.SupabaseService.ObtenerPerfilAsync(id.Value);
                    var userName = perfil?.NombreUsuario ?? user;
                    var rol = perfil?.Rol ?? "Usuario";

                    var main = new MainWindow(id.Value, userName, rol)
                    {
                        WindowState = WindowState.Maximized
                    };

                    // 1) reasignar ventana principal
                    Application.Current.MainWindow = main;

                    // 2) mostrar main (sin Owner para que no dependa del login)
                    main.Owner = null;
                    main.Show();

                    // 3) ocultar y cerrar el login seguro en el Dispatcher
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        this.Hide();
                        this.Close();
                    }));

                    return;
                }

                lblEstado.Text = "Usuario o contraseña incorrectos.";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error en login: " + ex.Message, "Extremo Tours",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                lblEstado.Text = "Intente nuevamente.";
            }
        }

        // (Opcional) Enter para enviar
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BtnIngresar_Click(this, new RoutedEventArgs());
            }
            base.OnPreviewKeyDown(e);
        }

        private void txtUsuario_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BtnIngresar_Click(this, new RoutedEventArgs());
            }
        }

        private void pwdOculta_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BtnIngresar_Click(this, new RoutedEventArgs());
            }
        }

        private void txtVisible_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BtnIngresar_Click(this, new RoutedEventArgs());
            }
        }
    }
}
