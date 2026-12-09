#nullable disable warnings
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class GestorPostgresLocal
    {
        private readonly string _rutaBinariosPostgres;   
        private readonly string _rutaDirectorioDatos;    
        private readonly int _puertoLocal;
        private readonly string _nombreBaseDeDatos = "Teatro_calafornix";
        private Process _procesoServidor;

        public GestorPostgresLocal(string rutaInstalacionApp, int puertoLocal = 55432)
        {
            _rutaBinariosPostgres = Path.Combine(rutaInstalacionApp, "Recursos", "postgresql", "bin");
            _rutaDirectorioDatos = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CalaFornixTeatro", "datos_pg");
            _puertoLocal = puertoLocal;
        }

        public string CadenaConexion =>
            $"Host=127.0.0.1;Port={_puertoLocal};Database={_nombreBaseDeDatos};Username=postgres;Password=postgres";

      
        public async Task IniciarYPrepararBaseDeDatosAsync()
        {
            bool esPrimerArranque = !Directory.Exists(_rutaDirectorioDatos);

            if (esPrimerArranque)
            {
                Directory.CreateDirectory(_rutaDirectorioDatos);
                EjecutarBinario("initdb.exe",
                    $"-D \"{_rutaDirectorioDatos}\" -U postgres --pwfile=\"{RutaArchivoClaveTemporal()}\"");
            }

            IniciarServidor();
            await EsperarServidorListoAsync();

            if (esPrimerArranque)
            {
                await CrearBaseDeDatosYEsquemaAsync();
            }
        }

        private void IniciarServidor()
        {
            var argumentos =
                $"-D \"{_rutaDirectorioDatos}\" -o \"-p {_puertoLocal} -h 127.0.0.1\" -l " +
                $"\"{Path.Combine(_rutaDirectorioDatos, "servidor.log")}\" start";

            _procesoServidor = EjecutarBinario("pg_ctl.exe", argumentos, esperarSalida: false);
        }

        public void DetenerServidor()
        {
            EjecutarBinario("pg_ctl.exe", $"-D \"{_rutaDirectorioDatos}\" stop -m fast");
        }

        private async Task EsperarServidorListoAsync()
        {
            const int intentosMaximos = 20;
            for (int intento = 0; intento < intentosMaximos; intento++)
            {
                try
                {
                    await using var conexionPrueba = new NpgsqlConnection(
                        $"Host=127.0.0.1;Port={_puertoLocal};Username=postgres;Password=postgres;Database=postgres");
                    await conexionPrueba.OpenAsync();
                    return; // el servidor ya acepta conexiones
                }
                catch (Exception)
                {
                    await Task.Delay(500);
                }
            }

            throw new InvalidOperationException(
                "No fue posible conectar con la instancia local de PostgreSQL tras el arranque.");
        }

        private async Task CrearBaseDeDatosYEsquemaAsync()
        {
            await using (var conexionAdmin = new NpgsqlConnection(
                $"Host=127.0.0.1;Port={_puertoLocal};Username=postgres;Password=postgres;Database=postgres"))
            {
                await conexionAdmin.OpenAsync();
                await using var comandoCrearBd = new NpgsqlCommand(
                    $"CREATE DATABASE {_nombreBaseDeDatos};", conexionAdmin);
                await comandoCrearBd.ExecuteNonQueryAsync();
            }


            string scriptEsquema = await File.ReadAllTextAsync(
                Path.Combine(AppContext.BaseDirectory, "Recursos", "postgres_schema.sql"));

            await using var conexionApp = new NpgsqlConnection(CadenaConexion);
            await conexionApp.OpenAsync();
            await using var comandoEsquema = new NpgsqlCommand(scriptEsquema, conexionApp);
            await comandoEsquema.ExecuteNonQueryAsync();

            await using var comandoPoblar = new NpgsqlCommand("SELECT poblar_catalogo_butacas();", conexionApp);
            await comandoPoblar.ExecuteNonQueryAsync();
        }

        private Process EjecutarBinario(string nombreEjecutable, string argumentos, bool esperarSalida = true)
        {
            var proceso = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(_rutaBinariosPostgres, nombreEjecutable),
                    Arguments = argumentos,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };

            proceso.Start();
            if (esperarSalida)
            {
                proceso.WaitForExit();
            }

            return proceso;
        }

        private string RutaArchivoClaveTemporal()
        {
        
            string rutaClave = Path.Combine(Path.GetTempPath(), "pg_clave_temp.txt");
            File.WriteAllText(rutaClave, "postgres");
            return rutaClave;
        }
    }
}