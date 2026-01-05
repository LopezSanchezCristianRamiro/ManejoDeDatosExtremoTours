using System;
using System.Threading.Tasks;
using System.Windows;

namespace AplicacionFormularioExtremoTours
{
    public partial class SplashWindow : Window
    {
        public SplashWindow()
        {
            InitializeComponent();
            Loaded += SplashWindow_Loaded;
        }

        private async void SplashWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // Conectar a Supabase mientras se muestra el splash
                await App.SupabaseService.InitializeAsync(App.SUPABASE_URL, App.SUPABASE_ANON);

                // Pequeña pausa estética opcional
                await Task.Delay(400);

                // Ir al login
                var login = new LoginWindow();
                login.Show();
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al inicializar Supabase:\n" + ex.Message, "Extremo Tours",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Application.Current.Shutdown();
            }
        }
    }
}
