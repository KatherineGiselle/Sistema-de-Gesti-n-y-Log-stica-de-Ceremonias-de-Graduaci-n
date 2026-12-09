// =====================================================================
// SISTEMA DE GESTIÓN DE ASIENTOS - TEATRO CALA-FORNIX (ITT)
// Arranque: una sola instancia → pantalla de inicio (revisiones) → ventana principal
// =====================================================================
using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace TeatroCalaFornix.Escritorio
{
    public partial class App : Application
    {
        private static Mutex? _unicaInstancia;

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr ventana);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr ventana, int modo);
        private const int Restaurar = 9;   

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _unicaInstancia = new Mutex(true, @"Local\CalaFornixAforo-Aplicacion", out bool soyLaPrimera);
            if (!soyLaPrimera)
            {
                TraerAlFrenteLaOtraVentana();
                Shutdown();
                return;
            }

            SplashWindow? inicio = null;
            try
            {
                inicio = new SplashWindow();
                inicio.Show();
                var resultado = await inicio.VerificarAsync();
                if (resultado?.CadenaConexion == null) { CerrarSinError(inicio); Shutdown(); return; }

                var ventana = new MainWindow(resultado.CadenaConexion, resultado.Motor);
                MainWindow = ventana;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                ventana.Show();
                CerrarSinError(inicio);
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo iniciar el programa.\n\n" + ex.Message, "Teatro Cala-Fórnix",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                if (inicio != null) CerrarSinError(inicio);
                Shutdown();
            }
        }

        private static void CerrarSinError(Window ventana)
        {
            try { ventana.Close(); } catch (InvalidOperationException) { /* ya estaba cerrada */ }
        }

        private static void TraerAlFrenteLaOtraVentana()
        {
            try
            {
                using var actual = Process.GetCurrentProcess();
                var otra = Process.GetProcessesByName(actual.ProcessName)
                                  .FirstOrDefault(p => p.Id != actual.Id && p.MainWindowHandle != IntPtr.Zero);
                if (otra == null) return;
                ShowWindowAsync(otra.MainWindowHandle, Restaurar);
                SetForegroundWindow(otra.MainWindowHandle);
            }
            catch { /* si no se puede, simplemente no se abre otra */ }
        }
    }
}