#nullable disable warnings
using System.Collections.Generic;
using System.Threading.Tasks;
using Npgsql;
using TeatroCalaFornix.Aforo.Logistico; 

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public interface IRepositorioAforo
    {
        Task<List<ButacaTeatro>> ObtenerCatalogoButacasAsync();
        Task GuardarAsignacionesAsync(int idEvento, List<AsignacionAforo> asignaciones);
        Task<IndicadoresDisponibilidad> ObtenerIndicadoresDisponibilidadAsync();
        Task<int> RegistrarEventoAsync(string nombreEvento, System.DateTime fechaCeremonia, decimal multiplicadorAcompanantes);
        Task<int> RegistrarCargaExcelAsync(int idEvento, string nombreArchivo, List<RegistroImportacion> registros);

        Task<bool> MarcarButacaMalEstadoAsync(string identificadorButaca, string motivo);
        Task RestablecerButacaAsync(string identificadorButaca);
        Task<List<ButacaMalEstado>> ObtenerButacasMalEstadoAsync();
    }

    public class ButacaMalEstado
    {
        public string IdentificadorButaca { get; set; }
        public string Motivo { get; set; }
        public System.DateTime FechaReporte { get; set; }
    }

    public class IndicadoresDisponibilidad
    {
        public int Total { get; set; }
        public int Ocupadas { get; set; }
        public int Libres { get; set; }
        public int Bloqueadas { get; set; }
    }

    public class RepositorioAforoPostgres : IRepositorioAforo
    {
        private readonly string _cadenaConexion;

        public RepositorioAforoPostgres(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }

        public async Task<List<ButacaTeatro>> ObtenerCatalogoButacasAsync()
        {
            var catalogo = new List<ButacaTeatro>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using (var comando = new NpgsqlCommand(
                @"SELECT id_butaca, fila, numero_asiento, zona_funcional, estado_ocupacion
                  FROM catalogo_butacas
                  ORDER BY fila, numero_asiento;", conexion))
            await using (var lector = await comando.ExecuteReaderAsync())
            {
                while (await lector.ReadAsync())
                {
                    catalogo.Add(new ButacaTeatro
                    {
                        IdButaca = lector.GetInt32(0),
                        Fila = lector.GetString(1)[0],
                        NumeroAsiento = lector.GetInt32(2),
                        ZonaFuncional = MapearZona(lector.GetString(3)),
                        EstadoOcupacion = MapearEstado(lector.GetString(4))
                    });
                }
            }

            var butacasMalEstado = new Dictionary<string, string>();
            await using (var comandoMalEstado = new NpgsqlCommand(
                "SELECT identificador_butaca, motivo FROM butacas_mal_estado;", conexion))
            await using (var lectorMalEstado = await comandoMalEstado.ExecuteReaderAsync())
            {
                while (await lectorMalEstado.ReadAsync())
                {
                    butacasMalEstado[lectorMalEstado.GetString(0)] = lectorMalEstado.GetString(1);
                }
            }

            foreach (var butaca in catalogo)
            {
                if (butacasMalEstado.TryGetValue(butaca.IdentificadorButaca, out var motivo))
                {
                    butaca.EstadoOcupacion = EstadoOcupacion.MalEstado;
                    butaca.MotivoMalEstado = motivo;
                }
            }

            return catalogo;
        }

        public async Task GuardarAsignacionesAsync(int idEvento, List<AsignacionAforo> asignaciones)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();

            foreach (var asignacion in asignaciones)
            {
                await using var comandoAforo = new NpgsqlCommand(
                    @"INSERT INTO aforo_logistico
                        (id_evento, id_butaca, tipo_ocupante, nombre_completo_ocupante, matricula_institucional,
                         id_registro_importacion, id_graduado_asociado)
                      VALUES (
                        @idEvento, @idButaca, @tipoOcupante::tipo_ocupante_enum, @nombre, @matricula,
                        (SELECT ri.id_registro_importacion FROM registro_importacion ri
                           JOIN carga_datos cd ON cd.id_carga = ri.id_carga
                          WHERE cd.id_evento = @idEvento AND ri.matricula_institucional = @matricula
                          LIMIT 1),
                        (SELECT ri.id_registro_importacion FROM registro_importacion ri
                           JOIN carga_datos cd ON cd.id_carga = ri.id_carga
                          WHERE cd.id_evento = @idEvento AND ri.matricula_institucional = @matriculaGraduadoAsociado
                          LIMIT 1)
                      );",
                    conexion, transaccion);

                comandoAforo.Parameters.AddWithValue("idEvento", idEvento);
                comandoAforo.Parameters.AddWithValue("idButaca", asignacion.IdButaca);
                comandoAforo.Parameters.AddWithValue("tipoOcupante", ConvertirTipoOcupanteABaseDeDatos(asignacion.TipoOcupante));
                comandoAforo.Parameters.AddWithValue("nombre", (object)asignacion.NombreCompletoOcupante ?? System.DBNull.Value);
                comandoAforo.Parameters.AddWithValue("matricula", (object)asignacion.MatriculaInstitucional ?? System.DBNull.Value);
                comandoAforo.Parameters.AddWithValue("matriculaGraduadoAsociado", (object)asignacion.MatriculaGraduadoAsociado ?? System.DBNull.Value);
                await comandoAforo.ExecuteNonQueryAsync();

                await using var comandoEstado = new NpgsqlCommand(
                    "UPDATE catalogo_butacas SET estado_ocupacion = 'OCUPADA' WHERE id_butaca = @idButaca;",
                    conexion, transaccion);
                comandoEstado.Parameters.AddWithValue("idButaca", asignacion.IdButaca);
                await comandoEstado.ExecuteNonQueryAsync();
            }

            await transaccion.CommitAsync();
        }

        public async Task<IndicadoresDisponibilidad> ObtenerIndicadoresDisponibilidadAsync()
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"SELECT
                    COUNT(*) AS total,
                    COUNT(*) FILTER (WHERE estado_ocupacion = 'OCUPADA')   AS ocupadas,
                    COUNT(*) FILTER (WHERE estado_ocupacion = 'LIBRE')     AS libres,
                    COUNT(*) FILTER (WHERE estado_ocupacion = 'BLOQUEADA') AS bloqueadas
                  FROM catalogo_butacas;", conexion);

            await using var lector = await comando.ExecuteReaderAsync();
            await lector.ReadAsync();

            return new IndicadoresDisponibilidad
            {
                Total = lector.GetInt32(0),
                Ocupadas = lector.GetInt32(1),
                Libres = lector.GetInt32(2),
                Bloqueadas = lector.GetInt32(3)
            };
        }

        public async Task<int> RegistrarEventoAsync(string nombreEvento, System.DateTime fechaCeremonia, decimal multiplicadorAcompanantes)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"INSERT INTO evento (nombre_evento, fecha_ceremonia, multiplicador_acompanantes)
                  VALUES (@nombre, @fecha, @multiplicador)
                  RETURNING id_evento;", conexion);

            comando.Parameters.AddWithValue("nombre", nombreEvento);
            comando.Parameters.AddWithValue("fecha", fechaCeremonia);
            comando.Parameters.AddWithValue("multiplicador", multiplicadorAcompanantes);

            return (int)await comando.ExecuteScalarAsync();
        }

        public async Task<int> RegistrarCargaExcelAsync(int idEvento, string nombreArchivo, List<RegistroImportacion> registros)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();

            await using var comandoCarga = new NpgsqlCommand(
                @"INSERT INTO carga_datos (id_evento, nombre_archivo_origen, total_registros_procesados, estatus_procesamiento)
                  VALUES (@idEvento, @nombreArchivo, @total, 'COMPLETADO')
                  RETURNING id_carga;", conexion, transaccion);
            comandoCarga.Parameters.AddWithValue("idEvento", idEvento);
            comandoCarga.Parameters.AddWithValue("nombreArchivo", nombreArchivo);
            comandoCarga.Parameters.AddWithValue("total", registros.Count);
            int idCarga = (int)await comandoCarga.ExecuteScalarAsync();

            foreach (var registro in registros)
            {
                await using var comandoRegistro = new NpgsqlCommand(
                    @"INSERT INTO registro_importacion
                        (id_carga, matricula_institucional, nombre_completo, tipo_persona, programa_educativo, id_carrera,
                         correo_electronico, acompanantes_prioritarios)
                      VALUES (@idCarga, @matricula, @nombre, @tipo::tipo_ocupante_enum, @programa, @idCarrera,
                              @correo, @prioritarios);",
                    conexion, transaccion);

                comandoRegistro.Parameters.AddWithValue("idCarga", idCarga);
                comandoRegistro.Parameters.AddWithValue("matricula", (object)registro.MatriculaInstitucional ?? System.DBNull.Value);
                comandoRegistro.Parameters.AddWithValue("nombre", registro.NombreCompleto);
                comandoRegistro.Parameters.AddWithValue("tipo", ConvertirTipoOcupanteABaseDeDatos(registro.TipoPersona));
                comandoRegistro.Parameters.AddWithValue("programa", (object)registro.ProgramaEducativo ?? System.DBNull.Value);
                comandoRegistro.Parameters.AddWithValue("idCarrera", (object)registro.IdCarrera ?? System.DBNull.Value);
                comandoRegistro.Parameters.AddWithValue("correo", (object)registro.CorreoElectronico ?? System.DBNull.Value);
                comandoRegistro.Parameters.AddWithValue("prioritarios", registro.AcompanantesPrioritarios);
                await comandoRegistro.ExecuteNonQueryAsync();
            }

            await transaccion.CommitAsync();
            return idCarga;
        }

        public async Task<bool> MarcarButacaMalEstadoAsync(string identificadorButaca, string motivo)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                @"INSERT INTO butacas_mal_estado (identificador_butaca, motivo)
                  SELECT cb.identificador_butaca, @motivo
                  FROM catalogo_butacas cb
                  WHERE cb.identificador_butaca = @identificador
                  ON CONFLICT (identificador_butaca)
                  DO UPDATE SET motivo = EXCLUDED.motivo, fecha_reporte = now();", conexion);
            comando.Parameters.AddWithValue("identificador", identificadorButaca.Trim());
            comando.Parameters.AddWithValue("motivo",
                string.IsNullOrWhiteSpace(motivo) ? "Sin especificar" : motivo.Trim());

            int filasAfectadas = await comando.ExecuteNonQueryAsync();
            return filasAfectadas > 0;
        }

        public async Task RestablecerButacaAsync(string identificadorButaca)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                "DELETE FROM butacas_mal_estado WHERE identificador_butaca = @identificador;", conexion);
            comando.Parameters.AddWithValue("identificador", identificadorButaca.Trim());
            await comando.ExecuteNonQueryAsync();
        }

        public async Task<List<ButacaMalEstado>> ObtenerButacasMalEstadoAsync()
        {
            var butacas = new List<ButacaMalEstado>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using var comando = new NpgsqlCommand(
                "SELECT identificador_butaca, motivo, fecha_reporte FROM butacas_mal_estado ORDER BY identificador_butaca;",
                conexion);
            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                butacas.Add(new ButacaMalEstado
                {
                    IdentificadorButaca = lector.GetString(0),
                    Motivo = lector.GetString(1),
                    FechaReporte = lector.GetDateTime(2)
                });
            }

            return butacas;
        }

        private static string ConvertirTipoOcupanteABaseDeDatos(TipoOcupante tipo) => tipo switch
        {
            TipoOcupante.Graduado => "GRADUADO",
            TipoOcupante.AcompananteFamiliar => "ACOMPANANTE_FAMILIAR",
            TipoOcupante.Coordinador => "COORDINADOR",
            TipoOcupante.PadrinoMadrina => "PADRINO_MADRINA",
            TipoOcupante.AccesibilidadPrioritaria => "ACCESIBILIDAD_PRIORITARIA",
            TipoOcupante.EquipoTecnico => "EQUIPO_TECNICO",
            _ => throw new System.ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de ocupante no reconocido.")
        };

        private static ZonaFuncional MapearZona(string valor) => valor switch
        {
            "ACCESIBILIDAD_PRIORITARIA" => ZonaFuncional.AccesibilidadPrioritaria,
            "COORDINACION_PADRINOS" => ZonaFuncional.CoordinacionPadrinos,
            "TRANSMISION_TECNICA" => ZonaFuncional.TransmisionTecnica,
            _ => ZonaFuncional.General
        };

        private static EstadoOcupacion MapearEstado(string valor) => valor switch
        {
            "OCUPADA" => EstadoOcupacion.Ocupada,
            "BLOQUEADA" => EstadoOcupacion.Bloqueada,
            _ => EstadoOcupacion.Libre
        };
    }
}