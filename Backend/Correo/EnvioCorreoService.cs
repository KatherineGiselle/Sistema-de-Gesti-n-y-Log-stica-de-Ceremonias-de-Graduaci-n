using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{

    public class ConfiguracionCorreoInfo
    {
        public string Proveedor { get; set; } = "MICROSOFT";
        public string? CorreoRemitente { get; set; }
        public string NombreRemitente { get; set; } = "";
        public string? CorreoRespuesta { get; set; }
        public string? SmtpServidor { get; set; }
        public int SmtpPuerto { get; set; } = 587;
        public string? SmtpUsuario { get; set; }
        public string MsInquilino { get; set; } = "organizations";
        public string? MsIdAplicacion { get; set; }
        public string PlantillaCorreoAlumno { get; set; } = "";
        public double SegundosEntreCorreos { get; set; } = 2.5;
        public string? CuentaConectada { get; set; }
        public string? EquipoConectado { get; set; }
        public string? ConectadoEn { get; set; }
        public bool ListoEnEstaComputadora { get; set; }
    }

    public class SolicitudConfiguracionCorreo
    {
        public string? Proveedor { get; set; }
        public string? CorreoRemitente { get; set; }
        public string? NombreRemitente { get; set; }
        public string? CorreoRespuesta { get; set; }
        public string? SmtpServidor { get; set; }
        public int? SmtpPuerto { get; set; }
        public string? SmtpUsuario { get; set; }
        public string? SmtpContrasena { get; set; }
        public string? MsInquilino { get; set; }
        public string? MsIdAplicacion { get; set; }
        public string? PlantillaCorreoAlumno { get; set; }
        public double? SegundosEntreCorreos { get; set; }
    }

    public class EstadoConexionMicrosoft
    {
        public string Estado { get; set; } = "inactivo";
        public string? Codigo { get; set; }
        public string? Enlace { get; set; }
        public string? Mensaje { get; set; }
        public string? Cuenta { get; set; }
    }

    public class DestinatarioCorreo
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string Carrera { get; set; } = "";
        public string? NumControl { get; set; }
        public string? Asiento { get; set; }
        public int Invitados { get; set; }
        public int Prioritarios { get; set; }
        public string? Correo { get; set; }
        public bool CorreoGenerado { get; set; }
        public string Estado { get; set; } = "PENDIENTE";
        public string? UltimoEnvio { get; set; }
        public string? Detalle { get; set; }
        public int Envios { get; set; }
    }

    public class ResumenCorreos
    {
        public int Total { get; set; }
        public int ConCorreo { get; set; }
        public int Enviados { get; set; }
        public int Errores { get; set; }
        public int Pendientes { get; set; }
        public List<DestinatarioCorreo> Graduados { get; set; } = new();
    }

    public class SolicitudEnviarCorreos
    {
        public string? Modo { get; set; }
        public List<int>? Ids { get; set; }
    }

    public class ProgresoEnvio
    {
        public bool EnCurso { get; set; }
        public string? EventoId { get; set; }
        public string? Evento { get; set; }
        public int Total { get; set; }
        public int Procesados { get; set; }
        public int Enviados { get; set; }
        public int Errores { get; set; }
        public string? Actual { get; set; }
        public string? Mensaje { get; set; }
        public bool Detenido { get; set; }
        public string? Inicio { get; set; }
        public string? Fin { get; set; }
    }

    public class SolicitudPrueba
    {
        public string? Para { get; set; }
        public int? IdGraduado { get; set; }
    }


    public class EnvioCorreoService
    {
        private const string SecretoSmtp = "correo_smtp", SecretoMicrosoft = "correo_microsoft_refresh";
        private const string AlcanceMicrosoft = "offline_access https://graph.microsoft.com/Mail.Send https://graph.microsoft.com/User.Read";

        private readonly string _cadena;
        private readonly AccesoQrService _qr;
        private readonly IGeneradorQr _generadorQr;
        private readonly IAlmacenSecretos _secretos;
        private readonly HttpClient _http;
        private readonly string _urlLogin, _urlGraph;
        private readonly Func<DateTime> _ahora;
        private readonly string _equipo = Environment.MachineName.Length > 80 ? Environment.MachineName.Substring(0, 80) : Environment.MachineName;

        private readonly object _candado = new();
        private ProgresoEnvio _progreso = new();
        private CancellationTokenSource? _cancelar;
        private EstadoConexionMicrosoft _conexionMs = new();
        private (string token, DateTime vence)? _tokenMs;

        public EnvioCorreoService(string cadena, AccesoQrService qr, IGeneradorQr generadorQr, IAlmacenSecretos secretos,
            HttpClient? http = null, string urlLogin = "https://login.microsoftonline.com", string urlGraph = "https://graph.microsoft.com",
            Func<DateTime>? reloj = null)
        {
            _cadena = cadena; _qr = qr; _generadorQr = generadorQr; _secretos = secretos;
            _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            _urlLogin = urlLogin.TrimEnd('/'); _urlGraph = urlGraph.TrimEnd('/');
            _ahora = reloj ?? (() => DateTime.Now);
        }

        private async Task<NpgsqlConnection> AbrirAsync()
        {
            var c = new NpgsqlConnection(_cadena);
            await c.OpenAsync();
            return c;
        }

        private static readonly Regex FormatoCorreo = new(@"^[^@\s""<>,;]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$");
        public static bool CorreoValido(string? correo) => !string.IsNullOrWhiteSpace(correo) && correo.Length <= 150 && FormatoCorreo.IsMatch(correo.Trim());

        public static string? CorreoDesdeControl(string plantilla, string? control)
        {
            string c = new string((control ?? "").Where(char.IsLetterOrDigit).ToArray());
            if (c.Length == 0 || string.IsNullOrWhiteSpace(plantilla) || !plantilla.Contains("{control}")) return null;
            string correo = plantilla.Replace("{control}", c).Trim().ToLowerInvariant();
            return CorreoValido(correo) ? correo : null;
        }

        public async Task<ConfiguracionCorreoInfo> LeerConfiguracionAsync()
        {
            await using var c = await AbrirAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT proveedor, correo_remitente, nombre_remitente, correo_respuesta, smtp_servidor, smtp_puerto, smtp_usuario,
                       ms_inquilino, ms_id_aplicacion, plantilla_correo_alumno, segundos_entre_correos,
                       cuenta_conectada, equipo_conectado, conectado_en
                  FROM configuracion_correo WHERE id = 1;", c);
            await using var l = await cmd.ExecuteReaderAsync();
            if (!await l.ReadAsync()) throw new ErrorApi("Falta aplicar la migración del paso 10 (correo).");
            var cfg = new ConfiguracionCorreoInfo
            {
                Proveedor = l.GetString(0),
                CorreoRemitente = l.IsDBNull(1) ? null : l.GetString(1),
                NombreRemitente = l.GetString(2),
                CorreoRespuesta = l.IsDBNull(3) ? null : l.GetString(3),
                SmtpServidor = l.IsDBNull(4) ? null : l.GetString(4),
                SmtpPuerto = l.GetInt32(5),
                SmtpUsuario = l.IsDBNull(6) ? null : l.GetString(6),
                MsInquilino = l.GetString(7),
                MsIdAplicacion = l.IsDBNull(8) ? null : l.GetString(8),
                PlantillaCorreoAlumno = l.GetString(9),
                SegundosEntreCorreos = (double)l.GetDecimal(10),
                CuentaConectada = l.IsDBNull(11) ? null : l.GetString(11),
                EquipoConectado = l.IsDBNull(12) ? null : l.GetString(12),
                ConectadoEn = l.IsDBNull(13) ? null : l.GetDateTime(13).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
            };
            cfg.ListoEnEstaComputadora = !string.IsNullOrWhiteSpace(cfg.CorreoRemitente)
                && _secretos.Leer(cfg.Proveedor == "SMTP" ? SecretoSmtp : SecretoMicrosoft) != null;
            return cfg;
        }

        public async Task<ConfiguracionCorreoInfo> GuardarConfiguracionAsync(SolicitudConfiguracionCorreo d, int? idUsuario)
        {
            var actual = await LeerConfiguracionAsync();
            string proveedor = (d.Proveedor ?? actual.Proveedor).Trim().ToUpperInvariant();
            if (proveedor != "MICROSOFT" && proveedor != "SMTP") throw new ErrorApi("Elige Microsoft 365 o SMTP.");

            string? Correo(string? valor, string campo, bool obligatorio)
            {
                string v = (valor ?? "").Trim().ToLowerInvariant();
                if (v.Length == 0) { if (obligatorio) throw new ErrorApi($"Escribe el {campo}."); return null; }
                if (!CorreoValido(v)) throw new ErrorApi($"El {campo} no tiene un formato válido.");
                return v;
            }

            string? remitente = Correo(d.CorreoRemitente ?? actual.CorreoRemitente, "correo remitente", proveedor == "SMTP");
            string? respuesta = Correo(d.CorreoRespuesta ?? actual.CorreoRespuesta, "correo para respuestas", false);
            string nombre = ReglasFront.Limpio(d.NombreRemitente ?? actual.NombreRemitente);
            if (nombre.Length == 0) nombre = "Instituto Tecnológico de Tijuana";
            if (nombre.Length > 120) throw new ErrorApi("El nombre del remitente es demasiado largo.");

            string plantilla = (d.PlantillaCorreoAlumno ?? actual.PlantillaCorreoAlumno).Trim();
            if (plantilla.Length > 0 && (!plantilla.Contains("{control}") || CorreoDesdeControl(plantilla, "21212345") == null))
                throw new ErrorApi("La plantilla del correo de alumnos debe ser como L{control}@tectijuana.edu.mx (con {control}).");

            double segundos = d.SegundosEntreCorreos ?? actual.SegundosEntreCorreos;
            if (segundos < 1 || segundos > 60) throw new ErrorApi("La pausa entre correos debe estar entre 1 y 60 segundos.");

            string? servidor = (d.SmtpServidor ?? actual.SmtpServidor)?.Trim();
            int puerto = d.SmtpPuerto ?? actual.SmtpPuerto;
            string? usuario = (d.SmtpUsuario ?? actual.SmtpUsuario)?.Trim();
            if (proveedor == "SMTP")
            {
                if (string.IsNullOrEmpty(servidor) || !Regex.IsMatch(servidor, @"^[A-Za-z0-9.-]{3,120}$")) throw new ErrorApi("Escribe el servidor SMTP (p. ej. smtp.gmail.com).");
                if (puerto < 1 || puerto > 65535) throw new ErrorApi("El puerto SMTP no es válido (normalmente 587).");
                if (string.IsNullOrEmpty(usuario)) usuario = remitente;
                string srv = servidor.ToLowerInvariant();
                bool pideCorreo = srv.Contains("gmail") || srv.Contains("google") || srv.Contains("office365") || srv.Contains("outlook") || srv.Contains("live.com");
                if (pideCorreo && !CorreoValido(usuario!))
                    throw new ErrorApi($"En {servidor} el usuario es el correo completo (por ejemplo {remitente ?? "tucorreo@gmail.com"}), no un nombre.");
            }
            string inquilino = (d.MsInquilino ?? actual.MsInquilino).Trim();
            if (inquilino.Length == 0) inquilino = "organizations";
            if (!Regex.IsMatch(inquilino, @"^[A-Za-z0-9.-]{3,80}$")) throw new ErrorApi("El inquilino de Microsoft no es válido.");
            string? idApp = (d.MsIdAplicacion ?? actual.MsIdAplicacion)?.Trim();
            if (!string.IsNullOrEmpty(idApp) && !Guid.TryParse(idApp, out _)) throw new ErrorApi("El Id. de aplicación de Microsoft debe tener el formato 00000000-0000-0000-0000-000000000000.");

            await using (var c = await AbrirAsync())
            await using (var cmd = new NpgsqlCommand(@"
                UPDATE configuracion_correo
                   SET proveedor = @p, correo_remitente = @rem, nombre_remitente = @nom, correo_respuesta = @resp,
                       smtp_servidor = @srv, smtp_puerto = @pto, smtp_usuario = @usr, ms_inquilino = @inq, ms_id_aplicacion = @app,
                       plantilla_correo_alumno = @pl, segundos_entre_correos = @seg, actualizado_por = @por, actualizado_en = @a
                 WHERE id = 1;", c))
            {
                cmd.Parameters.AddWithValue("p", proveedor);
                cmd.Parameters.AddWithValue("rem", (object?)remitente ?? DBNull.Value);
                cmd.Parameters.AddWithValue("nom", nombre);
                cmd.Parameters.AddWithValue("resp", (object?)respuesta ?? DBNull.Value);
                cmd.Parameters.AddWithValue("srv", (object?)servidor ?? DBNull.Value);
                cmd.Parameters.AddWithValue("pto", puerto);
                cmd.Parameters.AddWithValue("usr", (object?)usuario ?? DBNull.Value);
                cmd.Parameters.AddWithValue("inq", inquilino);
                cmd.Parameters.AddWithValue("app", string.IsNullOrEmpty(idApp) ? DBNull.Value : idApp);
                cmd.Parameters.AddWithValue("pl", plantilla);
                cmd.Parameters.AddWithValue("seg", (decimal)Math.Round(segundos, 2));
                cmd.Parameters.AddWithValue("por", idUsuario.HasValue ? (object)idUsuario.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("a", _ahora());
                await cmd.ExecuteNonQueryAsync();
            }

            if (proveedor == "SMTP" && !string.IsNullOrEmpty(d.SmtpContrasena))
            {
                _secretos.Guardar(SecretoSmtp, d.SmtpContrasena);
                await MarcarConectadoAsync(usuario ?? remitente);
            }
            return await LeerConfiguracionAsync();
        }

        private async Task MarcarConectadoAsync(string? cuenta)
        {
            await using var c = await AbrirAsync();
            await using var cmd = new NpgsqlCommand(
                "UPDATE configuracion_correo SET cuenta_conectada = @c, equipo_conectado = @e, conectado_en = @a WHERE id = 1;", c);
            cmd.Parameters.AddWithValue("c", (object?)cuenta ?? DBNull.Value);
            cmd.Parameters.AddWithValue("e", cuenta == null ? DBNull.Value : _equipo);
            cmd.Parameters.AddWithValue("a", cuenta == null ? DBNull.Value : _ahora());
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<ConfiguracionCorreoInfo> DesconectarAsync()
        {
            _secretos.Guardar(SecretoSmtp, null);
            _secretos.Guardar(SecretoMicrosoft, null);
            lock (_candado) { _tokenMs = null; _conexionMs = new EstadoConexionMicrosoft(); }
            await MarcarConectadoAsync(null);
            return await LeerConfiguracionAsync();
        }

        public async Task<EstadoConexionMicrosoft> ConectarMicrosoftAsync()
        {
            var cfg = await LeerConfiguracionAsync();
            if (string.IsNullOrEmpty(cfg.MsIdAplicacion))
                throw new ErrorApi("Primero escribe el Id. de aplicación que te dio TI y guarda la configuración.");

            var respuesta = await _http.PostAsync($"{_urlLogin}/{cfg.MsInquilino}/oauth2/v2.0/devicecode",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = cfg.MsIdAplicacion!, ["scope"] = AlcanceMicrosoft }));
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var r = json.RootElement;
            if (!respuesta.IsSuccessStatusCode)
                throw new ErrorApi("Microsoft rechazó la solicitud: " + DescribirErrorMicrosoft(r) + " Revisa el Id. de aplicación con TI.");

            string codigoDispositivo = r.GetProperty("device_code").GetString()!;
            int intervalo = r.TryGetProperty("interval", out var iv) ? iv.GetInt32() : 5;
            int expira = r.TryGetProperty("expires_in", out var ex) ? ex.GetInt32() : 900;
            var estado = new EstadoConexionMicrosoft
            {
                Estado = "esperando",
                Codigo = r.GetProperty("user_code").GetString(),
                Enlace = r.GetProperty("verification_uri").GetString(),
                Mensaje = "Abre el enlace, escribe el código e inicia sesión con la cuenta institucional que enviará las invitaciones."
            };
            lock (_candado) _conexionMs = estado;
            _ = Task.Run(() => EsperarAutorizacionAsync(cfg, codigoDispositivo, intervalo, expira, estado));
            return estado;
        }

        public EstadoConexionMicrosoft EstadoMicrosoft() { lock (_candado) return _conexionMs; }

        private async Task EsperarAutorizacionAsync(ConfiguracionCorreoInfo cfg, string codigoDispositivo, int intervalo, int expira, EstadoConexionMicrosoft estado)
        {
            DateTime limite = DateTime.UtcNow.AddSeconds(expira);
            try
            {
                while (DateTime.UtcNow < limite)
                {
                    await Task.Delay(TimeSpan.FromSeconds(intervalo));
                    lock (_candado) if (!ReferenceEquals(_conexionMs, estado)) return;   // se inició otra conexión

                    var respuesta = await _http.PostAsync($"{_urlLogin}/{cfg.MsInquilino}/oauth2/v2.0/token", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                        ["client_id"] = cfg.MsIdAplicacion!,
                        ["device_code"] = codigoDispositivo
                    }));
                    using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
                    var r = json.RootElement;
                    if (respuesta.IsSuccessStatusCode)
                    {
                        string acceso = r.GetProperty("access_token").GetString()!;
                        int dura = r.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600;
                        _secretos.Guardar(SecretoMicrosoft, r.GetProperty("refresh_token").GetString());
                        lock (_candado) _tokenMs = (acceso, DateTime.UtcNow.AddSeconds(dura - 120));

                        string cuenta = await CuentaMicrosoftAsync(acceso);
                        await using (var c = await AbrirAsync())
                        await using (var cmd = new NpgsqlCommand("UPDATE configuracion_correo SET correo_remitente = @c WHERE id = 1;", c))
                        {
                            cmd.Parameters.AddWithValue("c", cuenta);
                            await cmd.ExecuteNonQueryAsync();
                        }
                        await MarcarConectadoAsync(cuenta);
                        lock (_candado) { estado.Estado = "conectado"; estado.Cuenta = cuenta; estado.Mensaje = $"Conectado como {cuenta}."; }
                        return;
                    }
                    string error = r.TryGetProperty("error", out var er) ? er.GetString() ?? "" : "";
                    if (error == "authorization_pending") continue;
                    if (error == "slow_down") { intervalo += 5; continue; }
                    lock (_candado)
                    {
                        estado.Estado = "error";
                        estado.Mensaje = error switch
                        {
                            "authorization_declined" => "Se canceló el inicio de sesión.",
                            "expired_token" => "El código venció. Vuelve a pulsar «Conectar».",
                            _ => "Microsoft no autorizó la conexión: " + DescribirErrorMicrosoft(r)
                        };
                    }
                    return;
                }
                lock (_candado) { estado.Estado = "error"; estado.Mensaje = "El código venció. Vuelve a pulsar «Conectar»."; }
            }
            catch (Exception ex)
            {
                lock (_candado) { estado.Estado = "error"; estado.Mensaje = "No se pudo completar la conexión: " + ex.Message; }
            }
        }

        private static string DescribirErrorMicrosoft(JsonElement r)
        {
            string desc = r.TryGetProperty("error_description", out var d) ? d.GetString() ?? "" : "";
            string err = r.TryGetProperty("error", out var e) ? e.GetString() ?? "" : "";
            if (desc.Contains("AADSTS7000218")) return "la aplicación no tiene habilitados los «flujos de cliente público» (TI debe activarlos).";
            if (desc.Contains("AADSTS65001")) return "falta el consentimiento del administrador para el permiso Mail.Send.";
            if (desc.Contains("AADSTS700016")) return "no existe una aplicación con ese Id. en la cuenta del ITT.";
            int corte = desc.IndexOf("\r", StringComparison.Ordinal);
            return (corte > 0 ? desc.Substring(0, corte) : desc).Trim() is { Length: > 0 } t ? t : err;
        }

        private async Task<string> CuentaMicrosoftAsync(string acceso)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{_urlGraph}/v1.0/me?$select=mail,userPrincipalName");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", acceso);
            using var resp = await _http.SendAsync(req);
            using var json = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var r = json.RootElement;
            string? correo = r.TryGetProperty("mail", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            correo ??= r.TryGetProperty("userPrincipalName", out var u) ? u.GetString() : null;
            return (correo ?? "cuenta de Microsoft").ToLowerInvariant();
        }

        private async Task<string> TokenMicrosoftAsync(ConfiguracionCorreoInfo cfg, bool forzar = false)
        {
            lock (_candado)
                if (!forzar && _tokenMs is { } t && t.vence > DateTime.UtcNow) return t.token;

            string refresco = _secretos.Leer(SecretoMicrosoft)
                ?? throw new ErrorFatalCorreo("La cuenta de Microsoft no está conectada en esta computadora. Ve a Configuración → Correo de envío y pulsa «Conectar».");
            var respuesta = await _http.PostAsync($"{_urlLogin}/{cfg.MsInquilino}/oauth2/v2.0/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = cfg.MsIdAplicacion ?? "",
                ["refresh_token"] = refresco,
                ["scope"] = AlcanceMicrosoft
            }));
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var r = json.RootElement;
            if (!respuesta.IsSuccessStatusCode)
                throw new ErrorFatalCorreo("El permiso de Microsoft venció o fue retirado. Vuelve a conectar la cuenta en Configuración → Correo de envío. (" + DescribirErrorMicrosoft(r) + ")");
            string acceso = r.GetProperty("access_token").GetString()!;
            if (r.TryGetProperty("refresh_token", out var nuevo)) _secretos.Guardar(SecretoMicrosoft, nuevo.GetString());
            int dura = r.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600;
            lock (_candado) _tokenMs = (acceso, DateTime.UtcNow.AddSeconds(dura - 120));
            return acceso;
        }

        public class ErrorFatalCorreo : Exception { public ErrorFatalCorreo(string m) : base(m) { } }
        private class ErrorTemporalCorreo : Exception { public TimeSpan Espera; public ErrorTemporalCorreo(string m, TimeSpan espera) : base(m) { Espera = espera; } }

        private async Task EnviarMensajeAsync(ConfiguracionCorreoInfo cfg, MensajeCorreo m, SmtpClient? smtp, CancellationToken ct)
        {
            if (cfg.Proveedor == "MICROSOFT") await EnviarGraphAsync(cfg, m, ct);
            else await EnviarSmtpAsync(cfg, m, smtp!, ct);
        }

        private async Task EnviarGraphAsync(ConfiguracionCorreoInfo cfg, MensajeCorreo m, CancellationToken ct)
        {
            var adjuntos = new List<Dictionary<string, object?>>();
            foreach (var img in m.Imagenes)
            {
                adjuntos.Add(new Dictionary<string, object?>
                {
                    ["@odata.type"] = "#microsoft.graph.fileAttachment", ["name"] = img.NombreIncrustado, ["contentType"] = "image/png",
                    ["contentBytes"] = Convert.ToBase64String(img.Bytes), ["isInline"] = true, ["contentId"] = img.Cid
                });
                adjuntos.Add(new Dictionary<string, object?>
                {
                    ["@odata.type"] = "#microsoft.graph.fileAttachment", ["name"] = img.NombreArchivo, ["contentType"] = "image/png",
                    ["contentBytes"] = Convert.ToBase64String(img.Bytes), ["isInline"] = false
                });
            }
            var mensaje = new Dictionary<string, object?>
            {
                ["subject"] = m.Asunto,
                ["body"] = new { contentType = "HTML", content = m.Html },
                ["toRecipients"] = new[] { new { emailAddress = new { address = m.Para } } },
                ["attachments"] = adjuntos
            };
            if (!string.IsNullOrEmpty(cfg.CorreoRespuesta))
                mensaje["replyTo"] = new[] { new { emailAddress = new { address = cfg.CorreoRespuesta } } };
            string cuerpo = JsonSerializer.Serialize(new { message = mensaje, saveToSentItems = false });

            for (int intento = 0; intento < 2; intento++)
            {
                string token = await TokenMicrosoftAsync(cfg, forzar: intento > 0);
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{_urlGraph}/v1.0/me/sendMail")
                { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await _http.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode) return;

                string texto = await resp.Content.ReadAsStringAsync(ct);
                string detalle = texto;
                try { using var j = JsonDocument.Parse(texto); detalle = j.RootElement.GetProperty("error").GetProperty("message").GetString() ?? texto; } catch { }
                if (detalle.Length > 200) detalle = detalle.Substring(0, 200);

                switch ((int)resp.StatusCode)
                {
                    case 401 when intento == 0: continue;   // token vencido: se renueva una vez
                    case 401: throw new ErrorFatalCorreo("Microsoft rechazó el permiso de la cuenta. Vuelve a conectarla. (" + detalle + ")");
                    case 403: throw new ErrorFatalCorreo("La cuenta no tiene permiso para enviar correos (Mail.Send). Consulta con TI. (" + detalle + ")");
                    case 429: case 503: case 504:
                        var espera = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30);
                        throw new ErrorTemporalCorreo("Microsoft pidió esperar: " + detalle, espera);
                    default: throw new InvalidOperationException(detalle);   // error de este destinatario
                }
            }
        }

        private SmtpClient CrearSmtp(ConfiguracionCorreoInfo cfg)
        {
            string contrasena = _secretos.Leer(SecretoSmtp)
                ?? throw new ErrorFatalCorreo("La contraseña del correo no está guardada en esta computadora. Escríbela en Configuración → Correo de envío.");
            bool local = cfg.SmtpServidor is "localhost" or "127.0.0.1";
            return new SmtpClient(cfg.SmtpServidor!, cfg.SmtpPuerto)
            {
                EnableSsl = !local,                  
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Credentials = new NetworkCredential(cfg.SmtpUsuario ?? cfg.CorreoRemitente, contrasena),
                Timeout = 60000
            };
        }

        private static async Task EnviarSmtpAsync(ConfiguracionCorreoInfo cfg, MensajeCorreo m, SmtpClient smtp, CancellationToken ct)
        {
            using var mensaje = new MailMessage
            {
                From = new MailAddress(cfg.CorreoRemitente!, cfg.NombreRemitente, Encoding.UTF8),
                Subject = m.Asunto,
                SubjectEncoding = Encoding.UTF8,
                HeadersEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8
            };
            mensaje.To.Add(new MailAddress(m.Para));
            if (!string.IsNullOrEmpty(cfg.CorreoRespuesta)) mensaje.ReplyToList.Add(new MailAddress(cfg.CorreoRespuesta));

            var texto = AlternateView.CreateAlternateViewFromString(m.Texto, Encoding.UTF8, MediaTypeNames.Text.Plain);
            var html = AlternateView.CreateAlternateViewFromString(m.Html, Encoding.UTF8, MediaTypeNames.Text.Html);
            foreach (var img in m.Imagenes)
            {
                var incrustada = new LinkedResource(new MemoryStream(img.Bytes), "image/png") { ContentId = img.Cid, TransferEncoding = TransferEncoding.Base64 };
                incrustada.ContentType.Name = img.NombreIncrustado;
                html.LinkedResources.Add(incrustada);
                mensaje.Attachments.Add(new Attachment(new MemoryStream(img.Bytes), img.NombreArchivo, "image/png"));
            }
            mensaje.AlternateViews.Add(texto);
            mensaje.AlternateViews.Add(html);

            try
            {
                await smtp.SendMailAsync(mensaje, ct);
            }
            catch (SmtpException ex)
            {
                for (Exception? e = ex.InnerException; e != null; e = e.InnerException)
                    if (e is System.Net.Sockets.SocketException || e is System.Security.Authentication.AuthenticationException)
                        throw new ErrorFatalCorreo(DescribirFallaSmtp(ex, cfg));
                string t = (ex.Message + " " + ex.InnerException?.Message).ToLowerInvariant();
                if (t.Contains("auth") || t.Contains("5.7.3") || t.Contains("5.7.8") || t.Contains("5.7.30") || t.Contains("5.7.139") || t.Contains("535") || t.Contains("password"))
                    throw new ErrorFatalCorreo("El servidor de correo rechazó el usuario o la contraseña. Revisa la contraseña de aplicación. (" + ex.Message + ")");
                if (ex.StatusCode is SmtpStatusCode.ServiceNotAvailable or SmtpStatusCode.MailboxBusy or SmtpStatusCode.InsufficientStorage
                    || t.Contains("4.4.") || t.Contains("rate") || t.Contains("too many"))
                    throw new ErrorTemporalCorreo("El servidor de correo pidió esperar: " + ex.Message, TimeSpan.FromSeconds(30));
                throw new InvalidOperationException(DescribirFallaSmtp(ex, cfg));
            }
        }

        internal static string DescribirFallaSmtp(Exception ex, ConfiguracionCorreoInfo cfg)
        {
            string destino = $"{cfg.SmtpServidor}:{cfg.SmtpPuerto}";
            var cadena = new List<string>();
            for (Exception? e = ex; e != null; e = e.InnerException)
            {
                if (e is System.Net.Sockets.SocketException se)
                {
                    return se.SocketErrorCode switch
                    {
                        System.Net.Sockets.SocketError.HostNotFound or System.Net.Sockets.SocketError.NoData or System.Net.Sockets.SocketError.TryAgain
                            => $"No se encontró el servidor «{cfg.SmtpServidor}». Revisa que esté bien escrito y que haya internet.",
                        System.Net.Sockets.SocketError.TimedOut
                            => $"No hubo respuesta de {destino}. La red, el firewall o el antivirus está bloqueando el puerto {cfg.SmtpPuerto}. Prueba con otra red (por ejemplo, datos del celular).",
                        System.Net.Sockets.SocketError.ConnectionRefused or System.Net.Sockets.SocketError.AccessDenied
                            => $"La conexión a {destino} fue rechazada. Un firewall o antivirus la está bloqueando; revisa que el puerto sea 587.",
                        _ => $"No se pudo conectar a {destino} ({se.SocketErrorCode}). Revisa internet, firewall y antivirus."
                    };
                }
                if (e is System.Security.Authentication.AuthenticationException)
                    return $"No se pudo abrir la conexión segura con {destino}. Suele ser el antivirus revisando el correo (desactiva su «protección de correo») o el puerto equivocado: usa 587.";
                if (!string.IsNullOrWhiteSpace(e.Message) && !cadena.Contains(e.Message)) cadena.Add(e.Message.Trim());
            }
            string todo = string.Join(" → ", cadena);
            if (todo.Contains("Unable to read data", StringComparison.OrdinalIgnoreCase) || todo.Contains("forcibly closed", StringComparison.OrdinalIgnoreCase)
                || todo.Contains("Unable to write data", StringComparison.OrdinalIgnoreCase))
                return $"{destino} cortó la conexión. Si el puerto es 465 cámbialo a 587; si ya es 587, el antivirus o la red lo está interfiriendo. ({todo})";
            return todo;
        }

        private sealed class FilaGraduado
        {
            public int Id; public string Nombre = ""; public string NombrePila = ""; public string Carrera = "";
            public string? Control; public string? CorreoBd; public string? Asiento; public int Invitados; public int Prioritarios;
            public string? Estado; public DateTime? UltimoEnvio; public string? Detalle; public int Envios;
        }

        private static async Task<List<FilaGraduado>> LeerGraduadosAsync(NpgsqlConnection c, int idEvento, int? soloId = null)
        {
            var lista = new List<FilaGraduado>();
            await using var cmd = new NpgsqlCommand(@"
                SELECT r.id_registro_importacion, r.nombre_completo, COALESCE(NULLIF(r.nombre_pila, ''), r.nombre_completo), cc.nombre_carrera,
                       r.matricula_institucional, r.correo_electronico, b.fila, b.numero_asiento,
                       r.invitados_asignados, r.acompanantes_prioritarios,
                       ult.estado, ult.enviado_en, ult.detalle,
                       (SELECT count(*) FROM envio_correo e2 WHERE e2.id_registro_importacion = r.id_registro_importacion AND e2.estado = 'ENVIADO')
                  FROM registro_importacion r
                  JOIN carga_datos cd ON cd.id_carga = r.id_carga
                  JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                  LEFT JOIN evento_carreras ec ON ec.id_evento = cd.id_evento AND ec.id_carrera = r.id_carrera
                  LEFT JOIN aforo_logistico a ON a.id_registro_importacion = r.id_registro_importacion AND a.id_evento = cd.id_evento AND a.tipo_ocupante = 'GRADUADO'
                  LEFT JOIN catalogo_butacas b ON b.id_butaca = a.id_butaca
                  LEFT JOIN LATERAL (SELECT e.estado, e.enviado_en, e.detalle FROM envio_correo e
                                      WHERE e.id_registro_importacion = r.id_registro_importacion
                                      ORDER BY e.id_envio DESC LIMIT 1) ult ON TRUE
                 WHERE cd.id_evento = @ev AND r.tipo_persona = 'GRADUADO' AND (@solo::int IS NULL OR r.id_registro_importacion = @solo)
                 ORDER BY ec.orden, r.apellido_paterno, r.apellido_materno, r.nombre_pila, r.id_registro_importacion;", c);
            cmd.Parameters.AddWithValue("ev", idEvento);
            cmd.Parameters.AddWithValue("solo", soloId.HasValue ? (object)soloId.Value : DBNull.Value);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
                lista.Add(new FilaGraduado
                {
                    Id = l.GetInt32(0), Nombre = l.GetString(1), NombrePila = l.GetString(2), Carrera = ReglasFront.NombreParaFront(l.GetString(3)),
                    Control = l.IsDBNull(4) ? null : l.GetString(4), CorreoBd = l.IsDBNull(5) ? null : l.GetString(5),
                    Asiento = l.IsDBNull(6) || l.IsDBNull(7) ? null : l.GetString(6).Trim() + l.GetInt32(7).ToString(CultureInfo.InvariantCulture),
                    Invitados = l.GetInt32(8), Prioritarios = l.GetInt32(9),
                    Estado = l.IsDBNull(10) ? null : l.GetString(10), UltimoEnvio = l.IsDBNull(11) ? null : l.GetDateTime(11),
                    Detalle = l.IsDBNull(12) ? null : l.GetString(12), Envios = (int)l.GetInt64(13)
                });
            return lista;
        }

        private static (string? correo, bool generado) CorreoDe(FilaGraduado g, string plantilla)
        {
            if (CorreoValido(g.CorreoBd)) return (g.CorreoBd!.Trim().ToLowerInvariant(), false);
            string? armado = CorreoDesdeControl(plantilla, g.Control);
            return (armado, armado != null);
        }

        private static async Task<(string nombre, DateTime fecha, int minutos)> LeerEventoAsync(NpgsqlConnection c, int idEvento)
        {
            await using var cmd = new NpgsqlCommand("SELECT nombre_evento, fecha_ceremonia, minutos_apertura_acceso FROM evento WHERE id_evento = @ev;", c);
            cmd.Parameters.AddWithValue("ev", idEvento);
            await using var l = await cmd.ExecuteReaderAsync();
            if (!await l.ReadAsync()) throw new ErrorApi("La ceremonia no existe.");
            return (l.GetString(0), l.GetDateTime(1), l.GetInt32(2));
        }

        private static async Task<Dictionary<int, List<BoletoInvitacion>>> LeerBoletosAsync(NpgsqlConnection c, int idEvento)
        {
            var boletos = new Dictionary<int, List<BoletoInvitacion>>();
            await using var cmd = new NpgsqlCommand(@"
                SELECT q.id_registro_importacion, q.tipo_qr::text, q.token_qr, r.invitados_asignados, r.acompanantes_prioritarios
                  FROM codigo_qr q JOIN registro_importacion r ON r.id_registro_importacion = q.id_registro_importacion
                 WHERE q.id_evento = @ev;", c);
            cmd.Parameters.AddWithValue("ev", idEvento);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
            {
                string tipo = l.GetString(1);
                int personas = tipo == "GRADUADO" ? 1 : tipo == "ACOMPANANTES" ? l.GetInt32(3) : l.GetInt32(4);
                if (!boletos.TryGetValue(l.GetInt32(0), out var lista)) boletos[l.GetInt32(0)] = lista = new List<BoletoInvitacion>();
                lista.Add(new BoletoInvitacion { Tipo = tipo, Token = l.GetString(2), Personas = personas });
            }
            return boletos;
        }

        private static DatosInvitacion Datos(FilaGraduado g, (string nombre, DateTime fecha, int minutos) ev, List<BoletoInvitacion> boletos) => new()
        {
            NombreCompleto = g.Nombre, NombrePila = g.NombrePila, Carrera = g.Carrera, NumControl = g.Control, Asiento = g.Asiento,
            Ceremonia = ev.nombre, Fecha = ev.fecha, MinutosApertura = ev.minutos, Boletos = boletos
        };

        private static int IdEvento(string texto) =>
            int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : throw new ErrorApi("La ceremonia no existe.");

        public async Task<ResumenCorreos> DestinatariosAsync(string idEventoTexto)
        {
            int idEvento = IdEvento(idEventoTexto);
            var cfg = await LeerConfiguracionAsync();
            await using var c = await AbrirAsync();
            var res = new ResumenCorreos();
            foreach (var g in await LeerGraduadosAsync(c, idEvento))
            {
                var (correo, generado) = CorreoDe(g, cfg.PlantillaCorreoAlumno);
                string estado = correo == null ? "SIN_CORREO" : g.Estado ?? "PENDIENTE";
                res.Graduados.Add(new DestinatarioCorreo
                {
                    Id = g.Id, Nombre = g.Nombre, Carrera = g.Carrera, NumControl = g.Control, Asiento = g.Asiento,
                    Invitados = g.Invitados, Prioritarios = g.Prioritarios, Correo = correo, CorreoGenerado = generado,
                    Estado = estado, Detalle = g.Detalle, Envios = g.Envios,
                    UltimoEnvio = g.UltimoEnvio?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
                });
            }
            res.Total = res.Graduados.Count;
            res.ConCorreo = res.Graduados.Count(x => x.Correo != null);
            res.Enviados = res.Graduados.Count(x => x.Estado == "ENVIADO");
            res.Errores = res.Graduados.Count(x => x.Estado == "ERROR");
            res.Pendientes = res.Graduados.Count(x => x.Estado == "PENDIENTE");
            return res;
        }

        public async Task<object> CambiarCorreoGraduadoAsync(string idTexto, string? correo)
        {
            int id = int.TryParse(idTexto, out int x) ? x : throw new ErrorApi("Ese graduado no existe.");
            string limpio = (correo ?? "").Trim().ToLowerInvariant();
            if (limpio.Length > 0 && !CorreoValido(limpio)) throw new ErrorApi("Ese correo no tiene un formato válido.");
            await using var c = await AbrirAsync();
            await using var cmd = new NpgsqlCommand(
                "UPDATE registro_importacion SET correo_electronico = @c WHERE id_registro_importacion = @id AND tipo_persona = 'GRADUADO';", c);
            cmd.Parameters.AddWithValue("c", limpio.Length == 0 ? DBNull.Value : limpio);
            cmd.Parameters.AddWithValue("id", id);
            if (await cmd.ExecuteNonQueryAsync() == 0) throw new ErrorApi("Ese graduado no existe.");
            return new { ok = true };
        }

        public async Task<object> VistaPreviaAsync(string idTexto)
        {
            int id = int.TryParse(idTexto, out int x) ? x : throw new ErrorApi("Ese graduado no existe.");
            var cfg = await LeerConfiguracionAsync();
            await using var c = await AbrirAsync();
            int idEvento;
            await using (var cmd = new NpgsqlCommand("SELECT cd.id_evento FROM registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga WHERE r.id_registro_importacion = @id;", c))
            {
                cmd.Parameters.AddWithValue("id", id);
                idEvento = await cmd.ExecuteScalarAsync() is int ev ? ev : throw new ErrorApi("Ese graduado no existe.");
            }
            await _qr.GenerarAsync(idEvento.ToString(CultureInfo.InvariantCulture), null);
            var g = (await LeerGraduadosAsync(c, idEvento, id)).FirstOrDefault() ?? throw new ErrorApi("Ese graduado no existe.");
            var boletos = (await LeerBoletosAsync(c, idEvento)).GetValueOrDefault(id) ?? new List<BoletoInvitacion>();
            var (correo, _) = CorreoDe(g, cfg.PlantillaCorreoAlumno);
            var m = CorreoInvitacion.Construir(Datos(g, await LeerEventoAsync(c, idEvento), boletos), _generadorQr, correo ?? "(sin correo)", imagenesComoDatos: true);
            return new { para = m.Para, asunto = m.Asunto, html = m.Html, remitente = cfg.CorreoRemitente };
        }

        public async Task<object> EnviarPruebaAsync(SolicitudPrueba d)
        {
            string para = (d.Para ?? "").Trim().ToLowerInvariant();
            if (!CorreoValido(para)) throw new ErrorApi("Escribe un correo válido para la prueba.");
            var cfg = await LeerConfiguracionAsync();
            ValidarListo(cfg);

            var datos = new DatosInvitacion
            {
                NombreCompleto = "Nombre de Ejemplo Graduado", NombrePila = "Nombre", Carrera = "Ing. en Sistemas Computacionales",
                NumControl = "00000000", Asiento = "C12", Ceremonia = "Ceremonia de ejemplo", Fecha = _ahora().Date.AddDays(14).AddHours(11),
                MinutosApertura = 30, EsPrueba = true,
                Boletos = new()
                {
                    new BoletoInvitacion { Tipo = "GRADUADO", Token = "PRUEBA-NO-VALIDO-GRADUADO", Personas = 1 },
                    new BoletoInvitacion { Tipo = "ACOMPANANTES", Token = "PRUEBA-NO-VALIDO-INVITADOS", Personas = 3 },
                    new BoletoInvitacion { Tipo = "PRIORITARIO", Token = "PRUEBA-NO-VALIDO-PRIORITARIO", Personas = 1 }
                }
            };
            var m = CorreoInvitacion.Construir(datos, _generadorQr, para);
            SmtpClient? smtp = cfg.Proveedor == "SMTP" ? CrearSmtp(cfg) : null;
            try { await EnviarMensajeAsync(cfg, m, smtp, CancellationToken.None); }
            catch (ErrorFatalCorreo ex) { throw new ErrorApi(ex.Message); }
            catch (ErrorTemporalCorreo ex) { throw new ErrorApi(ex.Message + " Intenta en un minuto."); }
            catch (Exception ex) { throw new ErrorApi("No se pudo enviar la prueba: " + ex.Message); }
            finally { smtp?.Dispose(); }
            return new { ok = true, para };
        }

        private void ValidarListo(ConfiguracionCorreoInfo cfg)
        {
            if (cfg.Proveedor == "SMTP" && (string.IsNullOrEmpty(cfg.SmtpServidor) || string.IsNullOrEmpty(cfg.CorreoRemitente)))
                throw new ErrorApi("Falta configurar el correo de envío (Configuración → Correo de envío).");
            if (cfg.Proveedor == "MICROSOFT" && string.IsNullOrEmpty(cfg.MsIdAplicacion))
                throw new ErrorApi("Falta el Id. de aplicación de Microsoft (Configuración → Correo de envío).");
            if (!cfg.ListoEnEstaComputadora)
                throw new ErrorApi(cfg.EquipoConectado != null && cfg.EquipoConectado != _equipo
                    ? $"El correo se conectó en la computadora «{cfg.EquipoConectado}». Envía desde ahí o vuelve a conectarlo en esta."
                    : "El correo de envío no está conectado en esta computadora (Configuración → Correo de envío).");
        }

        public ProgresoEnvio Progreso()
        {
            lock (_candado)
                return new ProgresoEnvio
                {
                    EnCurso = _progreso.EnCurso, EventoId = _progreso.EventoId, Evento = _progreso.Evento, Total = _progreso.Total,
                    Procesados = _progreso.Procesados, Enviados = _progreso.Enviados, Errores = _progreso.Errores, Actual = _progreso.Actual,
                    Mensaje = _progreso.Mensaje, Detenido = _progreso.Detenido, Inicio = _progreso.Inicio, Fin = _progreso.Fin
                };
        }

        public ProgresoEnvio Detener()
        {
            lock (_candado) _cancelar?.Cancel();
            return Progreso();
        }

        public async Task<ProgresoEnvio> IniciarEnvioAsync(string idEventoTexto, SolicitudEnviarCorreos d, int? idUsuario)
        {
            int idEvento = IdEvento(idEventoTexto);
            var cfg = await LeerConfiguracionAsync();
            ValidarListo(cfg);
            lock (_candado)
                if (_progreso.EnCurso) throw new ErrorApi($"Ya hay un envío en curso ({_progreso.Evento}). Espera a que termine o deténlo.");

            await _qr.GenerarAsync(idEventoTexto, null);

            List<FilaGraduado> graduados;
            (string nombre, DateTime fecha, int minutos) evento;
            await using (var c = await AbrirAsync())
            {
                evento = await LeerEventoAsync(c, idEvento);
                graduados = await LeerGraduadosAsync(c, idEvento);
            }
            string modo = (d.Modo ?? "pendientes").ToLowerInvariant();
            var ids = new HashSet<int>(d.Ids ?? new List<int>());
            var elegidos = graduados.Where(g => modo switch
            {
                "pendientes" => g.Estado != "ENVIADO",
                "errores" => g.Estado == "ERROR",
                "todos" => true,
                "seleccion" => ids.Contains(g.Id),
                _ => throw new ErrorApi("Modo de envío no reconocido.")
            }).ToList();
            if (elegidos.Count == 0)
                throw new ErrorApi(modo == "errores" ? "No hay envíos con error en esta ceremonia." : "No hay graduados por enviar en esta ceremonia.");

            var cancelar = new CancellationTokenSource();
            lock (_candado)
            {
                if (_progreso.EnCurso) throw new ErrorApi("Ya hay un envío en curso.");
                _cancelar = cancelar;
                _progreso = new ProgresoEnvio
                {
                    EnCurso = true, EventoId = idEventoTexto, Evento = evento.nombre, Total = elegidos.Count,
                    Inicio = _ahora().ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    Mensaje = "Preparando el envío…"
                };
            }
            _ = Task.Run(() => TandaAsync(cfg, idEvento, evento, elegidos, idUsuario, cancelar.Token));
            return Progreso();
        }

        private async Task TandaAsync(ConfiguracionCorreoInfo cfg, int idEvento, (string nombre, DateTime fecha, int minutos) evento,
            List<FilaGraduado> elegidos, int? idUsuario, CancellationToken ct)
        {
            SmtpClient? smtp = null;
            string? final = null;
            try
            {
                if (cfg.Proveedor == "SMTP") smtp = CrearSmtp(cfg);
                Dictionary<int, List<BoletoInvitacion>> boletos;
                await using (var c = await AbrirAsync()) boletos = await LeerBoletosAsync(c, idEvento);

                int seguidos = 0;
                for (int i = 0; i < elegidos.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var g = elegidos[i];
                    lock (_candado) _progreso.Actual = g.Nombre;
                    var (correo, _) = CorreoDe(g, cfg.PlantillaCorreoAlumno);

                    string? error = null;
                    if (correo == null) error = "Sin correo: el Excel no lo trae y no hay número de control para armarlo.";
                    else if (!boletos.TryGetValue(g.Id, out var suyos) || suyos.Count == 0) error = "No tiene códigos QR generados.";
                    else
                    {
                        var m = CorreoInvitacion.Construir(Datos(g, evento, suyos), _generadorQr, correo);
                        for (int intento = 1; ; intento++)
                        {
                            try { await EnviarMensajeAsync(cfg, m, smtp, ct); error = null; break; }
                            catch (ErrorTemporalCorreo ex) when (intento < 4)
                            {
                                lock (_candado) _progreso.Mensaje = $"{ex.Message} Reintentando en {(int)ex.Espera.TotalSeconds} s…";
                                await Task.Delay(ex.Espera, ct);
                            }
                            catch (ErrorTemporalCorreo ex) { error = ex.Message; break; }
                            catch (ErrorFatalCorreo) { throw; }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex) { error = ex.Message; break; }
                        }
                    }

                    await RegistrarAsync(idEvento, g.Id, correo ?? "(sin correo)", error, idUsuario);
                    lock (_candado)
                    {
                        _progreso.Procesados++;
                        if (error == null) _progreso.Enviados++; else _progreso.Errores++;
                        _progreso.Mensaje = error == null ? $"Enviado a {correo}" : $"Error con {g.Nombre}: {error}";
                    }
                    seguidos = error == null || correo == null ? 0 : seguidos + 1;
                    if (seguidos >= 5)
                    {
                        final = "Se detuvo el envío: fallaron 5 correos seguidos. Revisa la configuración o la conexión a internet.";
                        break;
                    }
                    if (i < elegidos.Count - 1 && error == null)
                        await Task.Delay(TimeSpan.FromSeconds(cfg.SegundosEntreCorreos), ct);
                }
            }
            catch (OperationCanceledException) { final = "Envío detenido por el usuario."; lock (_candado) _progreso.Detenido = true; }
            catch (ErrorFatalCorreo ex) { final = ex.Message; }
            catch (Exception ex) { final = "El envío se interrumpió: " + ex.Message; }
            finally
            {
                smtp?.Dispose();
                lock (_candado)
                {
                    _progreso.EnCurso = false; _progreso.Actual = null;
                    _progreso.Fin = _ahora().ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                    _progreso.Mensaje = final ?? $"Terminado: {_progreso.Enviados} enviados, {_progreso.Errores} con error.";
                }
            }
        }

        private async Task RegistrarAsync(int idEvento, int idRegistro, string correo, string? error, int? idUsuario)
        {
            await using var c = await AbrirAsync();
            await using (var cmd = new NpgsqlCommand(@"
                INSERT INTO envio_correo (id_evento, id_registro_importacion, correo_destino, estado, detalle, enviado_en, enviado_por)
                VALUES (@ev, @id, @c, @e, @d, @a, @por);", c))
            {
                cmd.Parameters.AddWithValue("ev", idEvento);
                cmd.Parameters.AddWithValue("id", idRegistro);
                cmd.Parameters.AddWithValue("c", correo.Length > 150 ? correo.Substring(0, 150) : correo);
                cmd.Parameters.AddWithValue("e", error == null ? "ENVIADO" : "ERROR");
                cmd.Parameters.AddWithValue("d", error == null ? DBNull.Value : (error.Length > 300 ? error.Substring(0, 300) : error));
                cmd.Parameters.AddWithValue("a", _ahora());
                cmd.Parameters.AddWithValue("por", idUsuario.HasValue ? (object)idUsuario.Value : DBNull.Value);
                await cmd.ExecuteNonQueryAsync();
            }
            if (error == null)
            {
                await using var cmd = new NpgsqlCommand(
                    "UPDATE codigo_qr SET correo_envio = @c, fecha_envio_correo = @a WHERE id_registro_importacion = @id;", c);
                cmd.Parameters.AddWithValue("c", correo);
                cmd.Parameters.AddWithValue("a", _ahora());
                cmd.Parameters.AddWithValue("id", idRegistro);
                await cmd.ExecuteNonQueryAsync();
            }
        }
    }
}