using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class GraduadoFront
    {
        public int Id { get; set; }
        public string EventoId { get; set; } = "";
        public string NumControl { get; set; } = "";
        public string ApellidoPaterno { get; set; } = "";
        public string ApellidoMaterno { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Carrera { get; set; } = "";
        public string? Fila { get; set; }
        public int? Asiento { get; set; }
        public bool AsientoFijo { get; set; }
        public int Invitados { get; set; }
        public bool InvitadosManual { get; set; }
        public bool QrGenerado { get; set; }
        public bool Presente { get; set; }
        public int InvitadosPresentes { get; set; }
    }

    public class GraduadosFrontService
    {
        private readonly string _cadenaConexion;

        public GraduadosFrontService(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }

        private static int LeerIdEvento(string idTexto)
        {
            if (!int.TryParse(idTexto, NumberStyles.None, CultureInfo.InvariantCulture, out int idEvento))
                throw new ErrorApi("La ceremonia no existe.");
            return idEvento;
        }

        private static async Task VerificarEventoAsync(NpgsqlConnection conexion, int idEvento)
        {
            await using var comando = new NpgsqlCommand("SELECT 1 FROM evento WHERE id_evento = @id;", conexion);
            comando.Parameters.AddWithValue("id", idEvento);
            if (await comando.ExecuteScalarAsync() is null)
                throw new ErrorApi("La ceremonia no existe.");
        }

        public async Task<List<GraduadoFront>> ObtenerGraduadosAsync(string idEventoTexto)
        {
            int idEvento = LeerIdEvento(idEventoTexto);
            var graduados = new List<GraduadoFront>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await VerificarEventoAsync(conexion, idEvento);

            await using var comando = new NpgsqlCommand(@"
                SELECT r.id_registro_importacion,
                       r.matricula_institucional,
                       r.apellido_paterno, r.apellido_materno, r.nombre_pila, r.nombre_completo,
                       cc.nombre_carrera,
                       b.fila, b.numero_asiento,
                       r.asiento_fijo, r.invitados_asignados, r.invitados_manual,
                       EXISTS (SELECT 1 FROM codigo_qr q
                                WHERE q.id_registro_importacion = r.id_registro_importacion) AS qr_generado,
                       EXISTS (SELECT 1 FROM codigo_qr q
                                WHERE q.id_registro_importacion = r.id_registro_importacion
                                  AND q.tipo_qr = 'GRADUADO' AND q.validado) AS presente,
                       EXISTS (SELECT 1 FROM codigo_qr q
                                WHERE q.id_registro_importacion = r.id_registro_importacion
                                  AND q.tipo_qr = 'ACOMPANANTES' AND q.validado) AS invitados_presentes
                  FROM registro_importacion r
                  JOIN carga_datos cd ON cd.id_carga = r.id_carga
                  LEFT JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                  LEFT JOIN evento_carreras ec ON ec.id_evento = cd.id_evento AND ec.id_carrera = r.id_carrera
                  LEFT JOIN aforo_logistico a ON a.id_registro_importacion = r.id_registro_importacion
                                             AND a.id_evento = cd.id_evento
                                             AND a.tipo_ocupante = 'GRADUADO'
                  LEFT JOIN catalogo_butacas b ON b.id_butaca = a.id_butaca
                 WHERE cd.id_evento = @id AND r.tipo_persona = 'GRADUADO'
                 ORDER BY ec.orden, r.apellido_paterno, r.apellido_materno, r.nombre_pila, r.id_registro_importacion;",
                conexion);
            comando.Parameters.AddWithValue("id", idEvento);

            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                int invitados = lector.GetInt32(10);
                bool invitadosPresentes = lector.GetBoolean(14);

                graduados.Add(new GraduadoFront
                {
                    Id = lector.GetInt32(0),
                    EventoId = idEvento.ToString(CultureInfo.InvariantCulture),
                    NumControl = lector.IsDBNull(1) ? "" : lector.GetString(1),
                    ApellidoPaterno = lector.IsDBNull(2) ? "" : lector.GetString(2),
                    ApellidoMaterno = lector.IsDBNull(3) ? "" : lector.GetString(3),
                    Nombre = lector.IsDBNull(4) ? lector.GetString(5) : lector.GetString(4),
                    Carrera = lector.IsDBNull(6) ? "" : ReglasFront.NombreParaFront(lector.GetString(6)),
                    Fila = lector.IsDBNull(7) ? null : lector.GetString(7),
                    Asiento = lector.IsDBNull(8) ? null : lector.GetInt32(8),
                    AsientoFijo = lector.GetBoolean(9),
                    Invitados = invitados,
                    InvitadosManual = lector.GetBoolean(11),
                    QrGenerado = lector.GetBoolean(12),
                    Presente = lector.GetBoolean(13),
                    InvitadosPresentes = invitadosPresentes ? invitados : 0
                });
            }

             await lector.CloseAsync();

        var carrerasEvento = new List<string>();
        await using (var cmdCarreras = new NpgsqlCommand(@"
            SELECT cc.nombre_carrera
              FROM evento_carreras ec JOIN catalogo_carreras cc ON cc.id_carrera = ec.id_carrera
             WHERE ec.id_evento = @id
             ORDER BY ec.orden, ec.id_carrera;", conexion))
        {
            cmdCarreras.Parameters.AddWithValue("id", idEvento);
            await using var lectorCarreras = await cmdCarreras.ExecuteReaderAsync();
            while (await lectorCarreras.ReadAsync())
                carrerasEvento.Add(ReglasFront.NombreParaFront(lectorCarreras.GetString(0)));
        }

        var porId = graduados.ToDictionary(g => g.Id);
        var ordenados = AcomodoFront.Ordenar(
            graduados.Select(g => new AlumnoAcomodo
            {
                Id = g.Id, Carrera = g.Carrera, ApellidoPaterno = g.ApellidoPaterno,
                ApellidoMaterno = g.ApellidoMaterno, Nombre = g.Nombre
            }),
            carrerasEvento);

        return ordenados.Select(a => porId[a.Id]).ToList();
            
        }
        

        public async Task<Dictionary<string, string>> ObtenerReservadosAsync(string idEventoTexto)
        {
            int idEvento = LeerIdEvento(idEventoTexto);
            var reservados = new Dictionary<string, string>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await VerificarEventoAsync(conexion, idEvento);

            await using var comando = new NpgsqlCommand(@"
                SELECT b.fila, b.numero_asiento, a.nombre_completo
                  FROM asiento_reservado_nombre a
                  JOIN catalogo_butacas b ON b.id_butaca = a.id_butaca
                 WHERE a.id_evento = @id;", conexion);
            comando.Parameters.AddWithValue("id", idEvento);

            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                string clave = lector.GetString(0).Trim() + lector.GetInt32(1).ToString(CultureInfo.InvariantCulture);
                reservados[clave] = lector.GetString(2);
            }

            return reservados;
        }
    }
}