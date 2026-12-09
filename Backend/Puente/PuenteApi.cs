using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class PuenteApi
    {
        private static readonly JsonSerializerOptions OpcionesJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        private readonly CoreWebView2 _navegador;
        private readonly EventosFrontService? _eventos;
        private readonly GraduadosFrontService? _graduados;
        private readonly GraduadosEscrituraService? _graduadosEscritura;
        private readonly EstadisticasFrontService? _estadisticas;
        private readonly CarrerasFrontService? _carreras;
        private readonly PropuestaCeremoniasService? _propuestas;
        private readonly AccesoQrService? _qr;
        private readonly AutenticacionService? _auth;
        private readonly EnvioCorreoService? _correo;
        private readonly ButacasMalEstadoService? _butacas;

        private static ServidorEscaneoMovil? _movil;
        private static readonly object _candadoMovil = new();
        private readonly string? _errorDeInicio;

        private PuenteApi(CoreWebView2 navegador, string? cadenaConexion, string? errorDeInicio)
        {
            _navegador = navegador;
            _errorDeInicio = errorDeInicio;
            if (cadenaConexion != null)
            {
                _eventos = new EventosFrontService(cadenaConexion);
                _graduados = new GraduadosFrontService(cadenaConexion);
                _graduadosEscritura = new GraduadosEscrituraService(cadenaConexion, _graduados);
                _estadisticas = new EstadisticasFrontService(cadenaConexion);
                _carreras = new CarrerasFrontService(cadenaConexion);
                _propuestas = new PropuestaCeremoniasService(cadenaConexion, _eventos);
                _qr = new AccesoQrService(cadenaConexion);
                _auth = new AutenticacionService(cadenaConexion);
                _correo = new EnvioCorreoService(cadenaConexion, _qr, new GeneradorQrPng(), new AlmacenSecretosWindows());
                _butacas = new ButacasMalEstadoService(cadenaConexion);
            }
        }

        public static void Conectar(CoreWebView2 navegador, string cadenaConexion)
        {
            var puente = new PuenteApi(navegador, cadenaConexion, null);
            navegador.WebMessageReceived += puente.AlRecibirMensaje;
        }

        public static void ConectarConError(CoreWebView2 navegador, string mensajeDeError)
        {
            var puente = new PuenteApi(navegador, null, mensajeDeError);
            navegador.WebMessageReceived += puente.AlRecibirMensaje;
        }

        private async void AlRecibirMensaje(object? remitente, CoreWebView2WebMessageReceivedEventArgs argumentos)
        {
            long id = 0;
            try
            {
                using var documento = JsonDocument.Parse(argumentos.WebMessageAsJson);
                JsonElement raiz = documento.RootElement;

                id = raiz.GetProperty("id").GetInt64();
                string metodo = raiz.GetProperty("metodo").GetString() ?? "";
                string ruta = raiz.GetProperty("ruta").GetString() ?? "";
                JsonElement cuerpo = raiz.TryGetProperty("cuerpo", out var c) ? c.Clone() : default;

                object? datos = await DespacharAsync(metodo, ruta, cuerpo);
                Responder(id, true, datos, null);
            }
            catch (ErrorApi ex)
            {
                Responder(id, false, null, ex.Message, ex.Codigo);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Error en el puente: " + ex);
                Responder(id, false, null, "Error inesperado en el programa: " + ex.Message);
            }
        }

        private void Responder(long id, bool ok, object? datos, string? mensaje, string? codigo = null)
        {
            var sobre = new Dictionary<string, object?>
            {
                ["id"] = id,
                ["ok"] = ok,
                ["datos"] = datos,
                ["mensaje"] = mensaje,
                ["codigo"] = codigo
            };
            _navegador.PostWebMessageAsJson(JsonSerializer.Serialize(sobre, OpcionesJson));
        }

        private async Task<object?> DespacharAsync(string metodo, string rutaCompleta, JsonElement cuerpo)
        {
            if (_errorDeInicio != null || _eventos == null || _graduados == null || _graduadosEscritura == null || _estadisticas == null || _carreras == null || _propuestas == null || _qr == null || _auth == null || _correo == null || _butacas == null)
                throw new ErrorApi(_errorDeInicio ?? "El programa no está configurado.");

            int posicionConsulta = rutaCompleta.IndexOf('?');
            string ruta = posicionConsulta >= 0 ? rutaCompleta.Substring(0, posicionConsulta) : rutaCompleta;
            metodo = metodo.ToUpperInvariant();

            try
            {
                if (ruta.StartsWith("/auth/", StringComparison.Ordinal))
                    return await DespacharAutenticacionAsync(metodo, ruta, cuerpo);

                _auth.Exigir(metodo);

                if (ruta == "/usuarios" || ruta.StartsWith("/usuarios/", StringComparison.Ordinal))
                    return await DespacharUsuariosAsync(metodo, ruta, rutaCompleta, cuerpo);

                await _carreras.AsegurarCatalogoAsync();

                if (metodo == "GET" && ruta == "/carreras")
                    return await _carreras.ObtenerCarrerasAsync();

                if (metodo == "GET" && ruta == "/carreras/detalle")
                    return await _carreras.ObtenerDetalleAsync();

                if (metodo == "GET" && ruta == "/departamentos")
                    return await _carreras.ObtenerDepartamentosAsync();

                if (metodo == "POST" && ruta == "/carreras")
                    return await _carreras.CrearCarreraAsync(Leer<SolicitudCrearCarrera>(cuerpo));

                Match rutaCarrera = Regex.Match(ruta, @"^/carreras/([^/]+)$");
                if (metodo == "PUT" && rutaCarrera.Success)
                    return await _carreras.ActualizarCarreraAsync(
                        Uri.UnescapeDataString(rutaCarrera.Groups[1].Value), Leer<SolicitudActualizarCarrera>(cuerpo));

                if (metodo == "GET" && ruta == "/eventos")
                    return await _eventos.ObtenerEventosAsync();

                if (metodo == "POST" && ruta == "/eventos")
                    return await _eventos.CrearEventoAsync(Leer<SolicitudCrearEvento>(cuerpo));

                if (metodo == "POST" && ruta == "/eventos/propuesta")
                    return await _propuestas.ProponerAsync(Leer<SolicitudPropuesta>(cuerpo));

                if (metodo == "POST" && ruta == "/eventos/propuesta/aplicar")
                    return await _propuestas.AplicarAsync(Leer<SolicitudAplicarPropuesta>(cuerpo));

                Match ruta2 = Regex.Match(ruta, @"^/eventos/([^/]+)/(graduados|reservados)$");
                if (metodo == "GET" && ruta2.Success)
                {
                    string idEvento = Uri.UnescapeDataString(ruta2.Groups[1].Value);
                    if (ruta2.Groups[2].Value == "graduados")
                        return await _graduados.ObtenerGraduadosAsync(idEvento);
                    return await _graduados.ObtenerReservadosAsync(idEvento);
                }

                Match rutaCrear = Regex.Match(ruta, @"^/eventos/([^/]+)/graduados$");
                if (metodo == "POST" && rutaCrear.Success)
                    return await _graduadosEscritura.CrearGraduadoAsync(
                        Uri.UnescapeDataString(rutaCrear.Groups[1].Value), Leer<SolicitudCrearGraduado>(cuerpo));

                Match rutaImportar = Regex.Match(ruta, @"^/eventos/([^/]+)/graduados/importar$");
                if (metodo == "POST" && rutaImportar.Success)
                    return await _graduadosEscritura.ImportarAsync(
                        Uri.UnescapeDataString(rutaImportar.Groups[1].Value), Leer<SolicitudImportar>(cuerpo));

                Match rutaBorrarGraduado = Regex.Match(ruta, @"^/graduados/([^/]+)$");
                if (metodo == "DELETE" && rutaBorrarGraduado.Success)
                {
                    await _graduadosEscritura.EliminarGraduadoAsync(Uri.UnescapeDataString(rutaBorrarGraduado.Groups[1].Value));
                    return new { ok = true };
                }

                Match rutaReservado = Regex.Match(ruta, @"^/eventos/([^/]+)/reservados/([^/]+)$");
                if (metodo == "PUT" && rutaReservado.Success)
                {
                    await _graduadosEscritura.AsignarReservadoAsync(
                        Uri.UnescapeDataString(rutaReservado.Groups[1].Value),
                        Uri.UnescapeDataString(rutaReservado.Groups[2].Value),
                        Leer<SolicitudReservado>(cuerpo));
                    return new { ok = true };
                }

                Match rutaEstadisticas = Regex.Match(ruta, @"^/eventos/([^/]+)/estadisticas$");
                if (metodo == "GET" && rutaEstadisticas.Success)
                    return await _estadisticas.ObtenerEstadisticasEventoAsync(Uri.UnescapeDataString(rutaEstadisticas.Groups[1].Value));

                if (metodo == "GET" && ruta == "/estadisticas/globales")
                    return await _estadisticas.ObtenerEstadisticasGlobalesAsync();

                if (metodo == "GET" && ruta == "/butacas/mal-estado")
                    return await _butacas.ListarAsync();
                Match rutaMalEstado = Regex.Match(ruta, @"^/butacas/mal-estado/([^/]+)$");
                if (rutaMalEstado.Success && (metodo == "PUT" || metodo == "DELETE"))
                {
                    _auth.ExigirAdministrador();
                    string asiento = Uri.UnescapeDataString(rutaMalEstado.Groups[1].Value);
                    if (metodo == "PUT")
                    {
                        ResultadoButacaMalEstado r = await _butacas.MarcarAsync(asiento, Leer<SolicitudButacaMalEstado>(cuerpo));
                        await _auth.RegistrarAccionAsync("BUTACA_MAL_ESTADO",
                            $"{r.Butaca.Asiento}: {r.Butaca.Motivo}" + (r.Movidos.Count > 0 ? $" · movidos: {string.Join(", ", r.Movidos.Select(m => $"{m.Persona} {m.De}→{m.A}"))}" : ""));
                        return r;
                    }
                    ButacaFueraServicio q = await _butacas.QuitarAsync(asiento);
                    await _auth.RegistrarAccionAsync("BUTACA_REPARADA", q.Asiento);
                    return q;
                }

                if (ruta == "/movil" || ruta.StartsWith("/movil/", StringComparison.Ordinal))
                    return await DespacharMovilAsync(metodo, ruta, cuerpo);

                if (ruta.StartsWith("/correo/", StringComparison.Ordinal))
                    return await DespacharCorreoAsync(metodo, ruta, cuerpo);

                Match rutaCorreosEvento = Regex.Match(ruta, @"^/eventos/([^/]+)/correos(/enviar)?$");
                if (rutaCorreosEvento.Success)
                {
                    string ev = Uri.UnescapeDataString(rutaCorreosEvento.Groups[1].Value);
                    if (metodo == "GET" && !rutaCorreosEvento.Groups[2].Success) return await _correo.DestinatariosAsync(ev);
                    if (metodo == "POST" && rutaCorreosEvento.Groups[2].Success)
                        return await _correo.IniciarEnvioAsync(ev, Leer<SolicitudEnviarCorreos>(cuerpo), _auth.IdUsuarioActual());
                }

                Match rutaCorreoGraduado = Regex.Match(ruta, @"^/graduados/(\d+)/correo(/vista)?$");
                if (rutaCorreoGraduado.Success)
                {
                    string id = rutaCorreoGraduado.Groups[1].Value;
                    if (metodo == "PUT" && !rutaCorreoGraduado.Groups[2].Success)
                        return await _correo.CambiarCorreoGraduadoAsync(id, Leer<SolicitudMiCorreo>(cuerpo).Correo);
                    if (metodo == "GET" && rutaCorreoGraduado.Groups[2].Success) return await _correo.VistaPreviaAsync(id);
                }

                Match rutaQr = Regex.Match(ruta, @"^/eventos/([^/]+)/(qr|qr/generar|qr/resumen|acceso/validar|acceso/abrir|accesos)$");
                if (rutaQr.Success)
                {
                    string ev = Uri.UnescapeDataString(rutaQr.Groups[1].Value);
                    switch (metodo, rutaQr.Groups[2].Value)
                    {
                        case ("POST", "qr/generar"):
                            return await _qr.GenerarAsync(ev, cuerpo.ValueKind == JsonValueKind.Object ? Leer<SolicitudGenerarQr>(cuerpo).Carrera : null);
                        case ("GET", "qr/resumen"):
                            return await _qr.ResumenAsync(ev);
                        case ("GET", "qr"):
                            return await _qr.CodigosAsync(ev, ParametroConsulta(rutaCompleta, "carrera"));
                        case ("POST", "acceso/validar"):
                            return await _qr.ValidarAsync(ev, Leer<SolicitudValidarAcceso>(cuerpo));
                        case ("GET", "accesos"):
                            return await _qr.AccesosAsync(ev,
                                int.TryParse(ParametroConsulta(rutaCompleta, "limite"), out int limite) ? limite : 200);
                        case ("POST", "acceso/abrir"):
                            return await _qr.AbrirEntradaGeneralAsync(ev, true);
                        case ("DELETE", "acceso/abrir"):
                            return await _qr.AbrirEntradaGeneralAsync(ev, false);
                    }
                }

                Match coincidencia = Regex.Match(ruta, @"^/eventos/([^/]+)$");
                if (metodo == "PUT" && coincidencia.Success)
                    return await _eventos.EditarEventoAsync(
                        Uri.UnescapeDataString(coincidencia.Groups[1].Value), Leer<SolicitudEditarEvento>(cuerpo));
                if (metodo == "DELETE" && coincidencia.Success)
                {
                    await _eventos.EliminarEventoAsync(Uri.UnescapeDataString(coincidencia.Groups[1].Value));
                    return new { ok = true };
                }
            }
            catch (NpgsqlException ex)
            {
                throw new ErrorApi(
                    "No se pudo usar la base de datos. Revisa que PostgreSQL esté encendido y que conexion.json sea correcto.\n" +
                    "Detalle: " + ex.Message);
            }

            throw new ErrorApi($"Esta función todavía no está conectada al sistema ({metodo} {ruta}).");
        }

        private async Task<object?> DespacharAutenticacionAsync(string metodo, string ruta, JsonElement cuerpo)
        {
            AutenticacionService auth = _auth!;
            switch (metodo, ruta)
            {
                case ("GET", "/auth/estado"): return await auth.EstadoAsync();
                case ("POST", "/auth/principal"): return await auth.CrearPrincipalAsync(Leer<SolicitudCrearPrincipal>(cuerpo));
                case ("POST", "/auth/login"): return await auth.IniciarSesionAsync(Leer<SolicitudLogin>(cuerpo));
                case ("POST", "/auth/logout"): return await auth.CerrarSesionAsync();
                case ("POST", "/auth/desbloquear"): return await auth.DesbloquearAsync(Leer<SolicitudLogin>(cuerpo));
                case ("POST", "/auth/contrasena"): return await auth.CambiarContrasenaAsync(Leer<SolicitudContrasena>(cuerpo));
                case ("POST", "/auth/recuperar"): return await auth.RecuperarPrincipalAsync(Leer<SolicitudRecuperar>(cuerpo));
                case ("POST", "/auth/recuperacion/nueva"): return await auth.NuevaClaveRecuperacionAsync(Leer<SolicitudLogin>(cuerpo));
                case ("POST", "/auth/registro"): return await auth.RegistrarConInvitacionAsync(Leer<SolicitudRegistro>(cuerpo));
                case ("POST", "/auth/actividad"): return auth.RegistrarActividad();
                case ("PUT", "/auth/correo"): return await auth.CambiarMiCorreoAsync(Leer<SolicitudMiCorreo>(cuerpo));
                case ("PUT", "/auth/saludo"): return await auth.CambiarMiSaludoAsync(Leer<SolicitudMiSaludo>(cuerpo));
            }
            throw new ErrorApi($"Función de inicio de sesión no reconocida ({metodo} {ruta}).");
        }

        private async Task<object?> DespacharUsuariosAsync(string metodo, string ruta, string rutaCompleta, JsonElement cuerpo)
        {
            AutenticacionService auth = _auth!;
            if (metodo == "GET" && ruta == "/usuarios") return await auth.ListarUsuariosAsync();
            if (metodo == "POST" && ruta == "/usuarios") return await auth.CrearUsuarioAsync(Leer<SolicitudCrearUsuario>(cuerpo));
            if (metodo == "GET" && ruta == "/usuarios/invitaciones") return await auth.ListarInvitacionesAsync();
            if (metodo == "POST" && ruta == "/usuarios/invitaciones") return await auth.CrearInvitacionAsync(Leer<SolicitudInvitacion>(cuerpo));
            if (metodo == "GET" && ruta == "/usuarios/bitacora")
                return await auth.BitacoraAsync(int.TryParse(ParametroConsulta(rutaCompleta, "limite"), out int limite) ? limite : 200);

            Match invitacion = Regex.Match(ruta, @"^/usuarios/invitaciones/(\d+)$");
            if (metodo == "DELETE" && invitacion.Success) return await auth.RevocarInvitacionAsync(invitacion.Groups[1].Value);

            Match restablecer = Regex.Match(ruta, @"^/usuarios/(\d+)/restablecer$");
            if (metodo == "POST" && restablecer.Success) return await auth.RestablecerContrasenaAsync(restablecer.Groups[1].Value);

            Match usuario = Regex.Match(ruta, @"^/usuarios/(\d+)$");
            if (metodo == "PUT" && usuario.Success) return await auth.ActualizarUsuarioAsync(usuario.Groups[1].Value, Leer<SolicitudActualizarUsuario>(cuerpo));

            throw new ErrorApi($"Función de usuarios no reconocida ({metodo} {ruta}).");
        }

        private async Task<object?> DespacharCorreoAsync(string metodo, string ruta, JsonElement cuerpo)
        {
            EnvioCorreoService correo = _correo!;
            AutenticacionService auth = _auth!;
            switch (metodo, ruta)
            {
                case ("GET", "/correo/progreso"): return correo.Progreso();
                case ("POST", "/correo/detener"): return correo.Detener();
            }
            auth.ExigirAdministrador();
            switch (metodo, ruta)
            {
                case ("GET", "/correo/config"): return await correo.LeerConfiguracionAsync();
                case ("PUT", "/correo/config"): return await correo.GuardarConfiguracionAsync(Leer<SolicitudConfiguracionCorreo>(cuerpo), auth.IdUsuarioActual());
                case ("POST", "/correo/microsoft/conectar"): return await correo.ConectarMicrosoftAsync();
                case ("GET", "/correo/microsoft/estado"): return correo.EstadoMicrosoft();
                case ("POST", "/correo/desconectar"): return await correo.DesconectarAsync();
                case ("POST", "/correo/prueba"): return await correo.EnviarPruebaAsync(Leer<SolicitudPrueba>(cuerpo));
            }
            throw new ErrorApi($"Función de correo no reconocida ({metodo} {ruta}).");
        }

        private ServidorEscaneoMovil Movil()
        {
            lock (_candadoMovil)
            {
                return _movil ??= new ServidorEscaneoMovil(
                    new ValidadorMovilBd(_qr!), Path.Combine(AppContext.BaseDirectory, "Frontend"));
            }
        }

        private async Task<object?> DespacharMovilAsync(string metodo, string ruta, JsonElement cuerpo)
        {
            ServidorEscaneoMovil movil = Movil();

            if (metodo == "GET" && ruta == "/movil")
                return movil.Estado();

            if (metodo == "POST" && ruta == "/movil/iniciar")
            {
                var datos = Leer<SolicitudIniciarMovil>(cuerpo);
                if (!int.TryParse(datos.EventoId, out int idEvento)) throw new ErrorApi("Elige una ceremonia.");
                int puerto = datos.Puerto is int p && p >= 1024 && p <= 65535 ? p : ServidorEscaneoMovil.PuertoPorOmision;
                return await movil.IniciarAsync(idEvento, puerto);
            }

            if (metodo == "POST" && ruta == "/movil/detener")
            {
                await movil.DetenerAsync();
                return movil.Estado();
            }

            Match dispositivo = Regex.Match(ruta, @"^/movil/dispositivos/([^/]+)$");
            if (metodo == "DELETE" && dispositivo.Success)
            {
                movil.Desconectar(Uri.UnescapeDataString(dispositivo.Groups[1].Value));
                return movil.Estado();
            }

            Match renovar = Regex.Match(ruta, @"^/movil/estaciones/([^/]+)/renovar$");
            if (metodo == "POST" && renovar.Success)
                return movil.RenovarEstacion(Uri.UnescapeDataString(renovar.Groups[1].Value));

            throw new ErrorApi($"Función de celulares no reconocida ({metodo} {ruta}).");
        }

        public static async Task DetenerServidoresAsync()
        {
            ServidorEscaneoMovil? movil;
            lock (_candadoMovil) { movil = _movil; }
            if (movil != null) await movil.DetenerAsync();
        }

        private static string? ParametroConsulta(string rutaCompleta, string nombre)
        {
            int inicio = rutaCompleta.IndexOf('?');
            if (inicio < 0) return null;
            foreach (string par in rutaCompleta.Substring(inicio + 1).Split('&'))
            {
                int igual = par.IndexOf('=');
                string clave = Uri.UnescapeDataString(igual < 0 ? par : par.Substring(0, igual));
                if (clave == nombre) return igual < 0 ? "" : Uri.UnescapeDataString(par.Substring(igual + 1).Replace('+', ' '));
            }
            return null;
        }

        private static T Leer<T>(JsonElement cuerpo) where T : class
        {
            if (cuerpo.ValueKind == JsonValueKind.Undefined || cuerpo.ValueKind == JsonValueKind.Null)
                throw new ErrorApi("Faltan datos en la solicitud.");

            return cuerpo.Deserialize<T>(OpcionesJson)
                   ?? throw new ErrorApi("Los datos de la solicitud no son válidos.");
        }
    }
}