using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using AplicacionFormularioExtremoToursBackend.Abstractions;
using AplicacionFormularioExtremoToursBackend.Services;
using Supabase;

namespace AplicacionFormularioExtremoTours
{
    public partial class App : Application
    {
        // Servicio compartido para toda la app (se asigna en OnStartup)
        public static ISupabaseService SupabaseService { get; private set; } = null!;

        // Usuario actual (se rellenan al hacer login)
        public static long CurrentUserId { get; private set; } = 0;
        public static string CurrentUserName { get; private set; } = string.Empty;

        // ⚠️ Credenciales Supabase (evita hardcodearlas en producción)
        public const string SUPABASE_URL = "https://pxvgscvilpcnmvipqbce.supabase.co";
        public const string SUPABASE_ANON = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6InB4dmdzY3ZpbHBjbm12aXBxYmNlIiwicm9sZSI6ImFub24iLCJpYXQiOjE3NjAzOTI0NDQsImV4cCI6MjA3NTk2ODQ0NH0.Qb_N6GcGADwpJvRfcZpGWoAil-NWbBMEkT2wwFZ6Gj8";

        // Carpeta de Google Drive (opcional). Si queda "", sube a "Mi unidad".
        private const string DRIVE_FOLDER_ID = "";

        private static string GetClientSecretPath() =>
            Path.Combine(AppContext.BaseDirectory, "client_secret.json");

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnMainWindowClose;

            try
            {
                // 1) Cliente Supabase
                var sbClient = new Client(
                    SUPABASE_URL,
                    SUPABASE_ANON,
                    new SupabaseOptions { AutoConnectRealtime = false });

                // 2) Ruta portable del client_secret.json (junto al .exe)
                var oauthPath = GetClientSecretPath();
                if (!File.Exists(oauthPath))
                    throw new FileNotFoundException(
                        "No se encontró 'client_secret.json' junto al ejecutable. " +
                        "Agrega el archivo al proyecto con Build Action=Content y Copy to Output Directory=Copy always.",
                        oauthPath);

                // 3) Instanciar servicio con OAuth + carpeta de Drive (opcional)
                SupabaseService = new SupabaseService(sbClient, oauthPath, DRIVE_FOLDER_ID);

                // 4) Inicializar Supabase (si tu servicio lo requiere)
                await SupabaseService.InitializeAsync(SUPABASE_URL, SUPABASE_ANON);

                // 5) Asegurar tema base: Dark (sin usar ITheme/Theme.Dark)
                EnsureBaseTheme(isDark: true);

                // Tamaño de fuente global por defecto
                if (!Resources.Contains("AppFontSize")) Resources["AppFontSize"] = 14d;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo inicializar los servicios.\n\n" + ex.Message,
                    "Error de inicio",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown(-1);
                return;
            }

            // 6) Abrir Login
            var login = new LoginWindow();
            MainWindow = login;
            login.Show();
        }

        /// <summary>
        /// Helper para setear el usuario actual desde el flujo de login.
        /// </summary>
        public static void SetCurrentUser(long userId, string userName)
        {
            CurrentUserId = userId;
            CurrentUserName = userName ?? string.Empty;
        }

        // =================== Helpers de tema y fuentes (compatibles con todas las versiones) ===================

        private static readonly Uri MdLight = new("pack://application:,,,/MaterialDesignThemes.Wpf;component/Themes/MaterialDesignTheme.Light.xaml", UriKind.Absolute);
        private static readonly Uri MdDark = new("pack://application:,,,/MaterialDesignThemes.Wpf;component/Themes/MaterialDesignTheme.Dark.xaml", UriKind.Absolute);

        /// <summary>
        /// Reemplaza el diccionario Light/Dark de Material Design en MergedDictionaries.
        /// </summary>
        public static void EnsureBaseTheme(bool isDark)
        {
            var app = Current;
            if (app == null) return;

            var dictionaries = app.Resources.MergedDictionaries;
            // Buscar el diccionario actual (Light o Dark)
            var currentBase = dictionaries.FirstOrDefault(d =>
                d.Source != null &&
                (d.Source.OriginalString.EndsWith("MaterialDesignTheme.Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                 d.Source.OriginalString.EndsWith("MaterialDesignTheme.Dark.xaml", StringComparison.OrdinalIgnoreCase)));

            var desired = new ResourceDictionary { Source = isDark ? MdDark : MdLight };

            if (currentBase != null)
            {
                var index = dictionaries.IndexOf(currentBase);
                if (index >= 0) dictionaries[index] = desired;
            }
            else
            {
                // Insertar al inicio para que sea base
                dictionaries.Insert(0, desired);
            }
        }

        /// <summary>
        /// Cambia entre tema claro/oscuro en tiempo de ejecución.
        /// </summary>
        public static void SetDarkTheme(bool isDark) => EnsureBaseTheme(isDark);

        /// <summary>
        /// Actualiza el tamaño de fuente global (ligado a AppFontSize).
        /// </summary>
        public static void SetGlobalFontSize(double size)
        {
            Current.Resources["AppFontSize"] = size;
        }

        /// <summary>
        /// Cambia el color primario de tu UI (afecta tus brushes y botones personalizados).
        /// Nota: El acento interno de Material puede requerir ThemeManager en versiones antiguas; aquí mantenemos compatibilidad
        /// actualizando tu brush 'ClAccent' que usas en estilos propios.
        /// </summary>
        public static void SetPrimaryColor(string hexColor)
        {
            if (ColorConverter.ConvertFromString(hexColor) is Color c)
            {
                if (Current.Resources["ClAccent"] is SolidColorBrush b) b.Color = c;
                else Current.Resources["ClAccent"] = new SolidColorBrush(c);
            }
        }

        /// <summary>
        /// Cambia un "accent" secundario que uses (ej. ClTextSoft).
        /// </summary>
        public static void SetSecondaryColor(string hexColor)
        {
            if (ColorConverter.ConvertFromString(hexColor) is Color c)
            {
                if (Current.Resources["ClTextSoft"] is SolidColorBrush b) b.Color = c;
                else Current.Resources["ClTextSoft"] = new SolidColorBrush(c);
            }
        }
    }
}
