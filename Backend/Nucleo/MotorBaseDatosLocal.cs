using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public sealed class MotorBaseDatosLocal
    {
        public const string NombreBase = "Teatro_calafornix";
        private const string Superusuario = "postgres";
        private const string SecretoClave = "pg_local_clave";
        private const int PuertoInicial = 55432;

        private readonly string _bin;
        private readonly string _migraciones;
        private readonly string _carpetaUsuario;
        private readonly string _datos;
        private readonly string _log;
        private readonly string _archivoPuerto;
        private readonly IAlmacenSecretos _secretos;
        private string _clave = "";

        public int Puerto { get; private set; }
        public string CarpetaDatos => _datos;
        public string ArchivoLog => _log;

        public MotorBaseDatosLocal(string? carpetaPrograma = null, string? carpetaUsuario = null, IAlmacenSecretos? secretos = null)
        {
            carpetaPrograma ??= AppContext.BaseDirectory;
            _carpetaUsuario = carpetaUsuario ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalaFornixAforo");
            _bin = Path.Combine(carpetaPrograma, "Motor", "postgresql", "bin");
            _migraciones = Path.Combine(carpetaPrograma, "BaseDeDatos", "Migraciones");
            _datos = Path.Combine(_carpetaUsuario, "pgdata");
            _log = Path.Combine(_carpetaUsuario, "pg_servidor.log");
            _archivoPuerto = Path.Combine(_carpetaUsuario, "pg_local.json");
            _secretos = secretos ?? new AlmacenSecretosWindows();
        }

        public static bool Disponible(string? carpetaPrograma = null) =>
            File.Exists(Path.Combine(carpetaPrograma ?? AppContext.BaseDirectory, "Motor", "postgresql", "bin", Exe("pg_ctl")));

        public string CadenaConexion(string baseDeDatos = NombreBase) => new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = Puerto,
            Database = baseDeDatos,
            Username = Superusuario,
            Password = _clave,
            Timeout = 10
        }.ConnectionString;

        public async Task<string> IniciarAsync(IProgress<string>? avance = null)
        {
            if (!File.Exists(Binario("pg_ctl")))
                throw new InvalidOperationException(
                    "No se encontró la base de datos integrada (carpeta Motor\\postgresql junto al programa).\n" +
                    "Vuelve a instalar el programa, o crea conexion.json para usar un PostgreSQL instalado aparte.");

            Directory.CreateDirectory(_carpetaUsuario);
            bool primeraVez = !File.Exists(Path.Combine(_datos, "PG_VERSION"));

            if (primeraVez)
            {
                avance?.Report("Preparando la base de datos por primera vez (puede tardar un minuto)…");
                if (Directory.Exists(_datos)) Directory.Delete(_datos, recursive: true);

                _clave = GenerarClave();
                string archivoClave = Path.Combine(_carpetaUsuario, "clave_" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(archivoClave, _clave);
                try
                {
                    await EjecutarAsync("initdb",
                        $"-D \"{_datos}\" -U {Superusuario} -A scram-sha-256 -E UTF8 --pwfile=\"{archivoClave}\"",
                        TimeSpan.FromMinutes(3));
                }
                finally
                {
                    File.Delete(archivoClave);
                }
                _secretos.Guardar(SecretoClave, _clave);   
            }
            else
            {
                _clave = _secretos.Leer(SecretoClave) ?? "";
                if (_clave.Length == 0)
                    throw new InvalidOperationException(
                        "La base de datos de esta computadora existe, pero su clave no se puede leer con esta cuenta de Windows.\n" +
                        "Abre el programa con la misma cuenta de Windows con la que se instaló.\n\n" +
                        "Carpeta de datos: " + _datos);
            }

            int? puertoActivo = await PuertoSiEstaCorriendoAsync();
            if (puertoActivo != null)
            {
                Puerto = puertoActivo.Value;  
            }
            else
            {
                avance?.Report("Iniciando la base de datos…");
                Puerto = ElegirPuerto();
                await IniciarServidorAsync();
            }

            await CrearBaseSiFaltaAsync();
            await AplicarMigracionesAsync(avance);
            return CadenaConexion();
        }

        public void Detener()
        {
            try
            {
                if (!Directory.Exists(_datos)) return;
                Task.Run(() => EjecutarAsync("pg_ctl", $"stop -D \"{_datos}\" -m fast -w -t 30", TimeSpan.FromSeconds(40), lanzarSiFalla: false))
                    .GetAwaiter().GetResult();
            }
            catch { /* al cerrar no importa */ }
        }

        private async Task IniciarServidorAsync()
        {
            var inicio = new ProcessStartInfo
            {
                FileName = Binario("pg_ctl"),
                Arguments = $"start -D \"{_datos}\" -w -t 60 -l \"{_log}\" -o \"-p {Puerto} -c listen_addresses=127.0.0.1\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = _carpetaUsuario
            };
            using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se pudo ejecutar pg_ctl.");
            var espera = proceso.WaitForExitAsync();
            if (await Task.WhenAny(espera, Task.Delay(TimeSpan.FromSeconds(90))) != espera)
            {
                try { proceso.Kill(true); } catch { }
                throw new InvalidOperationException("La base de datos tardó demasiado en iniciar.\n\n" + UltimasLineasLog());
            }
            if (proceso.ExitCode != 0)
                throw new InvalidOperationException("No se pudo iniciar la base de datos integrada.\n\n" + UltimasLineasLog());
            GuardarPuerto(Puerto);
        }

        private async Task<int?> PuertoSiEstaCorriendoAsync()
        {
            var (codigo, _) = await EjecutarAsync("pg_ctl", $"status -D \"{_datos}\"", TimeSpan.FromSeconds(20), lanzarSiFalla: false);
            if (codigo != 0) return null;
            try
            {
                string[] lineas = File.ReadAllLines(Path.Combine(_datos, "postmaster.pid"));
                return lineas.Length > 3 && int.TryParse(lineas[3].Trim(), out int p) ? p : null;
            }
            catch (IOException) { return null; }
        }

        private int ElegirPuerto()
        {
            int guardado = LeerPuertoGuardado() ?? PuertoInicial;
            if (PuertoLibre(guardado)) return guardado;
            for (int p = PuertoInicial; p < PuertoInicial + 200; p++)
                if (PuertoLibre(p)) return p;
            throw new InvalidOperationException("No hay un puerto libre para la base de datos integrada (55432–55631).");
        }

        private static bool PuertoLibre(int puerto)
        {
            try
            {
                var prueba = new TcpListener(IPAddress.Loopback, puerto);
                prueba.Start();
                prueba.Stop();
                return true;
            }
            catch (SocketException) { return false; }
        }

        private int? LeerPuertoGuardado()
        {
            try
            {
                if (!File.Exists(_archivoPuerto)) return null;
                using var doc = JsonDocument.Parse(File.ReadAllText(_archivoPuerto));
                return doc.RootElement.TryGetProperty("Puerto", out var p) && p.TryGetInt32(out int n) ? n : null;
            }
            catch { return null; }
        }

        private void GuardarPuerto(int puerto) =>
            File.WriteAllText(_archivoPuerto, JsonSerializer.Serialize(new { Puerto = puerto }));

        private async Task CrearBaseSiFaltaAsync()
        {
            await using var conexion = new NpgsqlConnection(CadenaConexion("postgres"));
            await conexion.OpenAsync();
            await using (var existe = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @n;", conexion))
            {
                existe.Parameters.AddWithValue("n", NombreBase);
                if (await existe.ExecuteScalarAsync() != null) return;
            }
            await using var crear = new NpgsqlCommand($"CREATE DATABASE \"{NombreBase}\" ENCODING 'UTF8';", conexion);
            await crear.ExecuteNonQueryAsync();
        }

        private async Task AplicarMigracionesAsync(IProgress<string>? avance)
        {
            if (!Directory.Exists(_migraciones))
                throw new InvalidOperationException("No se encontraron los scripts de la base de datos en:\n" + _migraciones);

            var aplicadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var conexion = new NpgsqlConnection(CadenaConexion()))
            {
                await conexion.OpenAsync();
                await using (var crear = new NpgsqlCommand(@"
                    CREATE TABLE IF NOT EXISTS migracion_aplicada (
                        nombre      VARCHAR(200) PRIMARY KEY,
                        aplicada_en TIMESTAMP NOT NULL DEFAULT now());", conexion))
                    await crear.ExecuteNonQueryAsync();
                await using var leer = new NpgsqlCommand("SELECT nombre FROM migracion_aplicada;", conexion);
                await using var lector = await leer.ExecuteReaderAsync();
                while (await lector.ReadAsync()) aplicadas.Add(lector.GetString(0));
            }

            var pendientes = Directory.GetFiles(_migraciones, "*.sql")
                                      .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                                      .Where(f => !aplicadas.Contains(Path.GetFileName(f)))
                                      .ToList();
            int n = 0;
            foreach (string archivo in pendientes)
            {
                n++;
                string nombre = Path.GetFileName(archivo);
                avance?.Report($"Actualizando la base de datos ({n} de {pendientes.Count})…");

                var (codigo, salida) = await EjecutarAsync("psql",
                    $"-X -q -w -h 127.0.0.1 -p {Puerto} -U {Superusuario} -d {NombreBase} -v ON_ERROR_STOP=1 -f \"{archivo}\"",
                    TimeSpan.FromMinutes(5), lanzarSiFalla: false);
                if (codigo != 0)
                    throw new InvalidOperationException($"Falló el script {nombre} de la base de datos:\n\n{Recortar(salida, 1500)}");

                await using var conexion = new NpgsqlConnection(CadenaConexion());
                await conexion.OpenAsync();
                await using var anotar = new NpgsqlCommand("INSERT INTO migracion_aplicada (nombre) VALUES (@n);", conexion);
                anotar.Parameters.AddWithValue("n", nombre);
                await anotar.ExecuteNonQueryAsync();
            }
        }

        private static string Exe(string nombre) => OperatingSystem.IsWindows() ? nombre + ".exe" : nombre;
        private string Binario(string nombre) => Path.Combine(_bin, Exe(nombre));

        private async Task<(int codigo, string salida)> EjecutarAsync(string programa, string argumentos, TimeSpan limite, bool lanzarSiFalla = true)
        {
            var info = new ProcessStartInfo
            {
                FileName = Binario(programa),
                Arguments = argumentos,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = _carpetaUsuario
            };
            info.Environment["PGPASSWORD"] = _clave;
            info.Environment["PGCLIENTENCODING"] = "UTF8";
            info.Environment["LC_MESSAGES"] = "C";

            using var proceso = Process.Start(info) ?? throw new InvalidOperationException($"No se pudo ejecutar {programa}.");
            Task<string> salida = proceso.StandardOutput.ReadToEndAsync();
            Task<string> errores = proceso.StandardError.ReadToEndAsync();
            var espera = proceso.WaitForExitAsync();
            if (await Task.WhenAny(espera, Task.Delay(limite)) != espera)
            {
                try { proceso.Kill(true); } catch { }
                throw new InvalidOperationException($"{programa} tardó demasiado y se canceló.");
            }
            string texto = ((await salida) + "\n" + (await errores)).Trim();
            if (lanzarSiFalla && proceso.ExitCode != 0)
                throw new InvalidOperationException($"Falló {programa} al preparar la base de datos:\n\n{Recortar(texto, 1500)}");
            return (proceso.ExitCode, texto);
        }

        private string UltimasLineasLog()
        {
            try
            {
                if (!File.Exists(_log)) return "(sin registro)";
                using var lectura = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var lector = new StreamReader(lectura);
                var lineas = lector.ReadToEnd().Split('\n');
                return "Registro (" + _log + "):\n" + string.Join("\n", lineas.TakeLast(12)).Trim();
            }
            catch (Exception ex) { return "(no se pudo leer el registro: " + ex.Message + ")"; }
        }

        private static string Recortar(string texto, int maximo) =>
            texto.Length <= maximo ? texto : "…" + texto.Substring(texto.Length - maximo);

        private static string GenerarClave()
        {
            const string alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
            var bytes = RandomNumberGenerator.GetBytes(32);
            var sb = new StringBuilder(32);
            foreach (byte b in bytes) sb.Append(alfabeto[b % alfabeto.Length]);
            return sb.ToString();
        }
    }
}