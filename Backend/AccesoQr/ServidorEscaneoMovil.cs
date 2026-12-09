using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public interface IValidadorMovil
    {
        Task<ResultadoAcceso> ValidarAsync(int idEvento, string? token, string tipoEstacion, string nombreEstacion);
        Task<string?> NombreEventoAsync(int idEvento);
    }

    public class ValidadorMovilBd : IValidadorMovil
    {
        private readonly AccesoQrService _qr;
        public ValidadorMovilBd(AccesoQrService qr) { _qr = qr; }
        public Task<ResultadoAcceso> ValidarAsync(int idEvento, string? token, string tipoEstacion, string nombreEstacion)
            => _qr.ValidarDesdeCelularAsync(idEvento, token, tipoEstacion, nombreEstacion);
        public Task<string?> NombreEventoAsync(int idEvento) => _qr.NombreEventoAsync(idEvento);
    }


    public class EstacionMovil
    {
        public string Tipo { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Url { get; set; } = "";
    }

    public class DispositivoMovil
    {
        public string Id { get; set; } = "";
        public string Estacion { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string Dispositivo { get; set; } = "";
        public string ConectadoDesde { get; set; } = "";
        public string UltimoUso { get; set; } = "";
        public int Escaneos { get; set; }
        public int Aceptados { get; set; }
    }

    public class EstadoServidorMovil
    {
        public bool Activo { get; set; }
        public int Puerto { get; set; }
        public string? EventoId { get; set; }
        public string? Evento { get; set; }
        public List<string> Direcciones { get; set; } = new();
        public string? Huella { get; set; }
        public List<EstacionMovil> Estaciones { get; set; } = new();
        public List<DispositivoMovil> Dispositivos { get; set; } = new();
        public string? Error { get; set; }
    }

    public class SolicitudIniciarMovil
    {
        public string? EventoId { get; set; }
        public int? Puerto { get; set; }
    }


    public sealed class ServidorEscaneoMovil : IAsyncDisposable
    {
        public const int PuertoPorOmision = 5443;
        private static readonly string[] TiposEstacion = { "alumno", "invitado", "prioritario" };

        private readonly IValidadorMovil _validador;
        private readonly string _carpetaPagina;     
        private readonly string _rutaJsQr;          
        private readonly Func<DateTime> _ahora;

        private WebApplication? _app;
        private int _puerto;
        private int _idEvento;
        private string? _nombreEvento;
        private string? _huella;
        private List<string> _direcciones = new();
        private readonly object _candado = new();

        private sealed class Estacion { public string Tipo = ""; public string Codigo = ""; public int Contador; }
        private sealed class Sesion
        {
            public string Id = ""; public string Token = ""; public string Tipo = ""; public string Nombre = "";
            public string Dispositivo = ""; public DateTime Creada; public DateTime UltimoUso; public DateTime Expira;
            public int Escaneos; public int Aceptados;
        }

        private readonly Dictionary<string, Estacion> _estacionesPorTipo = new();
        private readonly ConcurrentDictionary<string, Sesion> _sesiones = new();
        private readonly ConcurrentDictionary<string, (int intentos, DateTime desde)> _intentosPorIp = new();

        public ServidorEscaneoMovil(IValidadorMovil validador, string carpetaFrontend, Func<DateTime>? reloj = null)
        {
            _validador = validador;
            _carpetaPagina = Path.Combine(carpetaFrontend, "movil");
            _rutaJsQr = Path.Combine(carpetaFrontend, "vendor", "jsQR.js");
            _ahora = reloj ?? (() => DateTime.Now);
        }

        public bool Activo => _app != null;

        public async Task<EstadoServidorMovil> IniciarAsync(int idEvento, int puerto = PuertoPorOmision)
        {
            string nombreEvento = await _validador.NombreEventoAsync(idEvento) ?? throw new ErrorApi("La ceremonia no existe.");
            if (!File.Exists(Path.Combine(_carpetaPagina, "escaner.html")))
                throw new ErrorApi($"Falta la página de escaneo: {Path.Combine(_carpetaPagina, "escaner.html")}. Copia la carpeta Frontend/movil.");

            if (_app != null && puerto != _puerto) await DetenerAsync();

            lock (_candado)
            {
                if (_idEvento != idEvento)
                {
                    _sesiones.Clear();                 
                    _estacionesPorTipo.Clear();
                }
                _idEvento = idEvento;
                _nombreEvento = nombreEvento;
                foreach (string tipo in TiposEstacion)
                    if (!_estacionesPorTipo.ContainsKey(tipo))
                        _estacionesPorTipo[tipo] = new Estacion { Tipo = tipo, Codigo = Aleatorio(9) };
            }

            if (_app == null)
            {
                _puerto = puerto;
                _direcciones = DireccionesLocales();
                X509Certificate2 certificado = CrearCertificado(_direcciones);
                _huella = Convert.ToHexString(SHA256.HashData(certificado.RawData)).Substring(0, 16);

                var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _carpetaPagina, Args = Array.Empty<string>() });
                builder.Logging.ClearProviders();
                builder.WebHost.ConfigureKestrel(k =>
                {
                    k.Limits.MaxRequestBodySize = 8 * 1024;
                    k.AddServerHeader = false;
                    k.ListenAnyIP(puerto, l => l.UseHttps(certificado));
                });
                var app = builder.Build();
                ConfigurarRutas(app);
                try
                {
                    await app.StartAsync();
                }
                catch (IOException ex)
                {
                    await app.DisposeAsync();
                    throw new ErrorApi($"No se pudo abrir el puerto {puerto} (¿otra aplicación lo está usando?). Detalle: {ex.Message}");
                }
                _app = app;
            }
            return Estado();
        }

        public async Task DetenerAsync()
        {
            WebApplication? app;
            lock (_candado)
            {
                app = _app; _app = null;
                _sesiones.Clear(); _estacionesPorTipo.Clear(); _idEvento = 0; _nombreEvento = null;
            }
            if (app != null)
            {
                using var limite = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(3));
                try { await app.StopAsync(limite.Token); } catch { /* se cierra de todos modos */ }
                await app.DisposeAsync();
            }
        }

        public ValueTask DisposeAsync() => new(DetenerAsync());

        public bool Desconectar(string idDispositivo)
        {
            var sesion = _sesiones.Values.FirstOrDefault(s => s.Id == idDispositivo);
            return sesion != null && _sesiones.TryRemove(sesion.Token, out _);
        }

        public EstadoServidorMovil RenovarEstacion(string tipo)
        {
            lock (_candado)
            {
                if (!_estacionesPorTipo.TryGetValue(tipo, out var est)) throw new ErrorApi("Esa estación no existe.");
                est.Codigo = Aleatorio(9);
                foreach (var s in _sesiones.Values.Where(s => s.Tipo == tipo).ToList()) _sesiones.TryRemove(s.Token, out _);
            }
            return Estado();
        }

        public EstadoServidorMovil Estado()
        {
            var estado = new EstadoServidorMovil
            {
                Activo = _app != null,
                Puerto = _puerto == 0 ? PuertoPorOmision : _puerto,
                EventoId = _idEvento == 0 ? null : _idEvento.ToString(),
                Evento = _nombreEvento,
                Huella = _app != null ? _huella : null
            };
            if (_app == null) return estado;

            estado.Direcciones = _direcciones.Select(ip => $"https://{ip}:{_puerto}").ToList();
            string baseUrl = estado.Direcciones.FirstOrDefault() ?? $"https://localhost:{_puerto}";
            lock (_candado)
            {
                foreach (string tipo in TiposEstacion)
                    if (_estacionesPorTipo.TryGetValue(tipo, out var est))
                        estado.Estaciones.Add(new EstacionMovil { Tipo = tipo, Nombre = AccesoQrService.NombreEstacionPorTipo(tipo), Url = $"{baseUrl}/v/{est.Codigo}" });
            }
            estado.Dispositivos = _sesiones.Values
                .Where(s => s.Expira > _ahora())
                .OrderBy(s => s.Creada)
                .Select(s => new DispositivoMovil
                {
                    Id = s.Id, Estacion = s.Nombre, Tipo = s.Tipo, Dispositivo = s.Dispositivo,
                    ConectadoDesde = s.Creada.ToString("HH:mm"), UltimoUso = s.UltimoUso.ToString("HH:mm:ss"),
                    Escaneos = s.Escaneos, Aceptados = s.Aceptados
                }).ToList();
            if (estado.Direcciones.Count == 0)
                estado.Error = "Esta computadora no está conectada a ninguna red. Conéctala al Wi-Fi o router del teatro.";
            return estado;
        }

        private void ConfigurarRutas(WebApplication app)
        {
            app.Use(async (ctx, siguiente) =>
            {
                var h = ctx.Response.Headers;
                h["Cache-Control"] = "no-store, max-age=0";
                h["Pragma"] = "no-cache";
                h["Referrer-Policy"] = "no-referrer";
                h["X-Content-Type-Options"] = "nosniff";
                h["X-Frame-Options"] = "DENY";
                h["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";
                h["Content-Security-Policy"] = "default-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'";
                await siguiente();
            });

            app.MapGet("/", () => Archivo("escaner.html", "text/html; charset=utf-8"));
            app.MapGet("/v/{codigo}", () => Archivo("escaner.html", "text/html; charset=utf-8"));
            app.MapGet("/escaner.js", () => Archivo("escaner.js", "text/javascript; charset=utf-8"));
            app.MapGet("/escaner.css", () => Archivo("escaner.css", "text/css; charset=utf-8"));
            app.MapGet("/jsQR.js", () => File.Exists(_rutaJsQr)
                ? Results.File(File.ReadAllBytes(_rutaJsQr), "text/javascript; charset=utf-8")
                : Results.NotFound());

            app.MapPost("/api/vincular", async (HttpContext ctx) =>
            {
                string ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "?";
                if (Bloqueado(ip)) return Error(429, "Demasiados intentos. Espera un minuto e intenta de nuevo.");

                var cuerpo = await LeerJsonAsync(ctx);
                string codigo = Texto(cuerpo, "codigo");
                string dispositivo = DescribirDispositivo(Texto(cuerpo, "dispositivo"), ctx.Request.Headers.UserAgent.ToString());

                Sesion? sesion = null;
                lock (_candado)
                {
                    var est = _estacionesPorTipo.Values.FirstOrDefault(e => CryptographicOperations.FixedTimeEquals(
                        System.Text.Encoding.UTF8.GetBytes(e.Codigo), System.Text.Encoding.UTF8.GetBytes(codigo)));
                    if (est != null)
                    {
                        est.Contador++;
                        DateTime ahora = _ahora();
                        sesion = new Sesion
                        {
                            Id = Aleatorio(6), Token = Aleatorio(32), Tipo = est.Tipo,
                            Nombre = $"{AccesoQrService.NombreEstacionPorTipo(est.Tipo)} · Celular {est.Contador}",
                            Dispositivo = dispositivo, Creada = ahora, UltimoUso = ahora,
                            Expira = ahora.Date.AddDays(1)              
                        };
                        _sesiones[sesion.Token] = sesion;
                    }
                }
                if (sesion == null)
                {
                    RegistrarFallo(ip);
                    return Error(403, "Este QR de estación ya no es válido. Pide el QR actual en la computadora de control.");
                }
                return Results.Json(new
                {
                    sesion = sesion.Token,
                    estacion = sesion.Nombre,
                    tipo = sesion.Tipo,
                    evento = _nombreEvento
                });
            });

            app.MapGet("/api/estado", (HttpContext ctx) =>
            {
                var sesion = SesionDe(ctx);
                if (sesion == null) return Error(401, "Este celular ya no está conectado. Escanea de nuevo el QR de estación.");
                return Results.Json(new { estacion = sesion.Nombre, tipo = sesion.Tipo, evento = _nombreEvento, escaneos = sesion.Escaneos });
            });

            app.MapPost("/api/validar", async (HttpContext ctx) =>
            {
                var sesion = SesionDe(ctx);
                if (sesion == null) return Error(401, "Este celular ya no está conectado. Escanea de nuevo el QR de estación.");

                var cuerpo = await LeerJsonAsync(ctx);
                string token = Texto(cuerpo, "token");
                ResultadoAcceso r;
                try
                {
                    r = await _validador.ValidarAsync(_idEvento, token, sesion.Tipo, sesion.Nombre);
                }
                catch (ErrorApi ex) { return Error(400, ex.Message); }
                catch (Exception)
                {
                    return Error(503, "La computadora de control no pudo consultar la base de datos. Intenta de nuevo.");
                }

                sesion.Escaneos++;
                if (r.Ok) sesion.Aceptados++;
                sesion.UltimoUso = _ahora();

                return Results.Json(new
                {
                    ok = r.Ok,
                    motivo = r.Motivo,
                    mensaje = r.Mensaje,
                    tipo = r.Tipo,
                    tipoTxt = r.TipoTxt,
                    nombre = r.Nombre,
                    asiento = r.Asiento,
                    personas = r.Personas,
                    hora = r.Hora
                });
            });

            app.MapPost("/api/salir", (HttpContext ctx) =>
            {
                var sesion = SesionDe(ctx);
                if (sesion != null) _sesiones.TryRemove(sesion.Token, out _);
                return Results.Json(new { ok = true });
            });
        }

        private IResult Archivo(string nombre, string tipo)
        {
            string ruta = Path.Combine(_carpetaPagina, nombre);
            return File.Exists(ruta) ? Results.File(File.ReadAllBytes(ruta), tipo) : Results.NotFound();
        }

        private static IResult Error(int estado, string mensaje) => Results.Json(new { mensaje }, statusCode: estado);

        private Sesion? SesionDe(HttpContext ctx)
        {
            string token = ctx.Request.Headers["X-Sesion"].ToString();
            if (token.Length == 0 || !_sesiones.TryGetValue(token, out var sesion)) return null;
            if (sesion.Expira <= _ahora()) { _sesiones.TryRemove(token, out _); return null; }
            return sesion;
        }

        private static async Task<JsonElement> LeerJsonAsync(HttpContext ctx)
        {
            try
            {
                using var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
                return doc.RootElement.Clone();
            }
            catch (JsonException) { return default; }
        }

        private static string Texto(JsonElement cuerpo, string propiedad)
        {
            if (cuerpo.ValueKind != JsonValueKind.Object) return "";
            if (!cuerpo.TryGetProperty(propiedad, out var valor) || valor.ValueKind != JsonValueKind.String) return "";
            string texto = valor.GetString() ?? "";
            return texto.Length > 200 ? texto.Substring(0, 200) : texto.Trim();
        }

        private bool Bloqueado(string ip) =>
            _intentosPorIp.TryGetValue(ip, out var x) && x.intentos >= 10 && _ahora() - x.desde < TimeSpan.FromMinutes(1);

        private void RegistrarFallo(string ip) =>
            _intentosPorIp.AddOrUpdate(ip, _ => (1, _ahora()),
                (_, x) => _ahora() - x.desde >= TimeSpan.FromMinutes(1) ? (1, _ahora()) : (x.intentos + 1, x.desde));

        private static string DescribirDispositivo(string declarado, string userAgent)
        {
            string ua = userAgent ?? "";
            string so = ua.Contains("iPhone") ? "iPhone" : ua.Contains("iPad") ? "iPad" : ua.Contains("Android") ? "Android" : ua.Contains("Windows") ? "Windows" : "Navegador";
            string nav = ua.Contains("CriOS") || (ua.Contains("Chrome") && !ua.Contains("Edg")) ? "Chrome"
                       : ua.Contains("Safari") ? "Safari" : ua.Contains("Firefox") ? "Firefox" : ua.Contains("Edg") ? "Edge" : "";
            string texto = string.IsNullOrWhiteSpace(declarado) ? $"{so} {nav}".Trim() : declarado.Trim();
            return texto.Length > 40 ? texto.Substring(0, 40) : texto;
        }

        public static List<string> DireccionesLocales()
        {
            var lista = new List<(string ip, int prioridad)>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                string descripcion = (nic.Description + " " + nic.Name).ToLowerInvariant();
                bool virtualVm = descripcion.Contains("virtual") || descripcion.Contains("vmware") || descripcion.Contains("hyper-v") || descripcion.Contains("vethernet") || descripcion.Contains("docker");
                foreach (var info in nic.GetIPProperties().UnicastAddresses)
                {
                    if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] b = info.Address.GetAddressBytes();
                    if (b[0] == 127 || (b[0] == 169 && b[1] == 254)) continue;
                    bool privada = b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
                    int prioridad = (privada ? 0 : 2) + (virtualVm ? 1 : 0) + (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 0);
                    lista.Add((info.Address.ToString(), prioridad));
                }
            }
            return lista.OrderBy(x => x.prioridad).Select(x => x.ip).Distinct().ToList();
        }

        private static X509Certificate2 CrearCertificado(IEnumerable<string> direcciones)
        {
            using var rsa = RSA.Create(2048);
            var solicitud = new CertificateRequest("CN=Teatro Cala-Fornix - escaneo local", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            var nombres = new SubjectAlternativeNameBuilder();
            nombres.AddDnsName("localhost");
            nombres.AddIpAddress(IPAddress.Loopback);
            foreach (string ip in direcciones)
                if (IPAddress.TryParse(ip, out var direccion)) nombres.AddIpAddress(direccion);
            solicitud.CertificateExtensions.Add(nombres.Build());
            solicitud.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            solicitud.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            solicitud.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));

            DateTimeOffset hoy = DateTimeOffset.Now;
            using X509Certificate2 temporal = solicitud.CreateSelfSigned(hoy.AddDays(-1), hoy.AddDays(30));

            string clave = Aleatorio(24);
            byte[] pfx = temporal.Export(X509ContentType.Pfx, clave);
#if NET9_0_OR_GREATER
            return X509CertificateLoader.LoadPkcs12(pfx, clave);
#else
            return new X509Certificate2(pfx, clave);
#endif
        }

        private const string AlfabetoCodigos = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private static string Aleatorio(int largo)
        {
            byte[] azar = RandomNumberGenerator.GetBytes(largo);
            var texto = new char[largo];
            for (int i = 0; i < largo; i++) texto[i] = AlfabetoCodigos[azar[i] % 32];
            return new string(texto);
        }
    }
}