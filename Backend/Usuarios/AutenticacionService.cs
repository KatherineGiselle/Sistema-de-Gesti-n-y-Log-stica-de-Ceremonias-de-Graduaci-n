using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{

    public class SolicitudCrearPrincipal
    {
        public string? NombreUsuario { get; set; }
        public string? NombreCompleto { get; set; }
        public string? Correo { get; set; }
        public string? Contrasena { get; set; }
        public string? Confirmacion { get; set; }
        public string? Saludo { get; set; }
    }

    public class SolicitudLogin
    {
        public string? Usuario { get; set; }
        public string? Contrasena { get; set; }
    }

    public class SolicitudMiCorreo
    {
        public string? Correo { get; set; }
    }

    public class SolicitudMiSaludo
    {
        public string? Saludo { get; set; }
    }

    public class SolicitudContrasena
    {
        public string? Actual { get; set; }
        public string? Nueva { get; set; }
        public string? Confirmacion { get; set; }
    }

    public class SolicitudRecuperar
    {
        public string? Usuario { get; set; }
        public string? Clave { get; set; }
        public string? Nueva { get; set; }
        public string? Confirmacion { get; set; }
    }

    public class SolicitudRegistro
    {
        public string? Codigo { get; set; }
        public string? NombreUsuario { get; set; }
        public string? NombreCompleto { get; set; }
        public string? Correo { get; set; }
        public string? Contrasena { get; set; }
        public string? Confirmacion { get; set; }
        public string? Saludo { get; set; }
    }

    public class SolicitudCrearUsuario
    {
        public string? NombreUsuario { get; set; }
        public string? NombreCompleto { get; set; }
        public string? Correo { get; set; }
        public string? Rol { get; set; }
        public string? ContrasenaTemporal { get; set; }
        public string? Saludo { get; set; }
    }

    public class SolicitudInvitacion
    {
        public string? Rol { get; set; }
        public string? Nota { get; set; }
        public int? Horas { get; set; }
    }

    public class SolicitudActualizarUsuario
    {
        public string? Rol { get; set; }
        public bool? Activo { get; set; }
    }


    public class SesionInfo
    {
        public int Id { get; set; }
        public string Usuario { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string? Correo { get; set; }
        public string Saludo { get; set; } = SaludosUsuario.Neutral;
        public string Bienvenida { get; set; } = "";
        public string Rol { get; set; } = "";
        public bool EsAdministrador { get; set; }
        public bool DebeCambiarContrasena { get; set; }
        public bool Bloqueada { get; set; }
        public int MinutosInactividad { get; set; }
    }

    public class EstadoAutenticacion
    {
        public bool Configurado { get; set; }
        public SesionInfo? Sesion { get; set; }
    }

    public class UsuarioListado
    {
        public int Id { get; set; }
        public string Usuario { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string? Correo { get; set; }
        public string Rol { get; set; } = "";
        public bool Activo { get; set; }
        public bool DebeCambiarContrasena { get; set; }
        public bool Bloqueado { get; set; }
        public string? UltimoAcceso { get; set; }
        public string CreadoEn { get; set; } = "";
        public string? CreadoPor { get; set; }
    }

    public class InvitacionListado
    {
        public int Id { get; set; }
        public string Rol { get; set; } = "";
        public string? Nota { get; set; }
        public string CreadaPor { get; set; } = "";
        public string CreadaEn { get; set; } = "";
        public string VenceEn { get; set; } = "";
        public string Estado { get; set; } = "";
        public string? UsadaPor { get; set; }
    }

    public class RegistroBitacora
    {
        public string Fecha { get; set; } = "";
        public string? Usuario { get; set; }
        public string Accion { get; set; } = "";
        public string? Detalle { get; set; }
        public string? Equipo { get; set; }
    }


    public static class SaludosUsuario
    {
        public const string Bienvenido = "BIENVENIDO";
        public const string Bienvenida = "BIENVENIDA";
        public const string Neutral = "NEUTRAL";

        public static string Validar(string? saludo)
        {
            string s = (saludo ?? "").Trim().ToUpperInvariant();
            if (s.Length == 0) return Neutral;
            if (s is Bienvenido or Bienvenida or Neutral) return s;
            throw new ErrorApi("El saludo debe ser Bienvenido, Bienvenida o neutral.");
        }

        public static string Texto(string? saludo, string? nombreCompleto)
        {
            string nombre = (nombreCompleto ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            string coma = nombre.Length > 0 ? ", " + nombre : "";
            return saludo switch
            {
                Bienvenido => $"¡Bienvenido{coma}!",
                Bienvenida => $"¡Bienvenida{coma}!",
                _ => $"¡Te damos la bienvenida{coma}!"
            };
        }
    }

    public class AutenticacionService
    {
        public const string RolPrincipal = "PRINCIPAL", RolAdministrador = "ADMINISTRADOR", RolOperador = "OPERADOR";
        public const string CodigoSinSesion = "SIN_SESION", CodigoSesionBloqueada = "SESION_BLOQUEADA",
                            CodigoCambiarContrasena = "CAMBIAR_CONTRASENA", CodigoSinPermiso = "SIN_PERMISO";

        private const int Iteraciones = 600_000;
        private const int MaxIntentos = 5;
        private static readonly TimeSpan DuracionBloqueo = TimeSpan.FromMinutes(15);
        public static readonly TimeSpan Inactividad = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan DuracionMaxima = TimeSpan.FromHours(12);

        private readonly string _cadenaConexion;
        private readonly Func<DateTime> _ahora;
        private readonly string _equipo;

        private sealed class Sesion
        {
            public int Id; public string Usuario = ""; public string Nombre = ""; public string Rol = ""; public string? Correo;
            public string Saludo = SaludosUsuario.Neutral;
            public bool DebeCambiar; public bool Bloqueada; public int FallosDesbloqueo;
            public DateTime Inicio; public DateTime UltimaActividad;
        }

        private Sesion? _sesion;
        private readonly object _candado = new();
        private readonly Dictionary<string, (int intentos, DateTime? hasta)> _fallosSinCuenta = new();
        private (int intentos, DateTime? hasta) _fallosInvitacion;

        public AutenticacionService(string cadenaConexion, Func<DateTime>? reloj = null)
        {
            _cadenaConexion = cadenaConexion;
            _ahora = reloj ?? (() => DateTime.Now);
            string equipo = Environment.MachineName;
            _equipo = equipo.Length > 80 ? equipo.Substring(0, 80) : equipo;
        }

        public static string HuellaContrasena(string contrasena)
        {
            byte[] sal = RandomNumberGenerator.GetBytes(16);
            byte[] huella = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(contrasena.Normalize(NormalizationForm.FormC)),
                sal, Iteraciones, HashAlgorithmName.SHA256, 32);
            return $"pbkdf2-sha256${Iteraciones}${Convert.ToBase64String(sal)}${Convert.ToBase64String(huella)}";
        }

        public static bool VerificarContrasena(string contrasena, string guardada)
        {
            string[] partes = guardada.Split('$');
            if (partes.Length != 4 || partes[0] != "pbkdf2-sha256" || !int.TryParse(partes[1], out int vueltas) || vueltas < 1) return false;
            byte[] sal, esperada;
            try { sal = Convert.FromBase64String(partes[2]); esperada = Convert.FromBase64String(partes[3]); }
            catch (FormatException) { return false; }
            byte[] calculada = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(contrasena.Normalize(NormalizationForm.FormC)),
                sal, vueltas, HashAlgorithmName.SHA256, esperada.Length);
            return CryptographicOperations.FixedTimeEquals(calculada, esperada);
        }

        private static readonly Lazy<string> HuellaFalsa = new(() => HuellaContrasena(Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))));

        private static Task<string> HuellaAsync(string contrasena) => Task.Run(() => HuellaContrasena(contrasena));
        private static Task<bool> VerificarAsync(string contrasena, string guardada) => Task.Run(() => VerificarContrasena(contrasena, guardada));

        private static readonly HashSet<string> Comunes = new(StringComparer.OrdinalIgnoreCase)
        {
            "123456789012", "1234567890123", "contraseña123", "contrasena123", "password1234", "password123!",
            "qwertyuiop12", "qwerty123456", "administrador", "administrador1", "admin1234567", "teatro123456",
            "calafornix123", "calafornix2026", "graduacion2026", "graduacion123", "tecnologico123", "itt123456789",
            "tijuana123456", "abcdefghijkl", "abc123abc123", "iloveyou1234", "bienvenido123", "mexico123456",
            "123123123123", "111111111111", "000000000000", "aaaaaaaaaaaa", "passwordpassword", "contraseñacontraseña"
        };

        public static string? ProblemaContrasena(string? contrasena, string? nombreUsuario, string? nombreCompleto)
        {
            if (string.IsNullOrEmpty(contrasena)) return "Escribe una contraseña.";
            if (contrasena.Length < 12) return "La contraseña debe tener al menos 12 caracteres.";
            if (contrasena.Length > 128) return "La contraseña es demasiado larga (máximo 128 caracteres).";
            if (contrasena.Distinct().Count() < 5) return "La contraseña repite demasiado los mismos caracteres.";
            int tipos = (contrasena.Any(char.IsLetter) ? 1 : 0) + (contrasena.Any(char.IsDigit) ? 1 : 0)
                      + (contrasena.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);
            if (tipos < 2) return "Combina al menos dos tipos: letras, números o símbolos.";
            if (Comunes.Contains(contrasena)) return "Esa contraseña es demasiado común. Elige otra.";
            string baja = contrasena.ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(nombreUsuario) && nombreUsuario.Trim().Length >= 3 && baja.Contains(nombreUsuario.Trim().ToLowerInvariant()))
                return "La contraseña no puede contener tu nombre de usuario.";
            foreach (string parte in (nombreCompleto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (parte.Length >= 4 && baja.Contains(parte.ToLowerInvariant()))
                    return "La contraseña no puede contener tu nombre o apellidos.";
            return null;
        }

        private static string ValidarNombreUsuario(string? nombre)
        {
            string limpio = (nombre ?? "").Trim();
            if (!Regex.IsMatch(limpio, @"^[A-Za-z0-9._-]{3,40}$"))
                throw new ErrorApi("El usuario debe tener de 3 a 40 caracteres: letras sin acentos, números, punto, guion o guion bajo (sin espacios).");
            return limpio;
        }

        private static string ValidarNombreCompleto(string? nombre)
        {
            string limpio = ReglasFront.Limpio(nombre);
            if (limpio.Length < 3) throw new ErrorApi("Escribe el nombre completo.");
            if (limpio.Length > 120) throw new ErrorApi("El nombre completo es demasiado largo.");
            return limpio;
        }

        private static void ValidarNueva(string? nueva, string? confirmacion, string? usuario, string? nombre)
        {
            string? problema = ProblemaContrasena(nueva, usuario, nombre);
            if (problema != null) throw new ErrorApi(problema);
            if (nueva != confirmacion) throw new ErrorApi("La confirmación no coincide con la contraseña.");
        }

        private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private static string Aleatorio(int largo, int grupo)
        {
            byte[] azar = RandomNumberGenerator.GetBytes(largo);
            var sb = new StringBuilder();
            for (int i = 0; i < largo; i++)
            {
                if (grupo > 0 && i > 0 && i % grupo == 0) sb.Append('-');
                sb.Append(Alfabeto[azar[i] % 32]);
            }
            return sb.ToString();
        }
        private static string NormalizarCodigo(string? codigo) =>
            new string((codigo ?? "").ToUpperInvariant().Where(c => Alfabeto.Contains(c)).ToArray());
        private static string HuellaCodigo(string codigoNormalizado) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("ITT-INVITACION|" + codigoNormalizado)));

        private static string ContrasenaTemporal()
        {
            return Aleatorio(16, 4) + "!" + RandomNumberGenerator.GetInt32(10, 100).ToString(CultureInfo.InvariantCulture);
        }

        private SesionInfo? InfoSesion()
        {
            lock (_candado)
            {
                if (_sesion == null) return null;
                return new SesionInfo
                {
                    Id = _sesion.Id, Usuario = _sesion.Usuario, Nombre = _sesion.Nombre, Rol = _sesion.Rol, Correo = _sesion.Correo,
                    Saludo = _sesion.Saludo, Bienvenida = SaludosUsuario.Texto(_sesion.Saludo, _sesion.Nombre),
                    EsAdministrador = _sesion.Rol is RolPrincipal or RolAdministrador,
                    DebeCambiarContrasena = _sesion.DebeCambiar, Bloqueada = _sesion.Bloqueada,
                    MinutosInactividad = (int)Inactividad.TotalMinutes
                };
            }
        }

        private void RevisarVencimientos()
        {
            string? accion = null; int? id = null; string? usuario = null;
            lock (_candado)
            {
                if (_sesion == null) return;
                DateTime ahora = _ahora();
                if (ahora - _sesion.Inicio > DuracionMaxima)
                {
                    accion = "SESION_VENCIDA"; id = _sesion.Id; usuario = _sesion.Usuario;
                    _sesion = null;
                }
                else if (!_sesion.Bloqueada && ahora - _sesion.UltimaActividad > Inactividad)
                {
                    accion = "SESION_BLOQUEADA_INACTIVIDAD"; id = _sesion.Id; usuario = _sesion.Usuario;
                    _sesion.Bloqueada = true; _sesion.FallosDesbloqueo = 0;
                }
            }
            if (accion != null) _ = BitacoraSeguraAsync(id, usuario, accion, null);
        }

        public void Exigir(string metodo)
        {
            RevisarVencimientos();
            lock (_candado)
            {
                if (_sesion == null) throw new ErrorApi("Inicia sesión para continuar.", CodigoSinSesion);
                if (_sesion.Bloqueada) throw new ErrorApi("La sesión se bloqueó por inactividad. Escribe tu contraseña para continuar.", CodigoSesionBloqueada);
                if (_sesion.DebeCambiar) throw new ErrorApi("Antes de continuar debes cambiar tu contraseña.", CodigoCambiarContrasena);
                // Solo las acciones del usuario mantienen viva la sesión (las consultas automáticas no).
                if (metodo != "GET") _sesion.UltimaActividad = _ahora();
            }
        }

        public int? IdUsuarioActual() { lock (_candado) return _sesion?.Id; }

        public void ExigirAdministrador()
        {
            lock (_candado)
            {
                if (_sesion == null || !(_sesion.Rol is RolPrincipal or RolAdministrador))
                    throw new ErrorApi("Solo un administrador puede hacer esto.", CodigoSinPermiso);
            }
        }

        public SesionInfo? RegistrarActividad()
        {
            RevisarVencimientos();
            lock (_candado)
            {
                if (_sesion != null && !_sesion.Bloqueada) _sesion.UltimaActividad = _ahora();
            }
            return InfoSesion();
        }

        public async Task<EstadoAutenticacion> EstadoAsync()
        {
            RevisarVencimientos();
            await using var c = await AbrirAsync();
            await using var cmd = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM usuario WHERE rol = 'PRINCIPAL');", c);
            bool configurado = (bool)(await cmd.ExecuteScalarAsync())!;
            return new EstadoAutenticacion { Configurado = configurado, Sesion = configurado ? InfoSesion() : null };
        }

        private void AbrirSesion(int id, string usuario, string nombre, string rol, bool debeCambiar, string? correo = null, string? saludo = null)
        {
            lock (_candado)
            {
                DateTime ahora = _ahora();
                _sesion = new Sesion { Id = id, Usuario = usuario, Nombre = nombre, Rol = rol, Correo = correo, Saludo = saludo ?? SaludosUsuario.Neutral, DebeCambiar = debeCambiar, Inicio = ahora, UltimaActividad = ahora };
            }
        }

        private static string? ValidarCorreoUsuario(string? correo)
        {
            string c = (correo ?? "").Trim().ToLowerInvariant();
            if (c.Length == 0) return null;
            if (!EnvioCorreoService.CorreoValido(c)) throw new ErrorApi("El correo no tiene un formato válido.");
            return c;
        }

        public async Task<SesionInfo> CambiarMiCorreoAsync(SolicitudMiCorreo d)
        {
            Sesion? s;
            lock (_candado) s = _sesion;
            if (s == null || s.Bloqueada) throw new ErrorApi("Inicia sesión para continuar.", CodigoSinSesion);
            string? correo = ValidarCorreoUsuario(d.Correo);
            await using var c = await AbrirAsync();
            await using (var cmd = new NpgsqlCommand("UPDATE usuario SET correo = @c WHERE id_usuario = @id;", c))
            {
                cmd.Parameters.AddWithValue("c", (object?)correo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("id", s.Id);
                await cmd.ExecuteNonQueryAsync();
            }
            lock (_candado) s.Correo = correo;
            return InfoSesion()!;
        }

        public async Task<SesionInfo> CambiarMiSaludoAsync(SolicitudMiSaludo d)
        {
            Sesion? s;
            lock (_candado) s = _sesion;
            if (s == null || s.Bloqueada) throw new ErrorApi("Inicia sesión para continuar.", CodigoSinSesion);
            string saludo = SaludosUsuario.Validar(d.Saludo);
            await using var c = await AbrirAsync();
            await using (var cmd = new NpgsqlCommand("UPDATE usuario SET saludo = @s WHERE id_usuario = @id;", c))
            {
                cmd.Parameters.AddWithValue("s", saludo);
                cmd.Parameters.AddWithValue("id", s.Id);
                await cmd.ExecuteNonQueryAsync();
            }
            lock (_candado) s.Saludo = saludo;
            return InfoSesion()!;
        }

        public async Task<object> CerrarSesionAsync()
        {
            int? id; string? usuario;
            lock (_candado) { id = _sesion?.Id; usuario = _sesion?.Usuario; _sesion = null; }
            if (id != null) await BitacoraSeguraAsync(id, usuario, "CIERRE_SESION", null);
            return new { ok = true };
        }

        public async Task<object> CrearPrincipalAsync(SolicitudCrearPrincipal d)
        {
            string usuario = ValidarNombreUsuario(d.NombreUsuario);
            string nombre = ValidarNombreCompleto(d.NombreCompleto);
            string? correo = ValidarCorreoUsuario(d.Correo);
            string saludo = SaludosUsuario.Validar(d.Saludo);
            ValidarNueva(d.Contrasena, d.Confirmacion, usuario, nombre);

            string clave = Aleatorio(20, 5);                      
            string huella = await HuellaAsync(d.Contrasena!);
            string huellaClave = await HuellaAsync(NormalizarCodigo(clave));

            int id;
            await using (var c = await AbrirAsync())
            {
                await using var tx = await c.BeginTransactionAsync();
                await using (var bloqueo = new NpgsqlCommand("SELECT pg_advisory_xact_lock(80009);", c, tx)) await bloqueo.ExecuteScalarAsync();
                await using (var hay = new NpgsqlCommand("SELECT count(*) FROM usuario;", c, tx))
                    if ((long)(await hay.ExecuteScalarAsync())! > 0)
                        throw new ErrorApi("El sistema ya tiene una cuenta principal. Inicia sesión.");

                await using (var cmd = new NpgsqlCommand(@"
                    INSERT INTO usuario (nombre_usuario, nombre_completo, rol, hash_contrasena, hash_clave_recuperacion, ultimo_acceso, correo, saludo)
                    VALUES (@u, @n, 'PRINCIPAL', @h, @k, @ahora, @correo, @saludo) RETURNING id_usuario;", c, tx))
                {
                    cmd.Parameters.AddWithValue("saludo", saludo);
                    cmd.Parameters.AddWithValue("correo", (object?)correo ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("u", usuario);
                    cmd.Parameters.AddWithValue("n", nombre);
                    cmd.Parameters.AddWithValue("h", huella);
                    cmd.Parameters.AddWithValue("k", huellaClave);
                    cmd.Parameters.AddWithValue("ahora", _ahora());
                    id = (int)(await cmd.ExecuteScalarAsync())!;
                }
                await BitacoraAsync(c, tx, id, usuario, "CONFIGURACION_INICIAL", "Se creó la cuenta principal.");
                await tx.CommitAsync();
            }
            AbrirSesion(id, usuario, nombre, RolPrincipal, false, correo, saludo);
            return new { sesion = InfoSesion(), claveRecuperacion = clave };
        }

        private const string MensajeLoginFallido = "Usuario o contraseña incorrectos.";

        public async Task<SesionInfo> IniciarSesionAsync(SolicitudLogin d)
        {
            string intento = (d.Usuario ?? "").Trim();
            string contrasena = d.Contrasena ?? "";
            if (intento.Length == 0 || contrasena.Length == 0) throw new ErrorApi("Escribe tu usuario y contraseña.");
            if (intento.Length > 40 || contrasena.Length > 128) throw new ErrorApi(MensajeLoginFallido);
            string clave = intento.ToLowerInvariant();
            DateTime ahora = _ahora();

            await using var c = await AbrirAsync();
            var u = await LeerUsuarioAsync(c, null, "lower(nombre_usuario) = @v", clave);

            if (u == null)
            {
                await VerificarAsync(contrasena, HuellaFalsa.Value);
                bool bloqueado;
                lock (_candado)
                {
                    if (_fallosSinCuenta.Count > 2000) _fallosSinCuenta.Clear();   
                    var f = _fallosSinCuenta.GetValueOrDefault(clave);
                    if (f.hasta.HasValue && f.hasta > ahora) bloqueado = true;
                    else
                    {
                        int n = (f.hasta.HasValue ? 0 : f.intentos) + 1;
                        _fallosSinCuenta[clave] = n >= MaxIntentos ? (0, ahora + DuracionBloqueo) : (n, null);
                        bloqueado = false;
                    }
                }
                await BitacoraSeguraAsync(null, intento, "INTENTO_FALLIDO", "Usuario inexistente.");
                await Task.Delay(400);
                if (bloqueado) throw new ErrorApi(MensajeBloqueo(DuracionBloqueo));
                throw new ErrorApi(MensajeLoginFallido);
            }

            if (u.BloqueadoHasta.HasValue && u.BloqueadoHasta > ahora)
            {
                await VerificarAsync(contrasena, HuellaFalsa.Value);
                await BitacoraSeguraAsync(u.Id, u.Usuario, "INTENTO_BLOQUEADO", null);
                throw new ErrorApi(MensajeBloqueo(u.BloqueadoHasta.Value - ahora));
            }

            bool correcta = await VerificarAsync(contrasena, u.Huella);
            if (!correcta || !u.Activo)
            {
                await RegistrarFalloAsync(c, u, ahora, correcta ? "Cuenta desactivada." : null);
                await Task.Delay(400);
                throw new ErrorApi(MensajeLoginFallido);
            }

            await using (var cmd = new NpgsqlCommand(
                "UPDATE usuario SET intentos_fallidos = 0, bloqueado_hasta = NULL, ultimo_acceso = @a WHERE id_usuario = @id;", c))
            {
                cmd.Parameters.AddWithValue("a", ahora);
                cmd.Parameters.AddWithValue("id", u.Id);
                await cmd.ExecuteNonQueryAsync();
            }
            await BitacoraAsync(c, null, u.Id, u.Usuario, "INICIO_SESION", null);
            AbrirSesion(u.Id, u.Usuario, u.Nombre, u.Rol, u.DebeCambiar, u.Correo, u.Saludo);
            return InfoSesion()!;
        }

        private static string MensajeBloqueo(TimeSpan resta)
        {
            int minutos = Math.Max(1, (int)Math.Ceiling(resta.TotalMinutes));
            return $"Demasiados intentos fallidos. Por seguridad, espera {minutos} minuto{(minutos == 1 ? "" : "s")} e intenta de nuevo.";
        }

        private async Task RegistrarFalloAsync(NpgsqlConnection c, UsuarioBd u, DateTime ahora, string? detalle)
        {
            await using var cmd = new NpgsqlCommand(@"
                UPDATE usuario
                   SET intentos_fallidos = CASE WHEN intentos_fallidos + 1 >= @max THEN 0 ELSE intentos_fallidos + 1 END,
                       bloqueado_hasta   = CASE WHEN intentos_fallidos + 1 >= @max THEN @hasta ELSE bloqueado_hasta END
                 WHERE id_usuario = @id
             RETURNING bloqueado_hasta;", c);
            cmd.Parameters.AddWithValue("max", MaxIntentos);
            cmd.Parameters.AddWithValue("hasta", ahora + DuracionBloqueo);
            cmd.Parameters.AddWithValue("id", u.Id);
            object? hasta = await cmd.ExecuteScalarAsync();
            bool seBloqueo = hasta is DateTime h && h > ahora;
            await BitacoraAsync(c, null, u.Id, u.Usuario, seBloqueo ? "CUENTA_BLOQUEADA" : "INTENTO_FALLIDO", detalle);
        }

        public async Task<SesionInfo> DesbloquearAsync(SolicitudLogin d)
        {
            Sesion? s;
            lock (_candado) s = _sesion;
            if (s == null) throw new ErrorApi("Inicia sesión para continuar.", CodigoSinSesion);
            if (!s.Bloqueada) return InfoSesion()!;

            await using var c = await AbrirAsync();
            var u = await LeerUsuarioAsync(c, null, "id_usuario = @v", s.Id);
            bool correcta = u != null && u.Activo && await VerificarAsync(d.Contrasena ?? "", u.Huella);
            if (!correcta)
            {
                bool cerrar;
                lock (_candado) { s.FallosDesbloqueo++; cerrar = s.FallosDesbloqueo >= MaxIntentos; if (cerrar) _sesion = null; }
                if (u != null) await RegistrarFalloAsync(c, u, _ahora(), "Al desbloquear la sesión.");
                await Task.Delay(400);
                if (cerrar) throw new ErrorApi("Demasiados intentos. La sesión se cerró; inicia sesión de nuevo.", CodigoSinSesion);
                throw new ErrorApi("Contraseña incorrecta.");
            }
            lock (_candado) { s.Bloqueada = false; s.FallosDesbloqueo = 0; s.UltimaActividad = _ahora(); }
            await BitacoraAsync(c, null, s.Id, s.Usuario, "DESBLOQUEO", null);
            return InfoSesion()!;
        }

        public async Task<SesionInfo> CambiarContrasenaAsync(SolicitudContrasena d)
        {
            Sesion? s;
            lock (_candado) s = _sesion;
            if (s == null || s.Bloqueada) throw new ErrorApi("Inicia sesión para continuar.", CodigoSinSesion);

            await using var c = await AbrirAsync();
            var u = await LeerUsuarioAsync(c, null, "id_usuario = @v", s.Id) ?? throw new ErrorApi("Tu cuenta ya no existe.", CodigoSinSesion);
            if (!await VerificarAsync(d.Actual ?? "", u.Huella))
            {
                await RegistrarFalloAsync(c, u, _ahora(), "Al cambiar la contraseña.");
                await Task.Delay(400);
                throw new ErrorApi("La contraseña actual no es correcta.");
            }
            ValidarNueva(d.Nueva, d.Confirmacion, u.Usuario, u.Nombre);
            if (d.Nueva == d.Actual) throw new ErrorApi("La nueva contraseña debe ser distinta de la actual.");

            await GuardarContrasenaAsync(c, null, u.Id, await HuellaAsync(d.Nueva!), false);
            await BitacoraAsync(c, null, u.Id, u.Usuario, "CAMBIO_CONTRASENA", null);
            lock (_candado) { s.DebeCambiar = false; s.UltimaActividad = _ahora(); }
            return InfoSesion()!;
        }

        private async Task GuardarContrasenaAsync(NpgsqlConnection c, NpgsqlTransaction? t, int id, string huella, bool debeCambiar)
        {
            await using var cmd = new NpgsqlCommand(@"
                UPDATE usuario SET hash_contrasena = @h, debe_cambiar_contrasena = @d, contrasena_cambiada_en = @a,
                                   intentos_fallidos = 0, bloqueado_hasta = NULL
                 WHERE id_usuario = @id;", c, t);
            cmd.Parameters.AddWithValue("h", huella);
            cmd.Parameters.AddWithValue("d", debeCambiar);
            cmd.Parameters.AddWithValue("a", _ahora());
            cmd.Parameters.AddWithValue("id", id);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<object> RecuperarPrincipalAsync(SolicitudRecuperar d)
        {
            string intento = (d.Usuario ?? "").Trim().ToLowerInvariant();
            DateTime ahora = _ahora();

            await using var c = await AbrirAsync();
            var u = await LeerUsuarioAsync(c, null, "rol = 'PRINCIPAL' AND lower(nombre_usuario) = @v", intento);
            if (u == null || u.HuellaRecuperacion == null)
            {
                await VerificarAsync(NormalizarCodigo(d.Clave), HuellaFalsa.Value);
                await BitacoraSeguraAsync(null, intento, "RECUPERACION_FALLIDA", null);
                await Task.Delay(400);
                throw new ErrorApi("El usuario o la clave de recuperación no son correctos.");
            }
            if (u.BloqueadoHasta.HasValue && u.BloqueadoHasta > ahora)
                throw new ErrorApi(MensajeBloqueo(u.BloqueadoHasta.Value - ahora));
            if (!await VerificarAsync(NormalizarCodigo(d.Clave), u.HuellaRecuperacion))
            {
                await RegistrarFalloAsync(c, u, ahora, "Clave de recuperación incorrecta.");
                await Task.Delay(400);
                throw new ErrorApi("El usuario o la clave de recuperación no son correctos.");
            }
            ValidarNueva(d.Nueva, d.Confirmacion, u.Usuario, u.Nombre);

            string nuevaClave = Aleatorio(20, 5);
            string huellaContrasena = await HuellaAsync(d.Nueva!);
            string huellaClave = await HuellaAsync(NormalizarCodigo(nuevaClave));
            await using (var tx = await c.BeginTransactionAsync())
            {
                await GuardarContrasenaAsync(c, tx, u.Id, huellaContrasena, false);
                await using (var cmd = new NpgsqlCommand("UPDATE usuario SET hash_clave_recuperacion = @k, ultimo_acceso = @a WHERE id_usuario = @id;", c, tx))
                {
                    cmd.Parameters.AddWithValue("k", huellaClave);
                    cmd.Parameters.AddWithValue("a", ahora);
                    cmd.Parameters.AddWithValue("id", u.Id);
                    await cmd.ExecuteNonQueryAsync();
                }
                await BitacoraAsync(c, tx, u.Id, u.Usuario, "RECUPERACION", "Contraseña restablecida con la clave de recuperación; se generó una clave nueva.");
                await tx.CommitAsync();
            }
            AbrirSesion(u.Id, u.Usuario, u.Nombre, u.Rol, false, u.Correo, u.Saludo);
            return new { sesion = InfoSesion(), claveRecuperacion = nuevaClave };
        }

        public async Task<object> NuevaClaveRecuperacionAsync(SolicitudLogin d)
        {
            Sesion? s;
            lock (_candado) s = _sesion;
            if (s == null || s.Rol != RolPrincipal) throw new ErrorApi("Solo la cuenta principal tiene clave de recuperación.", CodigoSinPermiso);
            await using var c = await AbrirAsync();
            var u = await LeerUsuarioAsync(c, null, "id_usuario = @v", s.Id) ?? throw new ErrorApi("Tu cuenta ya no existe.", CodigoSinSesion);
            if (!await VerificarAsync(d.Contrasena ?? "", u.Huella))
            {
                await RegistrarFalloAsync(c, u, _ahora(), "Al generar clave de recuperación.");
                throw new ErrorApi("La contraseña no es correcta.");
            }
            string clave = Aleatorio(20, 5);
            await using (var cmd = new NpgsqlCommand("UPDATE usuario SET hash_clave_recuperacion = @k WHERE id_usuario = @id;", c))
            {
                cmd.Parameters.AddWithValue("k", await HuellaAsync(NormalizarCodigo(clave)));
                cmd.Parameters.AddWithValue("id", u.Id);
                await cmd.ExecuteNonQueryAsync();
            }
            await BitacoraAsync(c, null, u.Id, u.Usuario, "CLAVE_RECUPERACION_NUEVA", null);
            return new { claveRecuperacion = clave };
        }

        public async Task<SesionInfo> RegistrarConInvitacionAsync(SolicitudRegistro d)
        {
            DateTime ahora = _ahora();
            lock (_candado)
            {
                if (_fallosInvitacion.hasta.HasValue && _fallosInvitacion.hasta > ahora)
                    throw new ErrorApi(MensajeBloqueo(_fallosInvitacion.hasta.Value - ahora));
            }
            string usuario = ValidarNombreUsuario(d.NombreUsuario);
            string nombre = ValidarNombreCompleto(d.NombreCompleto);
            string? correo = ValidarCorreoUsuario(d.Correo);
            string saludo = SaludosUsuario.Validar(d.Saludo);
            ValidarNueva(d.Contrasena, d.Confirmacion, usuario, nombre);
            string huellaCodigo = HuellaCodigo(NormalizarCodigo(d.Codigo));
            string huella = await HuellaAsync(d.Contrasena!);

            await using var c = await AbrirAsync();
            await using var tx = await c.BeginTransactionAsync();

            int idInvitacion; string rol;
            await using (var cmd = new NpgsqlCommand(@"
                SELECT id_invitacion, rol FROM invitacion_usuario
                 WHERE hash_codigo = @h AND usada_en IS NULL AND NOT revocada AND vence_en > @a
                 FOR UPDATE;", c, tx))
            {
                cmd.Parameters.AddWithValue("h", huellaCodigo);
                cmd.Parameters.AddWithValue("a", ahora);
                await using var l = await cmd.ExecuteReaderAsync();
                if (!await l.ReadAsync())
                {
                    await l.CloseAsync();
                    await tx.RollbackAsync();
                    lock (_candado)
                    {
                        int n = (_fallosInvitacion.hasta.HasValue ? 0 : _fallosInvitacion.intentos) + 1;
                        _fallosInvitacion = n >= MaxIntentos ? (0, ahora + DuracionBloqueo) : (n, null);
                    }
                    await BitacoraSeguraAsync(null, usuario, "INVITACION_INVALIDA", null);
                    await Task.Delay(400);
                    throw new ErrorApi("El código de invitación no es válido, ya se usó o ya venció. Pide uno nuevo a un administrador.");
                }
                idInvitacion = l.GetInt32(0); rol = l.GetString(1);
            }

            int id = await InsertarUsuarioAsync(c, tx, usuario, nombre, rol, huella, false, null, correo, saludo);
            await using (var cmd = new NpgsqlCommand("UPDATE invitacion_usuario SET usada_en = @a, usada_por = @u WHERE id_invitacion = @i;", c, tx))
            {
                cmd.Parameters.AddWithValue("a", ahora);
                cmd.Parameters.AddWithValue("u", id);
                cmd.Parameters.AddWithValue("i", idInvitacion);
                await cmd.ExecuteNonQueryAsync();
            }
            await BitacoraAsync(c, tx, id, usuario, "USUARIO_REGISTRADO_INVITACION", $"Rol {rol}.");
            await tx.CommitAsync();
            lock (_candado) _fallosInvitacion = (0, null);
            AbrirSesion(id, usuario, nombre, rol, false, correo, saludo);
            return InfoSesion()!;
        }

        private async Task<int> InsertarUsuarioAsync(NpgsqlConnection c, NpgsqlTransaction t, string usuario, string nombre, string rol, string huella, bool debeCambiar, int? creadoPor, string? correo = null, string saludo = SaludosUsuario.Neutral)
        {
            await using (var existe = new NpgsqlCommand("SELECT 1 FROM usuario WHERE lower(nombre_usuario) = lower(@u);", c, t))
            {
                existe.Parameters.AddWithValue("u", usuario);
                if (await existe.ExecuteScalarAsync() != null) throw new ErrorApi("Ese nombre de usuario ya está ocupado. Elige otro.");
            }
            await using var cmd = new NpgsqlCommand(@"
                INSERT INTO usuario (nombre_usuario, nombre_completo, rol, hash_contrasena, debe_cambiar_contrasena, creado_por, creado_en, contrasena_cambiada_en, correo, saludo)
                VALUES (@u, @n, @r, @h, @d, @por, @a, @a, @correo, @saludo) RETURNING id_usuario;", c, t);
            cmd.Parameters.AddWithValue("saludo", saludo);
            cmd.Parameters.AddWithValue("correo", (object?)correo ?? DBNull.Value);
            cmd.Parameters.AddWithValue("u", usuario);
            cmd.Parameters.AddWithValue("n", nombre);
            cmd.Parameters.AddWithValue("r", rol);
            cmd.Parameters.AddWithValue("h", huella);
            cmd.Parameters.AddWithValue("d", debeCambiar);
            cmd.Parameters.AddWithValue("por", creadoPor.HasValue ? (object)creadoPor.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("a", _ahora());
            return (int)(await cmd.ExecuteScalarAsync())!;
        }

        private (int id, string usuario) Administrador()
        {
            ExigirAdministrador();
            lock (_candado) return (_sesion!.Id, _sesion.Usuario);
        }

        private static string ValidarRolAsignable(string? rol)
        {
            string r = (rol ?? "").Trim().ToUpperInvariant();
            if (r != RolAdministrador && r != RolOperador) throw new ErrorApi("El rol debe ser Administrador u Operador.");
            return r;
        }

        public async Task<List<UsuarioListado>> ListarUsuariosAsync()
        {
            Administrador();
            var lista = new List<UsuarioListado>();
            DateTime ahora = _ahora();
            await using var c = await AbrirAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT u.id_usuario, u.nombre_usuario, u.nombre_completo, u.rol, u.activo, u.debe_cambiar_contrasena,
                       u.bloqueado_hasta, u.ultimo_acceso, u.creado_en, p.nombre_usuario, u.correo
                  FROM usuario u LEFT JOIN usuario p ON p.id_usuario = u.creado_por
                 ORDER BY CASE u.rol WHEN 'PRINCIPAL' THEN 0 WHEN 'ADMINISTRADOR' THEN 1 ELSE 2 END, lower(u.nombre_usuario);", c);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
                lista.Add(new UsuarioListado
                {
                    Id = l.GetInt32(0), Usuario = l.GetString(1), Nombre = l.GetString(2), Rol = l.GetString(3),
                    Activo = l.GetBoolean(4), DebeCambiarContrasena = l.GetBoolean(5),
                    Bloqueado = !l.IsDBNull(6) && l.GetDateTime(6) > ahora,
                    UltimoAcceso = l.IsDBNull(7) ? null : l.GetDateTime(7).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    CreadoEn = l.GetDateTime(8).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    CreadoPor = l.IsDBNull(9) ? null : l.GetString(9),
                    Correo = l.IsDBNull(10) ? null : l.GetString(10)
                });
            return lista;
        }

        public async Task<object> CrearUsuarioAsync(SolicitudCrearUsuario d)
        {
            var admin = Administrador();
            string usuario = ValidarNombreUsuario(d.NombreUsuario);
            string nombre = ValidarNombreCompleto(d.NombreCompleto);
            string rol = ValidarRolAsignable(d.Rol);
            string? correo = ValidarCorreoUsuario(d.Correo);
            string temporal = string.IsNullOrEmpty(d.ContrasenaTemporal) ? ContrasenaTemporal() : d.ContrasenaTemporal;
            string? problema = ProblemaContrasena(temporal, usuario, nombre);
            if (problema != null) throw new ErrorApi("Contraseña temporal: " + problema);
            string huella = await HuellaAsync(temporal);

            await using var c = await AbrirAsync();
            await using var tx = await c.BeginTransactionAsync();
            int id = await InsertarUsuarioAsync(c, tx, usuario, nombre, rol, huella, true, admin.id, correo, SaludosUsuario.Validar(d.Saludo));
            await BitacoraAsync(c, tx, admin.id, admin.usuario, "USUARIO_CREADO", $"{usuario} ({rol}) con contraseña temporal.");
            await tx.CommitAsync();
            return new { id, usuario, rol, contrasenaTemporal = temporal };
        }

        public async Task<object> ActualizarUsuarioAsync(string idTexto, SolicitudActualizarUsuario d)
        {
            var admin = Administrador();
            int id = int.TryParse(idTexto, out int x) ? x : throw new ErrorApi("Ese usuario no existe.");
            if (id == admin.id) throw new ErrorApi("No puedes cambiar tu propio rol ni desactivar tu propia cuenta.");

            await using var c = await AbrirAsync();
            var u = await LeerUsuarioAsync(c, null, "id_usuario = @v", id) ?? throw new ErrorApi("Ese usuario no existe.");
            if (u.Rol == RolPrincipal) throw new ErrorApi("La cuenta principal solo la puede modificar su dueña.");

            string rol = d.Rol == null ? u.Rol : ValidarRolAsignable(d.Rol);
            bool activo = d.Activo ?? u.Activo;
            await using (var cmd = new NpgsqlCommand("UPDATE usuario SET rol = @r, activo = @a WHERE id_usuario = @id;", c))
            {
                cmd.Parameters.AddWithValue("r", rol);
                cmd.Parameters.AddWithValue("a", activo);
                cmd.Parameters.AddWithValue("id", id);
                await cmd.ExecuteNonQueryAsync();
            }
            var cambios = new List<string>();
            if (rol != u.Rol) cambios.Add($"rol {u.Rol} → {rol}");
            if (activo != u.Activo) cambios.Add(activo ? "reactivado" : "desactivado");
            await BitacoraAsync(c, null, admin.id, admin.usuario, "USUARIO_ACTUALIZADO", $"{u.Usuario}: {(cambios.Count == 0 ? "sin cambios" : string.Join(", ", cambios))}.");
            return new { ok = true };
        }

        public async Task<object> RestablecerContrasenaAsync(string idTexto)
        {
            var admin = Administrador();
            int id = int.TryParse(idTexto, out int x) ? x : throw new ErrorApi("Ese usuario no existe.");
            if (id == admin.id) throw new ErrorApi("Para tu propia cuenta usa “Cambiar mi contraseña”.");

            await using var c = await AbrirAsync();
            var u = await LeerUsuarioAsync(c, null, "id_usuario = @v", id) ?? throw new ErrorApi("Ese usuario no existe.");
            if (u.Rol == RolPrincipal) throw new ErrorApi("La contraseña de la cuenta principal solo la puede cambiar su dueña (o con su clave de recuperación).");

            string temporal = ContrasenaTemporal();
            await GuardarContrasenaAsync(c, null, id, await HuellaAsync(temporal), true);
            await BitacoraAsync(c, null, admin.id, admin.usuario, "CONTRASENA_RESTABLECIDA", $"{u.Usuario}: contraseña temporal nueva.");
            return new { usuario = u.Usuario, contrasenaTemporal = temporal };
        }

        public async Task<object> CrearInvitacionAsync(SolicitudInvitacion d)
        {
            var admin = Administrador();
            string rol = ValidarRolAsignable(d.Rol);
            int horas = Math.Clamp(d.Horas ?? 48, 1, 24 * 7);
            string nota = ReglasFront.Limpio(d.Nota);
            if (nota.Length > 120) nota = nota.Substring(0, 120);
            string codigo = Aleatorio(12, 4);                       
            DateTime vence = _ahora().AddHours(horas);

            await using var c = await AbrirAsync();
            await using (var cmd = new NpgsqlCommand(@"
                INSERT INTO invitacion_usuario (hash_codigo, rol, nota, creada_por, creada_en, vence_en)
                VALUES (@h, @r, @n, @por, @a, @v);", c))
            {
                cmd.Parameters.AddWithValue("h", HuellaCodigo(NormalizarCodigo(codigo)));
                cmd.Parameters.AddWithValue("r", rol);
                cmd.Parameters.AddWithValue("n", nota.Length == 0 ? DBNull.Value : nota);
                cmd.Parameters.AddWithValue("por", admin.id);
                cmd.Parameters.AddWithValue("a", _ahora());
                cmd.Parameters.AddWithValue("v", vence);
                await cmd.ExecuteNonQueryAsync();
            }
            await BitacoraAsync(c, null, admin.id, admin.usuario, "INVITACION_CREADA", $"Rol {rol}, vence en {horas} h{(nota.Length > 0 ? " · " + nota : "")}.");
            return new { codigo, rol, venceEn = vence.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) };
        }

        public async Task<List<InvitacionListado>> ListarInvitacionesAsync()
        {
            Administrador();
            var lista = new List<InvitacionListado>();
            DateTime ahora = _ahora();
            await using var c = await AbrirAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT i.id_invitacion, i.rol, i.nota, p.nombre_usuario, i.creada_en, i.vence_en, i.usada_en, i.revocada, u.nombre_usuario
                  FROM invitacion_usuario i
                  JOIN usuario p ON p.id_usuario = i.creada_por
                  LEFT JOIN usuario u ON u.id_usuario = i.usada_por
                 ORDER BY i.id_invitacion DESC LIMIT 100;", c);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
            {
                DateTime vence = l.GetDateTime(5);
                string estado = !l.IsDBNull(6) ? "usada" : l.GetBoolean(7) ? "revocada" : vence <= ahora ? "vencida" : "vigente";
                lista.Add(new InvitacionListado
                {
                    Id = l.GetInt32(0), Rol = l.GetString(1), Nota = l.IsDBNull(2) ? null : l.GetString(2), CreadaPor = l.GetString(3),
                    CreadaEn = l.GetDateTime(4).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    VenceEn = vence.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    Estado = estado, UsadaPor = l.IsDBNull(8) ? null : l.GetString(8)
                });
            }
            return lista;
        }

        public async Task<object> RevocarInvitacionAsync(string idTexto)
        {
            var admin = Administrador();
            int id = int.TryParse(idTexto, out int x) ? x : throw new ErrorApi("Esa invitación no existe.");
            await using var c = await AbrirAsync();
            await using (var cmd = new NpgsqlCommand("UPDATE invitacion_usuario SET revocada = TRUE WHERE id_invitacion = @id AND usada_en IS NULL;", c))
            {
                cmd.Parameters.AddWithValue("id", id);
                if (await cmd.ExecuteNonQueryAsync() == 0) throw new ErrorApi("Esa invitación no existe o ya se usó.");
            }
            await BitacoraAsync(c, null, admin.id, admin.usuario, "INVITACION_REVOCADA", $"Invitación #{id}.");
            return new { ok = true };
        }

        public async Task<List<RegistroBitacora>> BitacoraAsync(int limite)
        {
            Administrador();
            limite = Math.Clamp(limite, 1, 1000);
            var lista = new List<RegistroBitacora>();
            await using var c = await AbrirAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT b.fecha, COALESCE(u.nombre_usuario, b.nombre_usuario_intentado), b.accion, b.detalle, b.equipo
                  FROM bitacora_seguridad b LEFT JOIN usuario u ON u.id_usuario = b.id_usuario
                 ORDER BY b.id_bitacora DESC LIMIT @l;", c);
            cmd.Parameters.AddWithValue("l", limite);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
                lista.Add(new RegistroBitacora
                {
                    Fecha = l.GetDateTime(0).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    Usuario = l.IsDBNull(1) ? null : l.GetString(1), Accion = l.GetString(2),
                    Detalle = l.IsDBNull(3) ? null : l.GetString(3), Equipo = l.IsDBNull(4) ? null : l.GetString(4)
                });
            return lista;
        }

        private async Task<NpgsqlConnection> AbrirAsync()
        {
            var c = new NpgsqlConnection(_cadenaConexion);
            await c.OpenAsync();
            return c;
        }

        private sealed class UsuarioBd
        {
            public int Id; public string Usuario = ""; public string Nombre = ""; public string Rol = "";
            public string Huella = ""; public string? HuellaRecuperacion; public bool Activo; public bool DebeCambiar;
            public DateTime? BloqueadoHasta; public string? Correo; public string Saludo = SaludosUsuario.Neutral;
        }

        private static async Task<UsuarioBd?> LeerUsuarioAsync(NpgsqlConnection c, NpgsqlTransaction? t, string condicion, object valor)
        {
            await using var cmd = new NpgsqlCommand($@"
                SELECT id_usuario, nombre_usuario, nombre_completo, rol, hash_contrasena, hash_clave_recuperacion,
                       activo, debe_cambiar_contrasena, bloqueado_hasta, correo, saludo
                  FROM usuario WHERE {condicion};", c, t);
            cmd.Parameters.AddWithValue("v", valor);
            await using var l = await cmd.ExecuteReaderAsync();
            if (!await l.ReadAsync()) return null;
            return new UsuarioBd
            {
                Id = l.GetInt32(0), Usuario = l.GetString(1), Nombre = l.GetString(2), Rol = l.GetString(3),
                Huella = l.GetString(4), HuellaRecuperacion = l.IsDBNull(5) ? null : l.GetString(5),
                Activo = l.GetBoolean(6), DebeCambiar = l.GetBoolean(7),
                BloqueadoHasta = l.IsDBNull(8) ? null : l.GetDateTime(8),
                Correo = l.IsDBNull(9) ? null : l.GetString(9),
                Saludo = l.IsDBNull(10) ? SaludosUsuario.Neutral : l.GetString(10)
            };
        }

        private async Task BitacoraAsync(NpgsqlConnection c, NpgsqlTransaction? t, int? idUsuario, string? usuario, string accion, string? detalle)
        {
            await using var cmd = new NpgsqlCommand(@"
                INSERT INTO bitacora_seguridad (fecha, id_usuario, nombre_usuario_intentado, accion, detalle, equipo)
                VALUES (@f, @id, @u, @a, @d, @e);", c, t);
            cmd.Parameters.AddWithValue("f", _ahora());
            cmd.Parameters.AddWithValue("id", idUsuario.HasValue ? (object)idUsuario.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("u", usuario == null ? DBNull.Value : (usuario.Length > 40 ? usuario.Substring(0, 40) : usuario));
            cmd.Parameters.AddWithValue("a", accion);
            cmd.Parameters.AddWithValue("d", detalle == null ? DBNull.Value : (detalle.Length > 250 ? detalle.Substring(0, 250) : detalle));
            cmd.Parameters.AddWithValue("e", _equipo);
            await cmd.ExecuteNonQueryAsync();
        }

        public Task RegistrarAccionAsync(string accion, string? detalle)
        {
            int? id; string? usuario;
            lock (_candado) { id = _sesion?.Id; usuario = _sesion?.Usuario; }
            return BitacoraSeguraAsync(id, usuario, accion, detalle);
        }

        private async Task BitacoraSeguraAsync(int? idUsuario, string? usuario, string accion, string? detalle)
        {
            try
            {
                await using var c = await AbrirAsync();
                await BitacoraAsync(c, null, idUsuario, usuario, accion, detalle);
            }
            catch (Exception) { /* la bitácora nunca debe impedir trabajar */ }
        }
    }
}