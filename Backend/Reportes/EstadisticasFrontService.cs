using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class AsistentesFront
    {
        public long Alumnos { get; set; }
        public long Invitados { get; set; }
        public long Total { get; set; }
    }

    public class CarreraEstadisticaFront
    {
        public string Carrera { get; set; } = "";
        public long Alumnos { get; set; }
        public long Invitados { get; set; }
        public long AlumnosPresentes { get; set; }
        public long InvitadosPresentes { get; set; }
    }

    public class EstadisticasEventoFront
    {
        public long Graduados { get; set; }
        public long Invitados { get; set; }
        public long ButacasOcupadas { get; set; }
        public long AsientosDisponibles { get; set; }
        public long Esperados { get; set; }
        public AsistentesFront Asistentes { get; set; } = new();
        public List<CarreraEstadisticaFront> PorCarrera { get; set; } = new();
    }

    public class SemestreFront
    {
        public string Semestre { get; set; } = "";
        public long Graduados { get; set; }
        public int Ceremonias { get; set; }
        public long Acumulado { get; set; }
    }

    public class EstadisticasGlobalesFront
    {
        public List<SemestreFront> Semestres { get; set; } = new();
        public long TotalRegistrado { get; set; }
    }

    public class EstadisticasFrontService
    {
        private readonly string _cadenaConexion;

        public EstadisticasFrontService(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }

        public async Task<EstadisticasEventoFront> ObtenerEstadisticasEventoAsync(string idEventoTexto)
        {
            if (!int.TryParse(idEventoTexto, NumberStyles.None, CultureInfo.InvariantCulture, out int idEvento))
                throw new ErrorApi("La ceremonia no existe.");

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            int capacidad;
            await using (var comando = new NpgsqlCommand(
                "SELECT capacidad_total_recinto FROM evento WHERE id_evento = @id;", conexion))
            {
                comando.Parameters.AddWithValue("id", idEvento);
                object? resultado = await comando.ExecuteScalarAsync();
                if (resultado is null) throw new ErrorApi("La ceremonia no existe.");
                capacidad = (int)resultado;
            }

            var estadisticas = new EstadisticasEventoFront();

            await using (var comando = new NpgsqlCommand(@"
                SELECT cc.nombre_carrera,
                       count(*) AS alumnos,
                       COALESCE(SUM(r.invitados_asignados), 0) AS invitados,
                       count(*) FILTER (WHERE EXISTS (
                           SELECT 1 FROM codigo_qr q
                            WHERE q.id_registro_importacion = r.id_registro_importacion
                              AND q.tipo_qr = 'GRADUADO' AND q.validado)) AS alumnos_presentes,
                       COALESCE(SUM(r.invitados_asignados) FILTER (WHERE EXISTS (
                           SELECT 1 FROM codigo_qr q
                            WHERE q.id_registro_importacion = r.id_registro_importacion
                              AND q.tipo_qr = 'ACOMPANANTES' AND q.validado)), 0) AS invitados_presentes
                  FROM registro_importacion r
                  JOIN carga_datos cd ON cd.id_carga = r.id_carga
                  JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                  LEFT JOIN evento_carreras ec ON ec.id_evento = cd.id_evento AND ec.id_carrera = r.id_carrera
                 WHERE cd.id_evento = @id AND r.tipo_persona = 'GRADUADO'
                 GROUP BY cc.nombre_carrera, ec.orden
                 ORDER BY ec.orden, cc.nombre_carrera;", conexion))
            {
                comando.Parameters.AddWithValue("id", idEvento);
                await using var lector = await comando.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                {
                    estadisticas.PorCarrera.Add(new CarreraEstadisticaFront
                    {
                        Carrera = ReglasFront.NombreParaFront(lector.GetString(0)),
                        Alumnos = lector.GetInt64(1),
                        Invitados = lector.GetInt64(2),
                        AlumnosPresentes = lector.GetInt64(3),
                        InvitadosPresentes = lector.GetInt64(4)
                    });
                }
            }

            estadisticas.Graduados = estadisticas.PorCarrera.Sum(c => c.Alumnos);
            estadisticas.Invitados = estadisticas.PorCarrera.Sum(c => c.Invitados);
            estadisticas.ButacasOcupadas = estadisticas.Graduados + estadisticas.Invitados;
            estadisticas.AsientosDisponibles = Math.Max(capacidad - estadisticas.ButacasOcupadas, 0);
            estadisticas.Esperados = estadisticas.Graduados + estadisticas.Invitados;
            estadisticas.Asistentes.Alumnos = estadisticas.PorCarrera.Sum(c => c.AlumnosPresentes);
            estadisticas.Asistentes.Invitados = estadisticas.PorCarrera.Sum(c => c.InvitadosPresentes);
            estadisticas.Asistentes.Total = estadisticas.Asistentes.Alumnos + estadisticas.Asistentes.Invitados;

            return estadisticas;
        }

        public async Task<EstadisticasGlobalesFront> ObtenerEstadisticasGlobalesAsync()
        {
            var porSemestre = new SortedDictionary<string, SemestreFront>(StringComparer.Ordinal);

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(@"
                SELECT e.fecha_ceremonia,
                       (SELECT count(*)
                          FROM registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga
                         WHERE cd.id_evento = e.id_evento AND r.tipo_persona = 'GRADUADO') AS graduados
                  FROM evento e;", conexion);

            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                string semestre = ReglasFront.Semestre(lector.GetDateTime(0));
                if (!porSemestre.TryGetValue(semestre, out var fila))
                    porSemestre[semestre] = fila = new SemestreFront { Semestre = semestre };
                fila.Graduados += lector.GetInt64(1);
                fila.Ceremonias++;
            }

            long acumulado = 0;
            foreach (var fila in porSemestre.Values)
            {
                acumulado += fila.Graduados;
                fila.Acumulado = acumulado;
            }

            return new EstadisticasGlobalesFront
            {
                Semestres = porSemestre.Values.ToList(),
                TotalRegistrado = acumulado
            };
        }
    }
}