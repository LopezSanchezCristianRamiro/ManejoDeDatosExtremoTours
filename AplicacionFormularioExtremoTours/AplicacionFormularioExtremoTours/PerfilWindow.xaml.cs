using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using BCrypt.Net;
using AplicacionFormularioExtremoToursBackend.Abstractions;
using AplicacionFormularioExtremoToursBackend.Models;

namespace AplicacionFormularioExtremoTours
{
    public partial class PerfilWindow : Window
    {
        private readonly ISupabaseService _svc;
        private readonly string _userName;
        private readonly long _userId;
        private bool _sync;

        public PerfilWindow(PerfilDto perfil, string userName, long userId, ISupabaseService svc)
        {
            InitializeComponent();

            _svc = svc;
            _userName = userName;
            _userId = userId;

            txtTituloPerfil.Text = $"Datos de {userName}";
            txtUserName.Text = userName;

            txtNombreUsuario.Text = perfil?.NombreUsuario ?? "";
            txtCorreo.Text = perfil?.Correo ?? "";
            txtNombres.Text = perfil?.Nombres ?? "";
            txtApellidos.Text = perfil?.Apellidos ?? "";
            txtCI.Text = perfil?.CI ?? "";

            UpdateMatchBar();
        }

        // ===== TopBar =====
        private void TitleBar_DragMove(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }
        private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void BtnMax_Click(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized) { WindowState = WindowState.Normal; BtnMax.Content = "▢"; }
            else { WindowState = WindowState.Maximized; BtnMax.Content = "❐"; }
        }
        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
        private void BtnBack_Click(object sender, RoutedEventArgs e) => Close();

        // ===== Mostrar/Ocultar =====
        private void ToggleActual_Click(object sender, RoutedEventArgs e)
        {
            if (txtActual.Visibility == Visibility.Collapsed)
            {
                txtActual.Text = pwdActual.Password;
                txtActual.Visibility = Visibility.Visible;
                pwdActual.Visibility = Visibility.Collapsed;
                btnToggleActual.Content = "🙈";
            }
            else
            {
                pwdActual.Password = txtActual.Text;
                pwdActual.Visibility = Visibility.Visible;
                txtActual.Visibility = Visibility.Collapsed;
                btnToggleActual.Content = "👁";
            }
        }
        private void ToggleNueva_Click(object sender, RoutedEventArgs e)
        {
            if (txtNueva.Visibility == Visibility.Collapsed)
            {
                txtNueva.Text = pwdNueva.Password;
                txtNueva.Visibility = Visibility.Visible;
                pwdNueva.Visibility = Visibility.Collapsed;
                btnToggleNueva.Content = "🙈";
            }
            else
            {
                pwdNueva.Password = txtNueva.Text;
                pwdNueva.Visibility = Visibility.Visible;
                txtNueva.Visibility = Visibility.Collapsed;
                btnToggleNueva.Content = "👁";
            }
            UpdateMatchBar();
        }
        private void ToggleConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (txtConfirm.Visibility == Visibility.Collapsed)
            {
                txtConfirm.Text = pwdConfirm.Password;
                txtConfirm.Visibility = Visibility.Visible;
                pwdConfirm.Visibility = Visibility.Collapsed;
                btnToggleConfirm.Content = "🙈";
            }
            else
            {
                pwdConfirm.Password = txtConfirm.Text;
                pwdConfirm.Visibility = Visibility.Visible;
                txtConfirm.Visibility = Visibility.Collapsed;
                btnToggleConfirm.Content = "👁";
            }
            UpdateMatchBar();
        }

        // ===== Sincronización y barra =====
        private void Pwd_Changed(object sender, RoutedEventArgs e)
        {
            if (_sync) return;
            _sync = true;

            if (sender == pwdNueva && txtNueva.Visibility == Visibility.Visible)
                txtNueva.Text = pwdNueva.Password;
            if (sender == pwdConfirm && txtConfirm.Visibility == Visibility.Visible)
                txtConfirm.Text = pwdConfirm.Password;
            if (sender == pwdActual && txtActual.Visibility == Visibility.Visible)
                txtActual.Text = pwdActual.Password;

            _sync = false;
            UpdateMatchBar();
        }

        private void Txt_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_sync) return;
            _sync = true;

            if (sender == txtNueva && pwdNueva.Visibility == Visibility.Visible)
                pwdNueva.Password = txtNueva.Text;
            if (sender == txtConfirm && pwdConfirm.Visibility == Visibility.Visible)
                pwdConfirm.Password = txtConfirm.Text;
            if (sender == txtActual && pwdActual.Visibility == Visibility.Visible)
                pwdActual.Password = txtActual.Text;

            _sync = false;
            UpdateMatchBar();
        }

        private string GetActual() =>
            txtActual.Visibility == Visibility.Visible ? txtActual.Text : pwdActual.Password;

        private string GetNueva() =>
            txtNueva.Visibility == Visibility.Visible ? txtNueva.Text : pwdNueva.Password;

        private string GetConfirm() =>
            txtConfirm.Visibility == Visibility.Visible ? txtConfirm.Text : pwdConfirm.Password;

        private void UpdateMatchBar()
        {
            var nueva = GetNueva();
            var conf = GetConfirm();

            if (string.IsNullOrEmpty(nueva) && string.IsNullOrEmpty(conf))
            {
                MatchBar.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#374151"));
                lblMatch.Text = "";
                return;
            }

            if (!string.IsNullOrEmpty(nueva) && nueva == conf)
            {
                MatchBar.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981")); // verde
                lblMatch.Text = "Las contraseñas coinciden";
                lblMatch.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
            }
            else
            {
                MatchBar.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444")); // rojo
                lblMatch.Text = "Las contraseñas no coinciden";
                lblMatch.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
            }
        }

        // ===== Guardar cambio =====
        private async void BtnCambiarPwd_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var actual = GetActual();
                var nueva = GetNueva();
                var confirm = GetConfirm();

                if (string.IsNullOrWhiteSpace(actual) ||
                    string.IsNullOrWhiteSpace(nueva) ||
                    string.IsNullOrWhiteSpace(confirm))
                {
                    MessageBox.Show("Completa los tres campos de contraseña.", "Validación",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (nueva.Length < 8)
                {
                    MessageBox.Show("La nueva contraseña debe tener al menos 8 caracteres.", "Validación",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (!string.Equals(nueva, confirm, StringComparison.Ordinal))
                {
                    MessageBox.Show("La confirmación no coincide con la nueva contraseña.", "Validación",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var idVerificado = await _svc.LoginAsync(_userName, actual);
                if (!idVerificado.HasValue || idVerificado.Value != _userId)
                {
                    MessageBox.Show("La contraseña actual es incorrecta.", "Validación",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var hash = BCrypt.Net.BCrypt.HashPassword(nueva, workFactor: 10);

                // Recomendado: RPC cambiar_password(_id, _hash)
                var ok = await _svc.ActualizarPasswordAsync(_userId, hash);

                if (!ok)
                {
                    MessageBox.Show("No se pudo actualizar la contraseña.", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                pwdActual.Clear(); pwdNueva.Clear(); pwdConfirm.Clear();
                txtActual.Clear(); txtNueva.Clear(); txtConfirm.Clear();
                UpdateMatchBar();

                MessageBox.Show("Contraseña actualizada correctamente.", "Éxito",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al cambiar contraseña: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
