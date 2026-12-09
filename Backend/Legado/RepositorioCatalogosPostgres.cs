#nullable disable warnings
using System.Collections.Generic;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class CarreraCatalogo
    {
        public int IdCarrera { get; set; }
        public string ClaveCarrera { get; set; }
        public string NombreCarrera { get; set; }
        public string NombreDepartamento { get; set; }
    }

    public interface IRepositorioCatalogos
    {
        Task<List<CarreraCatalogo>> ObtenerCarrerasAsync();

       
        Task<int?> ObtenerIdCarreraPorNombreAsync(string nombreCarrera);

        Task AsociarCarreraAEventoAsync(int idEvento, int idCarrera);
    }

    public class RepositorioCatalogosPostgres : IRepositorioCatalogos
    {
        private readonly string _cadenaConexion;

        public RepositorioCatalogosPostgres(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }

        public async Task<List<CarreraCatalogo>> ObtenerCarrerasAsync()
        {
            var carreras = new List<CarreraCatalogo>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"SELECT c.id_carrera, c.clave_carrera, c.nombre_carrera, d.nombre_departamento
                  FROM catalogo_carreras c
                  JOIN catalogo_departamentos d USING (id_departamento)
                  ORDER BY d.nombre_departamento, c.nombre_carrera;",
                conexion);

            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                carreras.Add(new CarreraCatalogo
                {
                    IdCarrera = lector.GetInt32(0),
                    ClaveCarrera = lector.IsDBNull(1) ? null : lector.GetString(1),
                    NombreCarrera = lector.GetString(2),
                    NombreDepartamento = lector.GetString(3)
                });
            }

            return carreras;
        }

        public async Task<int?> ObtenerIdCarreraPorNombreAsync(string nombreCarrera)
        {
            string valorNormalizado = nombreCarrera.Trim();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            
            await using var comando = new NpgsqlCommand(
                @"SELECT id_carrera FROM catalogo_carreras
                  WHERE TRIM(nombre_carrera) ILIKE @valor
                     OR TRIM(nombre_corto) ILIKE @valor
                     OR TRIM(clave_carrera) ILIKE @valor
                  LIMIT 1;", conexion);
            comando.Parameters.AddWithValue("valor", valorNormalizado);

            var resultado = await comando.ExecuteScalarAsync();
            return resultado != null ? (int)resultado : null;
        }

        public async Task AsociarCarreraAEventoAsync(int idEvento, int idCarrera)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"INSERT INTO evento_carreras (id_evento, id_carrera)
                  VALUES (@idEvento, @idCarrera)
                  ON CONFLICT (id_evento, id_carrera) DO NOTHING;", conexion);
            comando.Parameters.AddWithValue("idEvento", idEvento);
            comando.Parameters.AddWithValue("idCarrera", idCarrera);
            await comando.ExecuteNonQueryAsync();
        }
    }
}