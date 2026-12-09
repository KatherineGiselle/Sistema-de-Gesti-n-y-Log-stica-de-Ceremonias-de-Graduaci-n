using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using TeatroCalaFornix.Escritorio.Infraestructura;

namespace TeatroCalaFornix.Escritorio
{
    public sealed class SplashWindow : Window
    {
        private static readonly string[] Logotipos = { "TecNM_logo.png", "TecNM_logo.jpeg", "TecNM_logo.jpg", "icon.png" };
        private static readonly TimeSpan TiempoMinimo = TimeSpan.FromMilliseconds(1600);

        private static readonly Brush Fondo = Pincel("#1B2A4A");
        private static readonly Brush FondoFila = Pincel("#22345A");
        private static readonly Brush Dorado = Pincel("#D4A73A");
        private static readonly Brush Tenue = Pincel("#AEB8CF");
        private static readonly Brush Verde = Pincel("#4CC38A");
        private static readonly Brush Ambar = Pincel("#F2C14E");
        private static readonly Brush Rojo = Pincel("#FF7A7A");

        private readonly Dictionary<string, (TextBlock icono, TextBlock detalle)> _filas = new();
        private readonly ProgressBar _barra;
        private readonly TextBlock _estado;
        private readonly StackPanel _botones;
        private TaskCompletionSource<bool>? _decision;
        private bool _cerradaPorUsuario;
        private bool _terminada;

        public SplashWindow()
        {
            Title = "Teatro Cala-Fórnix";
            Width = 580;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI");

            ImageSource? logo = Logotipo();
            if (logo != null) Icon = logo;

            var pila = new StackPanel();

            var encabezado = new DockPanel { Margin = new Thickness(0, 0, 0, 22), LastChildFill = true };
            if (logo != null)
            {
                var marco = new Border
                {
                    Background = Brushes.White, CornerRadius = new CornerRadius(12), Padding = new Thickness(6),
                    Margin = new Thickness(0, 0, 18, 0), Width = 76, Height = 76,
                    Child = new Image { Source = logo, Stretch = Stretch.Uniform }
                };
                DockPanel.SetDock(marco, Dock.Left);
                encabezado.Children.Add(marco);
            }
            var titulos = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titulos.Children.Add(new TextBlock
            {
                Text = "Sistema de Gestión de Ceremonias de Graduación", Foreground = Brushes.White,
                FontSize = 19, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            titulos.Children.Add(new TextBlock
            {
                Text = "Teatro Cala-Fórnix · Instituto Tecnológico de Tijuana", Foreground = Tenue,
                FontSize = 13, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap
            });
            encabezado.Children.Add(titulos);
            pila.Children.Add(encabezado);

            foreach (PasoVerificacion paso in VerificacionInicio.PasosIniciales())
            {
                var fila = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var icono = new TextBlock
                {
                    Text = "•", Foreground = Tenue, FontSize = 16, FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 1, 0, 0)
                };
                var textos = new StackPanel();
                textos.Children.Add(new TextBlock { Text = paso.Titulo, Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold });
                var detalle = new TextBlock { Text = "En espera", Foreground = Tenue, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
                textos.Children.Add(detalle);
                Grid.SetColumn(textos, 1);
                fila.Children.Add(icono);
                fila.Children.Add(textos);
                pila.Children.Add(new Border { Background = FondoFila, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 7, 10, 7), Margin = new Thickness(0, 0, 0, 6), Child = fila });
                _filas[paso.Clave] = (icono, detalle);
            }

            _barra = new ProgressBar
            {
                IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 14, 0, 10),
                Foreground = Dorado, Background = FondoFila, BorderThickness = new Thickness(0)
            };
            pila.Children.Add(_barra);

            _estado = new TextBlock { Text = "Revisando el programa…", Foreground = Tenue, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            pila.Children.Add(_estado);

            _botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed };
            var reintentar = Boton("Reintentar", Dorado, Brushes.Black);
            reintentar.Click += (s, e) => _decision?.TrySetResult(true);
            var cerrar = Boton("Cerrar", FondoFila, Brushes.White);
            cerrar.Click += (s, e) => _decision?.TrySetResult(false);
            _botones.Children.Add(cerrar);
            _botones.Children.Add(reintentar);
            pila.Children.Add(_botones);

            string version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";
            pila.Children.Add(new TextBlock { Text = "Versión " + version, Foreground = Tenue, FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 12, 0, 0) });

