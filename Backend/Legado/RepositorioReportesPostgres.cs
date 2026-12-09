#nullable disable warnings
using System.Collections.Generic;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class IndicadoresOcupacionGeneral
    {
        public int TotalButacas { get; set; }
        public int Ocupadas { get; set; }
        public int Bloqueadas { get; set; }   
        public int MalEstado { get; set; }    
        public int Libres { get; set; }
    }
    public class DistribucionCarrera
    {
        public string NombreDepartamento { get; set; }
        public string NombreCarrera { get; set; }
        public int TotalGraduados { get; set; }
        public int TotalAcompanantes { get; set; }
        public int TotalPrioritarios { get; set; }   
    }
    public class AsistenciaCarrera
    {
        public string NombreCarrera { get; set; }
        public int QrGraduadosEmitidos { get; set; }
        public int QrGraduadosEscaneados { get; set; }
        public int QrAcompanantesEmitidos { get; set; }
        public int QrAcompanantesEscaneados { get; set; }
        public int QrPrioritariosEmitidos { get; set; }
        public int QrPrioritariosEscaneados { get; set; }
    }

    public interface IRepositorioReportes
    {
        Task<IndicadoresOcupacionGeneral> ObtenerOcupacionGeneralAsync(int idEvento);
        Task<List<DistribucionCarrera>> ObtenerDistribucionPorCarreraAsync(int idEvento);
        Task<List<AsistenciaCarrera>> ObtenerAsistenciaRealAsync(int idEvento);
    }

    public class RepositorioReportesPostgres : IRepositorioReportes
    {
        private readonly string _cadenaConexion;

        public RepositorioReportesPostgres(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }


        public async Task<IndicadoresOcupacionGeneral> ObtenerOcupacionGeneralAsync(int idEvento)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"SELECT
                    (SELECT COUNT(*) FROM catalogo_butacas) AS total,
                    (SELECT COUNT(*) FROM aforo_logistico WHERE id_evento = @idEvento) AS ocupadas,
                    (SELECT COUNT(*) FROM catalogo_butacas cb
                      WHERE cb.zona_funcional <> 'GENERAL'
                        AND NOT EXISTS (SELECT 1 FROM butacas_mal_estado m WHERE m.identificador_butaca = cb.identificador_butaca)
                        AND NOT EXISTS (SELECT 1 FROM aforo_logistico al WHERE al.id_evento = @idEvento AND al.id_butaca = cb.id_butaca)
                    ) AS bloqueadas,
                    (SELECT COUNT(*) FROM butacas_mal_estado) AS mal_estado;",
                conexion);
            comando.Parameters.AddWithValue("idEvento", idEvento);

            await using var lector = await comando.ExecuteReaderAsync();
            await lector.ReadAsync();

            var resultado = new IndicadoresOcupacionGeneral
            {
                TotalButacas = lector.GetInt32(0),
                Ocupadas = lector.GetInt32(1),
                Bloqueadas = lector.GetInt32(2),
                MalEstado = lector.GetInt32(3)
            };
            resultado.Libres = resultado.TotalButacas - resultado.Ocupadas - resultado.Bloqueadas - resultado.MalEstado;
            return resultado;
        }

        public async Task<List<DistribucionCarrera>> ObtenerDistribucionPorCarreraAsync(int idEvento)
        {
            var distribucion = new List<DistribucionCarrera>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"SELECT d.nombre_departamento, c.nombre_carrera,
                         COUNT(*) FILTER (WHERE al.tipo_ocupante = 'GRADUADO') AS total_graduados,
                         COUNT(*) FILTER (WHERE al.tipo_ocupante = 'ACOMPANANTE_FAMILIAR') AS total_acompanantes,
                         COUNT(*) FILTER (WHERE al.tipo_ocupante = 'ACCESIBILIDAD_PRIORITARIA') AS total_prioritarios
                  FROM aforo_logistico al
                  LEFT JOIN registro_importacion ri_graduado
                         ON ri_graduado.id_registro_importacion = al.id_registro_importacion
                        AND al.tipo_ocupante = 'GRADUADO'
                  LEFT JOIN registro_importacion ri_acomp
                         ON ri_acomp.id_registro_importacion = al.id_graduado_asociado
                        AND al.tipo_ocupante IN ('ACOMPANANTE_FAMILIAR', 'ACCESIBILIDAD_PRIORITARIA')
                  JOIN catalogo_carreras c ON c.id_carrera = COALESCE(ri_graduado.id_carrera, ri_acomp.id_carrera)
                  JOIN catalogo_departamentos d ON d.id_departamento = c.id_departamento
                  WHERE al.id_evento = @idEvento
                  GROUP BY d.nombre_departamento, c.nombre_carrera
                  ORDER BY d.nombre_departamento, c.nombre_carrera;",
                conexion);
            comando.Parameters.AddWithValue("idEvento", idEvento);

            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                distribucion.Add(new DistribucionCarrera
                {
                    NombreDepartamento = lector.GetString(0),
                    NombreCarrera = lector.GetString(1),
                    TotalGraduados = lector.GetInt32(2),
                    TotalAcompanantes = lector.GetInt32(3),
                    TotalPrioritarios = lector.GetInt32(4)
                });
            }

            return distribucion;
        }

        public async Task<List<AsistenciaCarrera>> ObtenerAsistenciaRealAsync(int idEvento)
        {
            var asistencia = new List<AsistenciaCarrera>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"SELECT c.nombre_carrera,
                         COUNT(*) FILTER (WHERE q.tipo_qr = 'GRADUADO') AS qr_graduados_emitidos,
                         COUNT(*) FILTER (WHERE q.tipo_qr = 'GRADUADO' AND q.validado) AS qr_graduados_escaneados,
                         COUNT(*) FILTER (WHERE q.tipo_qr = 'ACOMPANANTES') AS qr_acompanantes_emitidos,
                         COUNT(*) FILTER (WHERE q.tipo_qr = 'ACOMPANANTES' AND q.validado) AS qr_acompanantes_escaneados,
                         COUNT(*) FILTER (WHERE q.tipo_qr = 'PRIORITARIO') AS qr_prioritarios_emitidos,
                         COUNT(*) FILTER (WHERE q.tipo_qr = 'PRIORITARIO' AND q.validado) AS qr_prioritarios_escaneados
                  FROM codigo_qr q
                  JOIN catalogo_carreras c ON c.id_carrera = q.id_carrera
                  WHERE q.id_evento = @idEvento
                  GROUP BY c.nombre_carrera
                  ORDER BY c.nombre_carrera;",
                conexion);
            comando.Parameters.AddWithValue("idEvento", idEvento);

            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                asistencia.Add(new AsistenciaCarrera
                {
                    NombreCarrera = lector.GetString(0),
                    QrGraduadosEmitidos = lector.GetInt32(1),
                    QrGraduadosEscaneados = lector.GetInt32(2),
                    QrAcompanantesEmitidos = lector.GetInt32(3),
                    QrAcompanantesEscaneados = lector.GetInt32(4),
                    QrPrioritariosEmitidos = lector.GetInt32(5),
                    QrPrioritariosEscaneados = lector.GetInt32(6)
                });
            }

            return asistencia;
        }
    }
}