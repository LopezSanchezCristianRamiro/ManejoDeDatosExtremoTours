using System;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using AplicacionFormularioExtremoToursBackend.Abstractions;
using AplicacionFormularioExtremoToursBackend.Models.Db;

namespace AplicacionFormularioExtremoTours
{
    public partial class UsuariosAdminWindow : Window
    {
        private readonly ISupabaseService _svc;
        private readonly string _rolActual; // rol del usuario logueado (para reforzar seguridad)

        public UsuariosAdminWindow(ISupabaseService svc, string rolActual)
        {
            InitializeComponent();
            _svc = svc;
            _rolActual = rolActual;

            // Doble chequeo: si no es admin, cierra
            if (!string.Equals(_rolActual, "Administrador", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("No tienes permiso para gestionar usuarios.", "Permisos",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) => Close();

        private async void BtnCrear_Click(object sender, RoutedEventArgs e)
        {
            // ========= 1) Leer campos =========
            // Persona
            var nombres = (txtNombres.Text ?? "").Trim();
            var primerApellido = (txtPrimerApellido.Text ?? "").Trim();
            var segundoApellido = (txtSegundoApellido.Text ?? "").Trim();
            var ci = (txtCi.Text ?? "").Trim();

            // Usuario
            var nombreUsuario = (txtNombreUsuario.Text ?? "").Trim();
            var correo = (txtCorreo.Text ?? "").Trim();
            var rol = ((cbRol.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "Trabajador").Trim();

            // ========= 2) Validaciones mínimas =========
            if (string.IsNullOrWhiteSpace(nombres) || string.IsNullOrWhiteSpace(primerApellido))
            {
                MessageBox.Show("Nombres y primer apellido son obligatorios.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(nombreUsuario))
            {
                MessageBox.Show("Ingresa un nombre de usuario.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(correo, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            {
                MessageBox.Show("Correo electrónico no válido.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (rol != "Trabajador" && rol != "Administrador")
            {
                MessageBox.Show("Rol no permitido.", "Validación",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                // ========= 3) Generar contraseña y hashear (BCrypt) =========
                var passwordPlano = GenerarPassword(8);
                var hash = BCrypt.Net.BCrypt.HashPassword(passwordPlano, workFactor: 10);

                // ========= 4) Llamar RPC (bypassa RLS) =========
                var (idPersona, idUsuario) = await _svc.CrearUsuarioYPersonaPorRpcAsync(
                    nombres: nombres,
                    primerApellido: primerApellido,
                    segundoApellido: string.IsNullOrWhiteSpace(segundoApellido) ? null : segundoApellido,
                    ci: string.IsNullOrWhiteSpace(ci) ? null : ci,
                    nombreUsuario: nombreUsuario,
                    correo: correo,
                    hashBCrypt: hash,
                    rol: rol
                );

                // ========= 5) Enviar contraseña por correo =========
                await EnviarCorreoAsync(
                    to: correo,
                    subject: "Tu cuenta en Extremo Tours",
                    body:
        $@"Hola {nombres},

Se creó tu cuenta en Extremo Tours.

Usuario: {nombreUsuario}
Contraseña: {passwordPlano}

Por seguridad, cámbiala al ingresar.

Saludos."
                );

                // ========= 6) OK =========
                MessageBox.Show($"Usuario creado (ID: {idUsuario}). Se envió la contraseña al correo.",
                    "OK", MessageBoxButton.OK, MessageBoxImage.Information);

                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo crear el usuario: {ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        private static string GenerarPassword(int length)
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz0123456789";
            var rnd = new Random();
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
                sb.Append(chars[rnd.Next(chars.Length)]);
            return sb.ToString();
        }

        // Configura con tu servidor SMTP
        private static async Task EnviarCorreoAsync(string to, string subject, string body)
        {
            const string smtpHost = "smtp.gmail.com";  // <- CAMBIAR
            const int smtpPort = 587;                     // <- CAMBIAR si aplica
            const bool enableSsl = true;
            const string smtpUser = "extremotourssoporte@gmail.com"; // <- CAMBIAR
            const string smtpPass = "odrjhvsgupyujwog";              // <- CAMBIAR

            using var client = new SmtpClient(smtpHost, smtpPort)
            {
                EnableSsl = enableSsl,
                Credentials = new NetworkCredential(smtpUser, smtpPass),
                DeliveryMethod = SmtpDeliveryMethod.Network
            };

            using var msg = new MailMessage(from: smtpUser, to: to, subject: subject, body: body)
            {
                IsBodyHtml = false
            };

            await client.SendMailAsync(msg);
        }
    }
}
