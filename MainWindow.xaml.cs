using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using TeatroCalaFornix.Escritorio.Infraestructura;

namespace TeatroCalaFornix.Escritorio
{
    public partial class MainWindow : Window
    {
        private const string HostVirtual = "app.calafornix";
        private const string PaginaInicial = "index.html";

        private readonly string _cadenaConexion;
        private readonly MotorBaseDatosLocal? _motor;

        public MainWindow(string cadenaConexion, MotorBaseDatosLocal? motor)
        {
            _cadenaConexion = cadenaConexion;
            _motor = motor;
            InitializeComponent();

            var logo = SplashWindow.Logotipo();
            if (logo != null) Icon = logo;

            Loaded += async (remitente, argumentos) => await InicializarNavegadorAsync();
            Closed += (remitente, argumentos) => _motor?.Detener();
        }

        private async Task InicializarNavegadorAsync()
        {
            try
            {
                string carpetaDatosNavegador = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CalaFornixAforo", "webview2");

                var entorno = await CoreWebView2Environment.CreateAsync(null, carpetaDatosNavegador);
                await Navegador.EnsureCoreWebView2Async(entorno);
#if !DEBUG
                // Versión instalada (Release): sin herramientas de desarrollador (F12, "Inspeccionar").
                // En VS Code (Debug) siguen activas para poder depurar.
                Navegador.CoreWebView2.Settings.AreDevToolsEnabled = false;
#endif

                string carpetaFrontend = Path.Combine(AppContext.BaseDirectory, "Frontend");
                Navegador.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    HostVirtual, carpetaFrontend, CoreWebView2HostResourceAccessKind.Allow);

                PuenteApi.Conectar(Navegador.CoreWebView2, _cadenaConexion);
                Navegador.CoreWebView2.Navigate($"https://{HostVirtual}/{PaginaInicial}");
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo iniciar el navegador integrado (WebView2).\n\n" + ex.Message,
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}