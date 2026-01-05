using System;
using System.Windows;
using System.Windows.Controls;
using AplicacionFormularioExtremoTours.Models;
using AplicacionFormularioExtremoToursBackend.Abstractions;

namespace AplicacionFormularioExtremoTours
{
    public partial class UsuarioFormWindow : Window
    {
        private readonly ISupabaseService _sb = App.SupabaseService!;
        private readonly UserPersonaVM _row;

        public UsuarioFormWindow(UserPersonaVM row)
        {
            InitializeComponent();
            _row = row;

            // Persona
            TxtNombres.Text = _row.Nombres ?? "";
            TxtPrimerApellido.Text = _row.PrimerApellido ?? "";
            TxtSegundoApellido.Text = _row.SegundoApellido ?? "";
            TxtCi.Text = _row.Ci ?? "";

            // Usuario
            TxtNombreUsuario.Text = _row.NombreUsuario ?? "";
            TxtCorreo.Text = _row.CorreoElectronico ?? "";

            // Seleccionar rol correcto cuando el ComboBox ya está cargado
            CmbRol.Loaded += (_, __) =>
            {
                CmbRol.SelectedValue = MapDbRolToUi(_row.Rol); // "Administrador" | "Trabajador"
            };
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private async void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // --- Persona ---
                _row.Nombres = TxtNombres.Text.Trim();
                _row.PrimerApellido = TxtPrimerApellido.Text.Trim();
                _row.SegundoApellido = TxtSegundoApellido.Text.Trim();
                _row.Ci = TxtCi.Text.Trim();

                // --- Usuario (sin tocar Estado ni Contraseña) ---
                _row.NombreUsuario = TxtNombreUsuario.Text.Trim();
                _row.CorreoElectronico = TxtCorreo.Text.Trim();

                // Valor EXACTO permitido por el CHECK (tomado del Tag gracias a SelectedValuePath)
                var rolUi =
                    CmbRol.SelectedValue?.ToString()
                    ?? (CmbRol.SelectedItem as ComboBoxItem)?.Content?.ToString()
                    ?? "Trabajador";
                _row.Rol = MapDbRolToUi(rolUi); // "Administrador" | "Trabajador"

                var ok = await _sb.ActualizarUsuarioYPersonaAsync(_row);
                if (ok)
                {
                    DialogResult = true;
                    Close();
                }
                else
                {
                    MessageBox.Show("No se pudo guardar (0 filas afectadas).",
                                    "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al guardar:\n{ex.Message}", "Aviso",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Normaliza cualquier variante ("admin", "ADMIN", etc.) al valor exacto que guarda la BD
        private static string MapDbRolToUi(string? rol)
        {
            var r = (rol ?? "").Trim().ToLowerInvariant();
            return r.StartsWith("admin") ? "Administrador" : "Trabajador";
        }
    }
}
