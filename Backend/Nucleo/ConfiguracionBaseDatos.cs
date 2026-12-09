using System;
using System.IO;
using System.Text.Json;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class ConfiguracionBaseDatos
    {
        public string Host { get; set; } = "127.0.0.1";
        public int Puerto { get; set; } = 5432;
        public string BaseDeDatos { get; set; } = "Teatro_calafornix";
        public string Usuario { get; set; } = "postgres";
        public string Contrasena { get; set; } = "";

        public string CadenaConexion
        {
            get
            {
                var constructor = new NpgsqlConnectionStringBuilder
                {
                    Host = Host,
                    Port = Puerto,
                    Database = BaseDeDatos,
                    Username = Usuario,
                    Password = Contrasena,
                    Timeout = 5 
                };
                return constructor.ConnectionString;
            }
        }

        public static bool ExisteArchivo => ExisteEn(AppContext.BaseDirectory);
        public static bool ExisteEn(string carpeta) => File.Exists(Path.Combine(carpeta, "conexion.json"));

        public static ConfiguracionBaseDatos Cargar(string? carpeta = null)
        {
            string ruta = Path.Combine(carpeta ?? AppContext.BaseDirectory, "conexion.json");

            if (!File.Exists(ruta))
                throw new FileNotFoundException(
                    "No se encontró el archivo conexion.json junto al programa.\n" +
                    "Créalo en la carpeta del proyecto (con Host, Puerto, BaseDeDatos, Usuario y Contrasena) y vuelve a compilar.\n\n" +
                    "Se buscó en: " + ruta);

            ConfiguracionBaseDatos? configuracion;
            try
            {
                configuracion = JsonSerializer.Deserialize<ConfiguracionBaseDatos>(
                    File.ReadAllText(ruta),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("conexion.json no tiene un formato válido: " + ex.Message);
            }

            if (configuracion is null)
                throw new InvalidDataException("conexion.json está vacío.");

            if (configuracion.Contrasena == "ESCRIBE_AQUI_TU_CONTRASENA" || string.IsNullOrEmpty(configuracion.Contrasena))
                throw new InvalidDataException(
                    "Falta la contraseña de PostgreSQL.\nAbre conexion.json (en la carpeta del proyecto), escribe tu contraseña en \"Contrasena\" y vuelve a compilar.");

            return configuracion;
        }
    }
}