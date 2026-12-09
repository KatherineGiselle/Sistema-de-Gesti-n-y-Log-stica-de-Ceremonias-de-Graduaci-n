#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class InfoCodigoQr
    {
        public int IdQr { get; set; }
        public int IdEvento { get; set; }
        public int IdRegistroImportacion { get; set; }
        public string NombreCarrera { get; set; }
        public DateTime FechaCeremonia { get; set; }
        public TimeSpan? HorarioInicio { get; set; }
        public TimeSpan? HorarioFin { get; set; }
        public string TipoQr { get; set; }   // 'GRADUADO', 'ACOMPANANTES' o 'PRIORITARIO'
        public bool Validado { get; set; }
        public DateTime? FechaValidacion { get; set; }
        public List<string> IdentificadoresButacas { get; set; } = new();
    }

    public interface IRepositorioQr
    {
        Task<int> CrearCodigoQrAsync(
            int idEvento, int idRegistroImportacion, int idCarrera,
            string tipoQr, string tokenQr, List<int> idsButacas);

        Task<InfoCodigoQr> ObtenerQrPorTokenAsync(string tokenQr);

        Task MarcarQrValidadoAsync(int idQr, DateTime fechaValidacion);

        Task<string> ObtenerCorreoGraduadoAsync(int idRegistroImportacion);

        Task RegistrarEnvioCorreoAsync(int idQr, string correo, DateTime fechaEnvio);
    }

    public class RepositorioQrPostgres : IRepositorioQr
    {
        private readonly string _cadenaConexion;

        public RepositorioQrPostgres(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }

        public async Task<int> CrearCodigoQrAsync(
            int idEvento, int idRegistroImportacion, int idCarrera,
            string tipoQr, string tokenQr, List<int> idsButacas)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();

            await using var comandoQr = new NpgsqlCommand(
                @"INSERT INTO codigo_qr (id_evento, id_registro_importacion, id_carrera, tipo_qr, token_qr)
                  VALUES (@idEvento, @idRegistro, @idCarrera, @tipo::tipo_qr_enum, @token)
                  RETURNING id_qr;", conexion, transaccion);
            comandoQr.Parameters.AddWithValue("idEvento", idEvento);
            comandoQr.Parameters.AddWithValue("idRegistro", idRegistroImportacion);
            comandoQr.Parameters.AddWithValue("idCarrera", idCarrera);
            comandoQr.Parameters.AddWithValue("tipo", tipoQr);
            comandoQr.Parameters.AddWithValue("token", tokenQr);
            int idQr = (int)await comandoQr.ExecuteScalarAsync();

            foreach (var idButaca in idsButacas)
            {
                await using var comandoRelacion = new NpgsqlCommand(
                    "INSERT INTO qr_butacas (id_qr, id_butaca) VALUES (@idQr, @idButaca);",
                    conexion, transaccion);
                comandoRelacion.Parameters.AddWithValue("idQr", idQr);
                comandoRelacion.Parameters.AddWithValue("idButaca", idButaca);
                await comandoRelacion.ExecuteNonQueryAsync();
            }

            await transaccion.CommitAsync();
            return idQr;
        }

        public async Task<InfoCodigoQr> ObtenerQrPorTokenAsync(string tokenQr)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"SELECT q.id_qr, q.id_evento, q.id_registro_importacion, q.validado, q.fecha_validacion_acceso,
                         c.nombre_carrera, e.fecha_ceremonia, ec.horario_inicio, ec.horario_fin, q.tipo_qr::text
                  FROM codigo_qr q
                  JOIN catalogo_carreras c ON c.id_carrera = q.id_carrera
                  JOIN evento e ON e.id_evento = q.id_evento
                  LEFT JOIN evento_carreras ec ON ec.id_evento = q.id_evento AND ec.id_carrera = q.id_carrera
                  WHERE q.token_qr = @token;", conexion);
            comando.Parameters.AddWithValue("token", tokenQr);

            await using var lector = await comando.ExecuteReaderAsync();
            if (!await lector.ReadAsync())
            {
                return null;
            }

            var info = new InfoCodigoQr
            {
                IdQr = lector.GetInt32(0),
                IdEvento = lector.GetInt32(1),
                IdRegistroImportacion = lector.GetInt32(2),
                Validado = lector.GetBoolean(3),
                FechaValidacion = lector.IsDBNull(4) ? null : lector.GetDateTime(4),
                NombreCarrera = lector.GetString(5),
                FechaCeremonia = lector.GetDateTime(6),
                HorarioInicio = lector.IsDBNull(7) ? null : lector.GetTimeSpan(7),
                HorarioFin = lector.IsDBNull(8) ? null : lector.GetTimeSpan(8),
                TipoQr = lector.GetString(9)
            };
            int idQr = info.IdQr;
            await lector.CloseAsync();

            await using var comandoButacas = new NpgsqlCommand(
                @"SELECT cb.identificador_butaca
                  FROM qr_butacas qb JOIN catalogo_butacas cb ON cb.id_butaca = qb.id_butaca
                  WHERE qb.id_qr = @idQr;", conexion);
            comandoButacas.Parameters.AddWithValue("idQr", idQr);

            await using var lectorButacas = await comandoButacas.ExecuteReaderAsync();
            while (await lectorButacas.ReadAsync())
            {
                info.IdentificadoresButacas.Add(lectorButacas.GetString(0));
            }

            return info;
        }

        public async Task MarcarQrValidadoAsync(int idQr, DateTime fechaValidacion)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                "UPDATE codigo_qr SET validado = TRUE, fecha_validacion_acceso = @fecha WHERE id_qr = @idQr;",
                conexion);
            comando.Parameters.AddWithValue("fecha", fechaValidacion);
            comando.Parameters.AddWithValue("idQr", idQr);
            await comando.ExecuteNonQueryAsync();
        }

        public async Task<string> ObtenerCorreoGraduadoAsync(int idRegistroImportacion)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                "SELECT correo_electronico FROM registro_importacion WHERE id_registro_importacion = @id;",
                conexion);
            comando.Parameters.AddWithValue("id", idRegistroImportacion);

            var resultado = await comando.ExecuteScalarAsync();
            return resultado as string;
        }

        public async Task RegistrarEnvioCorreoAsync(int idQr, string correo, DateTime fechaEnvio)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                "UPDATE codigo_qr SET correo_envio = @correo, fecha_envio_correo = @fecha WHERE id_qr = @idQr;",
                conexion);
            comando.Parameters.AddWithValue("correo", correo);
            comando.Parameters.AddWithValue("fecha", fechaEnvio);
            comando.Parameters.AddWithValue("idQr", idQr);
            await comando.ExecuteNonQueryAsync();
        }
    }
}