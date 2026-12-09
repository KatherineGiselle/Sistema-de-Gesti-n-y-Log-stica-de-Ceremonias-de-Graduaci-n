using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public enum EstadoPaso { Pendiente, EnCurso, Correcto, Aviso, Error }

    public sealed class PasoVerificacion
    {
        public string Clave { get; init; } = "";
        public string Titulo { get; init; } = "";
        public EstadoPaso Estado { get; set; } = EstadoPaso.Pendiente;
        public string Detalle { get; set; } = "";
    }

    public sealed class ResultadoInicio
    {
        public bool Exito { get; set; }
        public string? CadenaConexion { get; set; }
        public MotorBaseDatosLocal? Motor { get; set; }
        public string? Error { get; set; }
        public List<PasoVerificacion> Pasos { get; set; } = new();
    }

    public sealed class VerificacionInicio
    {
        public const string ArchivoManifiesto = "integridad.json";

        public static readonly string[] ArchivosRequeridos =
        {
            "Frontend/index.html", "Frontend/api.js", "Frontend/core.js", "Frontend/app.js", "Frontend/ui-auth.js"
        };

        public static readonly string[] LibreriasRequeridas =
        {
            "Npgsql", "QRCoder", "System.Security.Cryptography.ProtectedData", "Microsoft.Web.WebView2.Core", "Microsoft.Web.WebView2.Wpf"
        };

        private readonly string _carpetaPrograma;
        private readonly string _carpetaUsuario;
        private readonly IAlmacenSecretos _secretos;
        private readonly Func<string> _versionWebView2;
        private readonly string[] _librerias;

        public event Action<PasoVerificacion>? Cambio;

        public VerificacionInicio(Func<string> versionWebView2, string? carpetaPrograma = null, string? carpetaUsuario = null,
                                  IAlmacenSecretos? secretos = null, string[]? librerias = null)
        {
            _versionWebView2 = versionWebView2;
            _carpetaPrograma = carpetaPrograma ?? AppContext.BaseDirectory;
            _carpetaUsuario = carpetaUsuario ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalaFornixAforo");
            _secretos = secretos ?? new AlmacenSecretosWindows();
            _librerias = librerias ?? LibreriasRequeridas;
        }

        public static List<PasoVerificacion> PasosIniciales() => new()
        {
            new() { Clave = "instancia",  Titulo = "Instancia única" },
            new() { Clave = "programa",   Titulo = "Archivos del programa" },
            new() { Clave = "componentes", Titulo = "Componentes" },
            new() { Clave = "seguridad",  Titulo = "Seguridad" },
            new() { Clave = "base",       Titulo = "Base de datos" },
        };

        public async Task<ResultadoInicio> EjecutarAsync()
        {
            var resultado = new ResultadoInicio { Pasos = PasosIniciales() };
            PasoVerificacion Paso(string clave) => resultado.Pasos.First(p => p.Clave == clave);

            void Marcar(PasoVerificacion paso, EstadoPaso estado, string detalle)
            {
                paso.Estado = estado;
                paso.Detalle = detalle;
                Cambio?.Invoke(paso);
            }

            bool Fallo(PasoVerificacion paso, string detalle)
            {
                Marcar(paso, EstadoPaso.Error, detalle);
                resultado.Error = detalle;
                return false;
            }

            Marcar(Paso("instancia"), EstadoPaso.Correcto, "No hay otra ventana del programa abierta");

            // 2. Programa
            var programa = Paso("programa");
            Marcar(programa, EstadoPaso.EnCurso, "Revisando archivos…");
            var (okPrograma, estadoPrograma, textoPrograma) = await Task.Run(RevisarPrograma);
            if (!okPrograma) { Fallo(programa, textoPrograma); return resultado; }
            Marcar(programa, estadoPrograma, textoPrograma);

            // 3. Componentes
            var componentes = Paso("componentes");
            Marcar(componentes, EstadoPaso.EnCurso, "Revisando .NET, WebView2 y librerías…");
            string webView2;
            try { webView2 = _versionWebView2(); }
            catch (Exception)
            {
                Fallo(componentes, "Falta Microsoft Edge WebView2 Runtime (lo usa la pantalla del programa). " +
                                   "Instálalo desde https://developer.microsoft.com/microsoft-edge/webview2/ y vuelve a abrir.");
                return resultado;
            }
            var faltantes = new List<string>();
            foreach (string libreria in _librerias)
            {
                try { Assembly.Load(new AssemblyName(libreria)); }
                catch (Exception) { faltantes.Add(libreria); }
            }
            if (faltantes.Count > 0)
            {
                Fallo(componentes, "Faltan librerías del programa: " + string.Join(", ", faltantes) + ". Vuelve a instalar el programa.");
                return resultado;
            }
            Marcar(componentes, EstadoPaso.Correcto, $".NET {Environment.Version.ToString(3)} · WebView2 {webView2} · {_librerias.Length} librerías");

            // 4. Seguridad
            var seguridad = Paso("seguridad");
            Marcar(seguridad, EstadoPaso.EnCurso, "Revisando almacén cifrado y permisos…");
            var (okSeguridad, avisosSeguridad, textoSeguridad) = await Task.Run(RevisarSeguridad);
            if (!okSeguridad) { Fallo(seguridad, textoSeguridad); return resultado; }
            Marcar(seguridad, avisosSeguridad ? EstadoPaso.Aviso : EstadoPaso.Correcto, textoSeguridad);

            // 5. Base de datos
            var baseDatos = Paso("base");
            Marcar(baseDatos, EstadoPaso.EnCurso, "Conectando…");
            try
            {
                string cadena;
                string modo;
                if (ConfiguracionBaseDatos.ExisteEn(_carpetaPrograma) || !MotorBaseDatosLocal.Disponible(_carpetaPrograma))
                {
                    cadena = ConfiguracionBaseDatos.Cargar(_carpetaPrograma).CadenaConexion;
                    modo = "servidor de conexion.json";
                }
                else
                {
                    var motor = new MotorBaseDatosLocal(_carpetaPrograma, _carpetaUsuario, _secretos);
                    resultado.Motor = motor;
                    var avance = new Progress<string>(m => Marcar(baseDatos, EstadoPaso.EnCurso, m));
                    cadena = await motor.IniciarAsync(avance);
                    modo = $"integrada · solo esta computadora (127.0.0.1:{motor.Puerto})";
                }

                await RevisarTablasAsync(cadena);
                resultado.CadenaConexion = cadena;
                Marcar(baseDatos, EstadoPaso.Correcto, "Lista · " + modo);
            }
            catch (Exception ex)
            {
                Fallo(baseDatos, DescribirErrorBase(ex));
                return resultado;
            }

            resultado.Exito = true;
            return resultado;
        }
        private (bool ok, EstadoPaso estado, string texto) RevisarPrograma()
        {
            var faltan = ArchivosRequeridos.Where(f => !File.Exists(Ruta(f))).ToList();
            if (faltan.Count > 0)
                return (false, EstadoPaso.Error, "Faltan archivos del programa: " + string.Join(", ", faltan) + ". Vuelve a instalar el programa.");

            string manifiesto = Path.Combine(_carpetaPrograma, ArchivoManifiesto);
            if (!File.Exists(manifiesto))
                return (true, EstadoPaso.Aviso, "Completos · sin manifiesto de integridad (versión de desarrollo)");

            Dictionary<string, string>? esperados;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifiesto));
                esperados = doc.RootElement.GetProperty("archivos").EnumerateObject()
                               .ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
            }
            catch (Exception)
            {
                return (false, EstadoPaso.Error, "El manifiesto de integridad está dañado. Vuelve a instalar el programa.");
            }

            var alterados = new List<string>();
            foreach (var (archivo, hash) in esperados)
            {
                string ruta = Ruta(archivo);
                if (!File.Exists(ruta)) { alterados.Add(archivo + " (no está)"); continue; }
                using var flujo = File.OpenRead(ruta);
                string real = Convert.ToHexString(SHA256.HashData(flujo));
                if (!string.Equals(real, hash, StringComparison.OrdinalIgnoreCase)) alterados.Add(archivo);
            }
            if (alterados.Count > 0)
                return (false, EstadoPaso.Error,
                    $"{alterados.Count} archivo(s) dañados o modificados después de instalar ({string.Join(", ", alterados.Take(3))}" +
                    (alterados.Count > 3 ? ", …" : "") + "). Por seguridad no se abre: vuelve a instalar el programa.");

            return (true, EstadoPaso.Correcto, $"Integridad verificada · {esperados.Count} archivos (SHA-256)");
        }

        private string Ruta(string relativa) =>
            Path.Combine(_carpetaPrograma, relativa.Replace('/', Path.DirectorySeparatorChar));

        private (bool ok, bool avisos, string texto) RevisarSeguridad()
        {
            var partes = new List<string>();
            bool avisos = false;

            try
            {
                Directory.CreateDirectory(_carpetaUsuario);
                string prueba = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
                _secretos.Guardar("prueba_inicio", prueba);
                bool igual = _secretos.Leer("prueba_inicio") == prueba;
                _secretos.Guardar("prueba_inicio", null);
                if (!igual) throw new InvalidOperationException();
                partes.Add("almacén cifrado OK");
            }
            catch (Exception)
            {
                return (false, false, "El almacén cifrado de Windows (DPAPI) no funciona en esta cuenta; sin él no se pueden proteger las contraseñas.");
            }

            bool administrador = EsAdministrador();
            if (administrador) { avisos = true; partes.Add("se está ejecutando como administrador (no hace falta)"); }
            else partes.Add("sin permisos de administrador");

            if (File.Exists(Path.Combine(_carpetaPrograma, ArchivoManifiesto)) && !administrador)
            {
                if (SePuedeEscribir(_carpetaPrograma)) { avisos = true; partes.Add("la carpeta del programa NO está protegida"); }
                else partes.Add("carpeta del programa protegida");
            }

            if (!PuertoLibre(5443)) { avisos = true; partes.Add("el puerto 5443 (celulares) está ocupado"); }

            return (true, avisos, char.ToUpper(partes[0][0]) + string.Join(" · ", partes)[1..]);
        }

        private static bool EsAdministrador()
        {
            if (!OperatingSystem.IsWindows()) return false;
            try
            {
                using var identidad = System.Security.Principal.WindowsIdentity.GetCurrent();
                return new System.Security.Principal.WindowsPrincipal(identidad)
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        private static bool SePuedeEscribir(string carpeta)
        {
            try
            {
                string prueba = Path.Combine(carpeta, ".prueba_" + Guid.NewGuid().ToString("N"));
                using (File.Create(prueba, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch { return false; }
        }

        private static bool PuertoLibre(int puerto)
        {
            try
            {
                var prueba = new TcpListener(IPAddress.Any, puerto);
                prueba.Start();
                prueba.Stop();
                return true;
            }
            catch (SocketException) { return false; }
        }

        private static async Task RevisarTablasAsync(string cadena)
        {
            await using var conexion = new NpgsqlConnection(cadena);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT (to_regclass('public.usuario') IS NOT NULL)
                   AND (to_regclass('public.configuracion_correo') IS NOT NULL)
                   AND (SELECT count(*) FROM catalogo_butacas) > 0;", conexion);
            if (await cmd.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException(
                    "La base de datos está incompleta o desactualizada: faltan tablas o el plano del teatro. " +
                    "Corre los scripts de BaseDeDatos/Migraciones (00 al 10) en pgAdmin.");
        }

        private static string DescribirErrorBase(Exception ex)
        {
            for (Exception? e = ex; e != null; e = e.InnerException)
            {
                if (e is PostgresException pg)
                    return pg.SqlState switch
                    {
                        "28P01" => "PostgreSQL rechazó la contraseña. Revisa \"Contrasena\" en conexion.json.",
                        "3D000" => "No existe la base de datos indicada en conexion.json (se llama Teatro_calafornix).",
                        "42P01" => "La base de datos está incompleta: corre los scripts de BaseDeDatos/Migraciones (00 al 10).",
                        _ => "PostgreSQL respondió con un error: " + pg.MessageText
                    };
                if (e is SocketException || e is TimeoutException)
                    return "No se pudo conectar con PostgreSQL. Revisa que el servicio esté iniciado (Servicios de Windows → postgresql-x64-18).";
            }
            return ex.Message;
        }
    }
}