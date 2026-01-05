using System.Windows;
using System.Windows.Input;

namespace AplicacionFormularioExtremoTours
{
    public partial class PasswordDialog : Window
    {
        /// <summary>Contraseña ingresada.</summary>
        public string Password => _showing ? TxtVisible.Text : PwdHidden.Password;

        private bool _showing = false;

        /// <summary>Constructor por defecto.</summary>
        public PasswordDialog()
        {
            InitializeComponent();
            Loaded += (_, __) => PwdHidden.Focus();
        }

        /// <summary>Constructor que admite un mensaje personalizado.</summary>
        public PasswordDialog(string prompt) : this()
        {
            if (!string.IsNullOrWhiteSpace(prompt))
                lblPrompt.Text = prompt;
        }

        private void BtnEye_Click(object sender, RoutedEventArgs e)
        {
            if (_showing)
            {
                // Ocultar
                PwdHidden.Password = TxtVisible.Text;
                TxtVisible.Visibility = Visibility.Collapsed;
                PwdHidden.Visibility = Visibility.Visible;
                PwdHidden.Focus();
            }
            else
            {
                // Mostrar
                TxtVisible.Text = PwdHidden.Password;
                PwdHidden.Visibility = Visibility.Collapsed;
                TxtVisible.Visibility = Visibility.Visible;
                TxtVisible.Focus();
                TxtVisible.CaretIndex = TxtVisible.Text.Length;
            }
            _showing = !_showing;
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        // ENTER = aceptar, ESC = cancelar
        private void Input_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnOk_Click(sender, e);
            else if (e.Key == Key.Escape) BtnCancel_Click(sender, e);
        }
    }
}