            Content = new Border
            {
                Background = Fondo, CornerRadius = new CornerRadius(16), Padding = new Thickness(30, 26, 30, 18),
                BorderBrush = Dorado, BorderThickness = new Thickness(0, 0, 0, 4), Child = pila
            };

            MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch (InvalidOperationException) { } };
            Closed += (s, e) => { if (!_terminada) { _cerradaPorUsuario = true; _decision?.TrySetResult(false); } };
        }

        public async Task<ResultadoInicio?> VerificarAsync()
        {
            DateTime inicio = DateTime.UtcNow;
            while (true)
            {
                Reiniciar();
                var verificacion = new VerificacionInicio(VersionWebView2);
                verificacion.Cambio += paso => Dispatcher.Invoke(() => Pintar(paso));

                ResultadoInicio resultado;
                try { resultado = await verificacion.EjecutarAsync(); }
                catch (Exception ex) { resultado = new ResultadoInicio { Error = "Error inesperado: " + ex.Message }; }

                if (_cerradaPorUsuario) { resultado.Motor?.Detener(); return null; }

                if (resultado.Exito)
                {
                    _barra.IsIndeterminate = false;
                    _barra.Value = 100;
                    _estado.Text = "Todo listo. Abriendo el inicio de sesión…";
                    TimeSpan transcurrido = DateTime.UtcNow - inicio;
                    if (transcurrido < TiempoMinimo) await Task.Delay(TiempoMinimo - transcurrido);
                    _terminada = true;
                    return resultado;
                }

                resultado.Motor?.Detener();
                _barra.Visibility = Visibility.Collapsed;
                _estado.Foreground = Rojo;
                _estado.Text = "No se puede abrir el programa. " + (resultado.Error ?? "");
                _botones.Visibility = Visibility.Visible;
                _decision = new TaskCompletionSource<bool>();
                bool reintentar = await _decision.Task;
                if (!reintentar) { _terminada = true; return null; }
            }
        }

        public static ImageSource? Logotipo()
        {
            foreach (string nombre in Logotipos)
            {
                string ruta = Path.Combine(AppContext.BaseDirectory, "Frontend", "assets", nombre);
                if (!File.Exists(ruta)) continue;
                try
                {
                    var imagen = new BitmapImage();
                    imagen.BeginInit();
                    imagen.UriSource = new Uri(ruta);
                    imagen.CacheOption = BitmapCacheOption.OnLoad;
                    imagen.EndInit();
                    imagen.Freeze();
                    return imagen;
                }
                catch { /* imagen dañada: se prueba la siguiente */ }
            }
            return null;
        }

        private static string VersionWebView2() => CoreWebView2Environment.GetAvailableBrowserVersionString();

        private void Reiniciar()
        {
            foreach (var (icono, detalle) in _filas.Values)
            {
                icono.Text = "•"; icono.Foreground = Tenue;
                detalle.Text = "En espera"; detalle.Foreground = Tenue;
            }
            _botones.Visibility = Visibility.Collapsed;
            _barra.Visibility = Visibility.Visible;
            _barra.IsIndeterminate = true;
            _estado.Foreground = Tenue;
            _estado.Text = "Revisando el programa…";
        }

        private void Pintar(PasoVerificacion paso)
        {
            if (!_filas.TryGetValue(paso.Clave, out var fila)) return;
            (string simbolo, Brush color) = paso.Estado switch
            {
                EstadoPaso.Correcto => ("✓", Verde),
                EstadoPaso.Aviso => ("!", Ambar),
                EstadoPaso.Error => ("✕", Rojo),
                EstadoPaso.EnCurso => ("…", Dorado),
                _ => ("•", Tenue)
            };
            fila.icono.Text = simbolo;
            fila.icono.Foreground = color;
            fila.detalle.Text = paso.Detalle;
            fila.detalle.Foreground = paso.Estado == EstadoPaso.Error ? Rojo : Tenue;
            if (paso.Estado == EstadoPaso.EnCurso) _estado.Text = paso.Titulo + ": " + paso.Detalle;
        }

        private static Button Boton(string texto, Brush fondo, Brush letra) => new()
        {
            Content = texto, Background = fondo, Foreground = letra, BorderThickness = new Thickness(0),
            Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(10, 0, 0, 0), FontSize = 13,
            FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
        };

        private static Brush Pincel(string hex)
        {
            var pincel = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex));
            pincel.Freeze();
            return pincel;
        }
    }
}