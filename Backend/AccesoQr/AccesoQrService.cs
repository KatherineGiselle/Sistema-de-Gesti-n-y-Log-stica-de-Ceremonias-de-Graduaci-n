using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class EstacionEscaneo
    {
        public string? Id { get; set; }
        public string? Nombre { get; set; }
        public string? Tipo { get; set; }
    }

    public class SolicitudValidarAcceso
    {
        public string? Token { get; set; }
        public EstacionEscaneo? Estacion { get; set; }
    }

    public class SolicitudGenerarQr
    {
        public string? Carrera { get; set; }
    }

    public class ResultadoAcceso
    {
        public bool Ok { get; set; }
        public string Motivo { get; set; } = "";
        public string Mensaje { get; set; } = "";
        public string? Tipo { get; set; }
        public string? TipoTxt { get; set; }
        public string? Nombre { get; set; }
        public string? Carrera { get; set; }
        public string? Asiento { get; set; }
        public int Personas { get; set; }
        public string Hora { get; set; } = "";
        public string? Estacion { get; set; }
    }

    public class ResultadoGenerarQr
    {
        public int Alumnos { get; set; }
        public int Invitados { get; set; }
        public int Prioritarios { get; set; }
        public int Nuevos { get; set; }
        public int Revocados { get; set; }
    }

    public class ResumenQrCarrera
    {
        public string Carrera { get; set; } = "";
        public int Graduados { get; set; }
        public int InvitadosEsperados { get; set; }
        public int QrAlumnos { get; set; }
        public int QrInvitados { get; set; }
        public int QrPrioritarios { get; set; }
        public int Usados { get; set; }
        public bool Completo { get; set; }
    }

    public class GraduadoTarjetaQr
    {
        public string NombreCompleto { get; set; } = "";
        public string Carrera { get; set; } = "";
        public string? Fila { get; set; }
        public int? Asiento { get; set; }
    }

    public class TarjetaQr
    {
        public string Token { get; set; } = "";
        public string Tipo { get; set; } = "";
        public int Indice { get; set; } = 1;
        public int Personas { get; set; }
        public int TotalInvitados { get; set; }
        public bool Usado { get; set; }
        public GraduadoTarjetaQr Graduado { get; set; } = new();
    }


    public class AccesoQrService
    {
        private readonly string _cadenaConexion;
        private readonly Func<DateTime> _ahora;

        public AccesoQrService(string cadenaConexion, Func<DateTime>? reloj = null)
        {
            _cadenaConexion = cadenaConexion;
            _ahora = reloj ?? (() => DateTime.Now);
        }

        private const string BdGraduado = "GRADUADO", BdInvitados = "ACOMPANANTES", BdPrioritario = "PRIORITARIO";

        internal static string TipoFront(string tipoBd) => tipoBd switch
        {
            BdGraduado => "alumno",
            BdInvitados => "invitado",
            BdPrioritario => "prioritario",
            _ => tipoBd.ToLowerInvariant()
        };

        private static string TipoTexto(string tipoBd, int personas) => tipoBd switch
        {
            BdGraduado => "Graduado",
            BdInvitados => personas == 1 ? "Invitados (1 persona)" : $"Invitados ({personas} personas)",
            BdPrioritario => personas == 1 ? "Prioritario (1 persona)" : $"Prioritario ({personas} personas)",
            _ => tipoBd
        };

        private static string? TipoBdDeEstacion(string? tipoEstacion) => (tipoEstacion ?? "").Trim().ToLowerInvariant() switch
        {
            "alumno" or "graduado" or "alumnos" or "graduados" => BdGraduado,
            "invitado" or "invitados" or "acompanantes" => BdInvitados,
            "prioritario" or "prioritarios" => BdPrioritario,
            _ => null
        };

        public static string NombreEstacionPorTipo(string tipoEstacion) => TipoBdDeEstacion(tipoEstacion) switch
        {
            BdGraduado => "Graduados",
            BdInvitados => "Invitados",
            BdPrioritario => "Prioritario",
            _ => "Estación"
        };

        public static bool EsTipoEstacionValido(string? tipoEstacion) => TipoBdDeEstacion(tipoEstacion) != null;

        private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public static string NuevoToken(string tipoBd)
        {
            char letra = tipoBd switch { BdGraduado => 'A', BdInvitados => 'I', _ => 'P' };
            Span<byte> azar = stackalloc byte[20];
            RandomNumberGenerator.Fill(azar);
            var texto = new char[20];
            for (int i = 0; i < 20; i++) texto[i] = Alfabeto[azar[i] % 32];  
            return $"ITT-{letra}-{new string(texto)}";
        }

        public static string NormalizarToken(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return "";
            var limpio = new string(token.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            return limpio.Length > 64 ? limpio.Substring(0, 64) : limpio;
        }

        private static int IdEvento(string texto) =>
            int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : throw new ErrorApi("La ceremonia no existe.");

        public async Task<ResultadoGenerarQr> GenerarAsync(string idEventoTexto, string? carrera)
        {
            int idEvento = IdEvento(idEventoTexto);
            string? carreraCanonica = null;
            if (!string.IsNullOrWhiteSpace(carrera))
                carreraCanonica = ReglasFront.CarreraCanonica(carrera) ?? throw new ErrorApi("Esa carrera no está en el catálogo.");

            var resultado = new ResultadoGenerarQr();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();

            await using (var bloqueo = new NpgsqlCommand("SELECT 1 FROM evento WHERE id_evento = @ev FOR UPDATE;", conexion, tx))
            {
                bloqueo.Parameters.AddWithValue("ev", idEvento);
                if (await bloqueo.ExecuteScalarAsync() == null) throw new ErrorApi("La ceremonia no existe.");
            }

            var graduados = new List<(int id, int idCarrera, string carrera, int invitados, int prioritarios)>();
            await using (var cmd = new NpgsqlCommand(@"
                SELECT r.id_registro_importacion, r.id_carrera, cc.nombre_carrera, r.invitados_asignados, r.acompanantes_prioritarios
                  FROM registro_importacion r
                  JOIN carga_datos cd ON cd.id_carga = r.id_carga
                  JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                 WHERE cd.id_evento = @ev AND r.tipo_persona = 'GRADUADO';", conexion, tx))
            {
                cmd.Parameters.AddWithValue("ev", idEvento);
                await using var l = await cmd.ExecuteReaderAsync();
                while (await l.ReadAsync())
                {
                    string nombreCarrera = ReglasFront.NombreParaFront(l.GetString(2));
                    if (carreraCanonica != null && nombreCarrera != carreraCanonica) continue;
                    graduados.Add((l.GetInt32(0), l.GetInt32(1), nombreCarrera, l.GetInt32(3), l.GetInt32(4)));
                }
            }

            var existentes = new Dictionary<(int, string), (int idQr, bool usado)>();
            await using (var cmd = new NpgsqlCommand(@"
                SELECT id_registro_importacion, tipo_qr::text, id_qr, validado FROM codigo_qr WHERE id_evento = @ev;", conexion, tx))
            {
                cmd.Parameters.AddWithValue("ev", idEvento);
                await using var l = await cmd.ExecuteReaderAsync();
                while (await l.ReadAsync())
                    existentes[(l.GetInt32(0), l.GetString(1))] = (l.GetInt32(2), l.GetBoolean(3));
            }

            var aRevocar = new List<int>();
            foreach (var g in graduados)
            {
                foreach (var (tipo, debeTener) in new[] { (BdGraduado, true), (BdInvitados, g.invitados > 0), (BdPrioritario, g.prioritarios > 0) })
                {
                    bool tiene = existentes.TryGetValue((g.id, tipo), out var actual);
                    if (debeTener && !tiene)
                    {
                        await using var ins = new NpgsqlCommand(@"
                            INSERT INTO codigo_qr (id_evento, id_registro_importacion, id_carrera, tipo_qr, token_qr)
                            VALUES (@ev, @reg, @car, @tipo::tipo_qr_enum, @token)
                            ON CONFLICT (id_registro_importacion, tipo_qr) DO NOTHING;", conexion, tx);
                        ins.Parameters.AddWithValue("ev", idEvento);
                        ins.Parameters.AddWithValue("reg", g.id);
                        ins.Parameters.AddWithValue("car", g.idCarrera);
                        ins.Parameters.AddWithValue("tipo", tipo);
                        ins.Parameters.AddWithValue("token", NuevoToken(tipo));
                        resultado.Nuevos += await ins.ExecuteNonQueryAsync();
                    }
                    else if (!debeTener && tiene && !actual.usado)
                    {
                        aRevocar.Add(actual.idQr);
                    }
                }
            }

            if (aRevocar.Count > 0)
            {
                foreach (string sql in new[]
                {
                    "DELETE FROM qr_butacas WHERE id_qr = ANY(@ids);",
                    "UPDATE acceso_escaneo SET id_qr = NULL WHERE id_qr = ANY(@ids);",
                    "DELETE FROM codigo_qr WHERE id_qr = ANY(@ids);"
                })
                {
                    await using var cmd = new NpgsqlCommand(sql, conexion, tx);
                    cmd.Parameters.AddWithValue("ids", aRevocar.ToArray());
                    await cmd.ExecuteNonQueryAsync();
                }
                resultado.Revocados = aRevocar.Count;
            }

            var ids = graduados.Select(g => g.id).ToArray();
            await using (var cmd = new NpgsqlCommand(@"
                SELECT tipo_qr::text, count(*) FROM codigo_qr
                 WHERE id_evento = @ev AND id_registro_importacion = ANY(@ids) GROUP BY tipo_qr;", conexion, tx))
            {
                cmd.Parameters.AddWithValue("ev", idEvento);
                cmd.Parameters.AddWithValue("ids", ids);
                await using var l = await cmd.ExecuteReaderAsync();
                while (await l.ReadAsync())
                {
                    int n = Convert.ToInt32(l.GetInt64(1));
                    switch (l.GetString(0))
                    {
                        case BdGraduado: resultado.Alumnos = n; break;
                        case BdInvitados: resultado.Invitados = n; break;
                        case BdPrioritario: resultado.Prioritarios = n; break;
                    }
                }
            }

            await tx.CommitAsync();
            return resultado;
        }

        public async Task<List<ResumenQrCarrera>> ResumenAsync(string idEventoTexto)
        {
            int idEvento = IdEvento(idEventoTexto);
            var lista = new List<ResumenQrCarrera>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT cc.nombre_carrera,
                       count(r.id_registro_importacion)                                         AS graduados,
                       COALESCE(sum(r.invitados_asignados), 0)                                  AS invitados,
                       count(*) FILTER (WHERE r.invitados_asignados > 0)                        AS con_invitados,
                       count(*) FILTER (WHERE r.acompanantes_prioritarios > 0)                  AS con_prioritarios,
                       count(*) FILTER (WHERE EXISTS (SELECT 1 FROM codigo_qr q WHERE q.id_registro_importacion = r.id_registro_importacion AND q.tipo_qr = 'GRADUADO'))     AS qr_alumnos,
                       count(*) FILTER (WHERE EXISTS (SELECT 1 FROM codigo_qr q WHERE q.id_registro_importacion = r.id_registro_importacion AND q.tipo_qr = 'ACOMPANANTES'))  AS qr_invitados,
                       count(*) FILTER (WHERE EXISTS (SELECT 1 FROM codigo_qr q WHERE q.id_registro_importacion = r.id_registro_importacion AND q.tipo_qr = 'PRIORITARIO'))   AS qr_prioritarios,
                       (SELECT count(*) FROM codigo_qr q JOIN registro_importacion r2 ON r2.id_registro_importacion = q.id_registro_importacion
                         WHERE q.id_evento = @ev AND r2.id_carrera = ec.id_carrera AND q.validado)                                                                          AS usados
                  FROM evento_carreras ec
                  JOIN catalogo_carreras cc ON cc.id_carrera = ec.id_carrera
                  LEFT JOIN (registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga AND cd.id_evento = @ev)
                         ON r.id_carrera = ec.id_carrera AND r.tipo_persona = 'GRADUADO'
                 WHERE ec.id_evento = @ev
                 GROUP BY ec.id_carrera, ec.orden, cc.nombre_carrera
                 ORDER BY ec.orden;", conexion);
            cmd.Parameters.AddWithValue("ev", idEvento);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
            {
                int graduados = (int)l.GetInt64(1);
                int conInvitados = (int)l.GetInt64(3), conPrioritarios = (int)l.GetInt64(4);
                var fila = new ResumenQrCarrera
                {
                    Carrera = ReglasFront.NombreParaFront(l.GetString(0)),
                    Graduados = graduados,
                    InvitadosEsperados = Convert.ToInt32(l.GetValue(2), CultureInfo.InvariantCulture),
                    QrAlumnos = (int)l.GetInt64(5),
                    QrInvitados = (int)l.GetInt64(6),
                    QrPrioritarios = (int)l.GetInt64(7),
                    Usados = (int)l.GetInt64(8)
                };
                fila.Completo = graduados > 0 && fila.QrAlumnos == graduados && fila.QrInvitados == conInvitados && fila.QrPrioritarios == conPrioritarios;
                lista.Add(fila);
            }
            return lista;
        }

        public async Task<List<TarjetaQr>> CodigosAsync(string idEventoTexto, string? carrera)
        {
            int idEvento = IdEvento(idEventoTexto);
            string? carreraCanonica = string.IsNullOrWhiteSpace(carrera) ? null : ReglasFront.CarreraCanonica(carrera);
            var lista = new List<TarjetaQr>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT q.token_qr, q.tipo_qr::text, q.validado,
                       r.nombre_completo, cc.nombre_carrera, b.fila, b.numero_asiento,
                       r.invitados_asignados, r.acompanantes_prioritarios
                  FROM codigo_qr q
                  JOIN registro_importacion r ON r.id_registro_importacion = q.id_registro_importacion
                  JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                  LEFT JOIN evento_carreras ec ON ec.id_evento = q.id_evento AND ec.id_carrera = r.id_carrera
                  LEFT JOIN aforo_logistico a ON a.id_registro_importacion = r.id_registro_importacion
                                             AND a.id_evento = q.id_evento AND a.tipo_ocupante = 'GRADUADO'
                  LEFT JOIN catalogo_butacas b ON b.id_butaca = a.id_butaca
                 WHERE q.id_evento = @ev
                 ORDER BY ec.orden, r.apellido_paterno, r.apellido_materno, r.nombre_pila, r.id_registro_importacion,
                          CASE q.tipo_qr WHEN 'GRADUADO' THEN 0 WHEN 'ACOMPANANTES' THEN 1 ELSE 2 END;", conexion);
            cmd.Parameters.AddWithValue("ev", idEvento);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
            {
                string nombreCarrera = ReglasFront.NombreParaFront(l.GetString(4));
                if (carreraCanonica != null && nombreCarrera != carreraCanonica) continue;
                string tipoBd = l.GetString(1);
                int invitados = l.GetInt32(7), prioritarios = l.GetInt32(8);
                lista.Add(new TarjetaQr
                {
                    Token = l.GetString(0),
                    Tipo = TipoFront(tipoBd),
                    Usado = l.GetBoolean(2),
                    Personas = tipoBd == BdGraduado ? 1 : tipoBd == BdInvitados ? invitados : prioritarios,
                    TotalInvitados = invitados,
                    Graduado = new GraduadoTarjetaQr
                    {
                        NombreCompleto = l.GetString(3),
                        Carrera = nombreCarrera,
                        Fila = l.IsDBNull(5) ? null : l.GetString(5).Trim(),
                        Asiento = l.IsDBNull(6) ? null : l.GetInt32(6)
                    }
                });
            }
            return lista;
        }

        public async Task<ResultadoAcceso> ValidarAsync(string idEventoTexto, SolicitudValidarAcceso datos)
        {
            int idEvento = IdEvento(idEventoTexto);
            string? tipoEstacionBd = TipoBdDeEstacion(datos.Estacion?.Tipo)
                ?? throw new ErrorApi("Elige el tipo de estación (alumnos, invitados o prioritario).");
            string nombreEstacion = ReglasFront.Limpio(datos.Estacion?.Nombre);
            if (nombreEstacion.Length == 0) nombreEstacion = NombreEstacionPorTipo(datos.Estacion!.Tipo!);
            if (nombreEstacion.Length > 60) nombreEstacion = nombreEstacion.Substring(0, 60);
            return await ValidarInternoAsync(idEvento, NormalizarToken(datos.Token), tipoEstacionBd, nombreEstacion);
        }

        private async Task<ResultadoAcceso> ValidarInternoAsync(int idEvento, string token, string tipoEstacionBd, string nombreEstacion)
        {
            DateTime ahora = _ahora();
            var r = new ResultadoAcceso { Hora = ahora.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), Estacion = nombreEstacion };

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();

            if (token.Length == 0)
            {
                r.Motivo = "no_existe"; r.Mensaje = "No se leyó ningún código.";
                await RegistrarAsync(conexion, tx, idEvento, null, "(vacío)", r, ahora);
                await tx.CommitAsync();
                return r;
            }

            // --- Datos del código ---
            int? idQr = null; int eventoDelQr = 0; string tipoBd = ""; bool usado = false;
            DateTime? usadoEn = null; string? usadoEstacion = null;
            DateTime fechaCeremonia = default; int minutosApertura = 30; DateTime? entradaGeneral = null;
            TimeSpan? horarioInicio = null, horarioFin = null; string nombreEventoQr = "";
            int invitados = 0, prioritarios = 0;

            await using (var cmd = new NpgsqlCommand(@"
                SELECT q.id_qr, q.id_evento, q.tipo_qr::text, q.validado, q.fecha_validacion_acceso, q.estacion_validacion,
                       r.nombre_completo, cc.nombre_carrera, b.fila, b.numero_asiento,
                       r.invitados_asignados, r.acompanantes_prioritarios,
                       e.fecha_ceremonia, e.minutos_apertura_acceso, e.entrada_general_abierta_en, e.nombre_evento,
                       ec.horario_inicio, ec.horario_fin
                  FROM codigo_qr q
                  JOIN registro_importacion r ON r.id_registro_importacion = q.id_registro_importacion
                  JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                  JOIN evento e ON e.id_evento = q.id_evento
                  LEFT JOIN evento_carreras ec ON ec.id_evento = q.id_evento AND ec.id_carrera = r.id_carrera
                  LEFT JOIN aforo_logistico a ON a.id_registro_importacion = r.id_registro_importacion
                                             AND a.id_evento = q.id_evento AND a.tipo_ocupante = 'GRADUADO'
                  LEFT JOIN catalogo_butacas b ON b.id_butaca = a.id_butaca
                 WHERE q.token_qr = @token;", conexion, tx))
            {
                cmd.Parameters.AddWithValue("token", token);
                await using var l = await cmd.ExecuteReaderAsync();
                if (await l.ReadAsync())
                {
                    idQr = l.GetInt32(0); eventoDelQr = l.GetInt32(1); tipoBd = l.GetString(2); usado = l.GetBoolean(3);
                    usadoEn = l.IsDBNull(4) ? null : l.GetDateTime(4);
                    usadoEstacion = l.IsDBNull(5) ? null : l.GetString(5);
                    r.Nombre = l.GetString(6);
                    r.Carrera = ReglasFront.NombreParaFront(l.GetString(7));
                    if (!l.IsDBNull(8) && !l.IsDBNull(9)) r.Asiento = l.GetString(8).Trim() + l.GetInt32(9).ToString(CultureInfo.InvariantCulture);
                    invitados = l.GetInt32(10); prioritarios = l.GetInt32(11);
                    fechaCeremonia = l.GetDateTime(12); minutosApertura = l.GetInt32(13);
                    entradaGeneral = l.IsDBNull(14) ? null : l.GetDateTime(14);
                    nombreEventoQr = l.GetString(15);
                    horarioInicio = l.IsDBNull(16) ? null : l.GetTimeSpan(16);
                    horarioFin = l.IsDBNull(17) ? null : l.GetTimeSpan(17);
                }
            }

            if (idQr == null)
            {
                r.Motivo = "no_existe"; r.Mensaje = "Código no reconocido: no pertenece al sistema.";
                await RegistrarAsync(conexion, tx, idEvento, null, token, r, ahora);
                await tx.CommitAsync();
                return r;
            }

            int personas = tipoBd == BdGraduado ? 1 : tipoBd == BdInvitados ? invitados : prioritarios;
            r.Tipo = TipoFront(tipoBd);
            r.TipoTxt = TipoTexto(tipoBd, personas);
            r.Personas = personas;

            if (eventoDelQr != idEvento)
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "otra_ceremonia",
                    $"Este código es de otra ceremonia: {nombreEventoQr}.");

            if (tipoBd != tipoEstacionBd)
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "tipo_incorrecto", tipoBd switch
                {
                    BdGraduado => "Este código es de GRADUADO: debe pasar por la estación de graduados.",
                    BdInvitados => "Este código es de INVITADOS: debe pasar por la estación de invitados.",
                    _ => "Este código es PRIORITARIO: debe pasar por la estación prioritaria."
                });

            if (personas <= 0)
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "revocado",
                    "Este código ya no tiene invitados asignados. Consulta con coordinación.");

            if (ahora.Date < fechaCeremonia.Date)
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "antes_del_evento",
                    $"Código válido. Es para la ceremonia del {fechaCeremonia:dd/MM/yyyy}; la entrada se registra ese día.");
            if (ahora.Date > fechaCeremonia.Date)
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "evento_pasado",
                    $"La ceremonia de este código fue el {fechaCeremonia:dd/MM/yyyy}.");

            DateTime inicio = horarioInicio.HasValue ? fechaCeremonia.Date + horarioInicio.Value : fechaCeremonia;
            DateTime apertura = inicio.AddMinutes(-minutosApertura);
            bool abiertaAMano = entradaGeneral.HasValue && entradaGeneral.Value <= ahora;
            if (ahora < apertura && !abiertaAMano)
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "aun_no_abre",
                    $"Código válido, pero la entrada abre a las {apertura:HH:mm}.");
            if (horarioFin.HasValue && ahora > fechaCeremonia.Date + horarioFin.Value)
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "fuera_de_horario",
                    $"El horario de acceso de {r.Carrera} terminó a las {horarioFin.Value:hh\\:mm}.");

            bool gane;
            await using (var marcar = new NpgsqlCommand(@"
                UPDATE codigo_qr
                   SET validado = TRUE, fecha_validacion_acceso = @ahora, estacion_validacion = @estacion
                 WHERE id_qr = @id AND NOT validado
                RETURNING id_qr;", conexion, tx))
            {
                marcar.Parameters.AddWithValue("ahora", ahora);
                marcar.Parameters.AddWithValue("estacion", r.Estacion ?? "");
                marcar.Parameters.AddWithValue("id", idQr.Value);
                gane = await marcar.ExecuteScalarAsync() != null;
            }

            if (!gane)
            {
                await using (var cmd = new NpgsqlCommand("SELECT fecha_validacion_acceso, estacion_validacion FROM codigo_qr WHERE id_qr = @id;", conexion, tx))
                {
                    cmd.Parameters.AddWithValue("id", idQr.Value);
                    await using var l = await cmd.ExecuteReaderAsync();
                    if (await l.ReadAsync())
                    {
                        usadoEn = l.IsDBNull(0) ? usadoEn : l.GetDateTime(0);
                        usadoEstacion = l.IsDBNull(1) ? usadoEstacion : l.GetString(1);
                    }
                }
                string cuando = usadoEn.HasValue ? usadoEn.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "antes";
                return await RechazarAsync(conexion, tx, idEvento, idQr, token, r, ahora, "ya_usado",
                    $"Código ya utilizado a las {cuando}{(string.IsNullOrEmpty(usadoEstacion) ? "" : " en " + usadoEstacion)}.");
            }

            r.Ok = true; r.Motivo = "ok";
            r.Mensaje = tipoBd == BdGraduado ? "Acceso permitido" : $"Acceso permitido: {personas} persona{(personas == 1 ? "" : "s")}";
            await RegistrarAsync(conexion, tx, idEvento, idQr, token, r, ahora);
            await tx.CommitAsync();
            return r;
        }

        private static async Task<ResultadoAcceso> RechazarAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento, int? idQr,
            string token, ResultadoAcceso r, DateTime ahora, string motivo, string mensaje)
        {
            r.Ok = false; r.Motivo = motivo; r.Mensaje = mensaje;
            await RegistrarAsync(c, t, idEvento, idQr, token, r, ahora);
            await t.CommitAsync();
            return r;
        }

        private static async Task RegistrarAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento, int? idQr, string token, ResultadoAcceso r, DateTime ahora)
        {
            await using var cmd = new NpgsqlCommand(@"
                INSERT INTO acceso_escaneo (id_evento, id_qr, token_recibido, resultado, estacion, personas, fecha_escaneo)
                VALUES (@ev, @qr, @token, @resultado, @estacion, @personas, @fecha);", c, t);
            cmd.Parameters.AddWithValue("ev", idEvento);
            cmd.Parameters.AddWithValue("qr", idQr.HasValue ? (object)idQr.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("token", token.Length > 64 ? token.Substring(0, 64) : token);
            cmd.Parameters.AddWithValue("resultado", r.Motivo);
            cmd.Parameters.AddWithValue("estacion", (object?)r.Estacion ?? DBNull.Value);
            cmd.Parameters.AddWithValue("personas", r.Ok ? r.Personas : 0);
            cmd.Parameters.AddWithValue("fecha", ahora);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<List<ResultadoAcceso>> AccesosAsync(string idEventoTexto, int limite)
        {
            int idEvento = IdEvento(idEventoTexto);
            limite = Math.Clamp(limite, 1, 2000);
            var lista = new List<ResultadoAcceso>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT a.resultado, a.estacion, a.personas, a.fecha_escaneo,
                       q.tipo_qr::text, r.nombre_completo, cc.nombre_carrera, b.fila, b.numero_asiento,
                       r.invitados_asignados, r.acompanantes_prioritarios
                  FROM acceso_escaneo a
                  LEFT JOIN codigo_qr q ON q.id_qr = a.id_qr
                  LEFT JOIN registro_importacion r ON r.id_registro_importacion = q.id_registro_importacion
                  LEFT JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                  LEFT JOIN aforo_logistico al ON al.id_registro_importacion = r.id_registro_importacion
                                              AND al.id_evento = q.id_evento AND al.tipo_ocupante = 'GRADUADO'
                  LEFT JOIN catalogo_butacas b ON b.id_butaca = al.id_butaca
                 WHERE a.id_evento = @ev
                 ORDER BY a.id_escaneo DESC
                 LIMIT @limite;", conexion);
            cmd.Parameters.AddWithValue("ev", idEvento);
            cmd.Parameters.AddWithValue("limite", limite);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
            {
                string motivo = l.GetString(0);
                string? tipoBd = l.IsDBNull(4) ? null : l.GetString(4);
                int personas = tipoBd == null ? 0 : tipoBd == BdGraduado ? 1 : tipoBd == BdInvitados ? l.GetInt32(9) : l.GetInt32(10);
                lista.Add(new ResultadoAcceso
                {
                    Ok = motivo == "ok",
                    Motivo = motivo,
                    Mensaje = MensajeCorto(motivo),
                    Estacion = l.IsDBNull(1) ? null : l.GetString(1),
                    Personas = l.GetInt32(2) > 0 ? l.GetInt32(2) : personas,
                    Hora = l.GetDateTime(3).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    Tipo = tipoBd == null ? null : TipoFront(tipoBd),
                    TipoTxt = tipoBd == null ? null : TipoTexto(tipoBd, personas),
                    Nombre = l.IsDBNull(5) ? null : l.GetString(5),
                    Carrera = l.IsDBNull(6) ? null : ReglasFront.NombreParaFront(l.GetString(6)),
                    Asiento = l.IsDBNull(7) || l.IsDBNull(8) ? null : l.GetString(7).Trim() + l.GetInt32(8).ToString(CultureInfo.InvariantCulture)
                });
            }
            return lista;
        }

        private static string MensajeCorto(string motivo) => motivo switch
        {
            "ok" => "Acceso permitido",
            "no_existe" => "Código no reconocido",
            "otra_ceremonia" => "Es de otra ceremonia",
            "tipo_incorrecto" => "Estación equivocada",
            "antes_del_evento" => "Válido, pero aún no es el día",
            "evento_pasado" => "La ceremonia ya pasó",
            "aun_no_abre" => "Aún no abre la entrada",
            "fuera_de_horario" => "Fuera del horario de su carrera",
            "ya_usado" => "Código ya utilizado",
            "revocado" => "Código sin invitados",
            _ => motivo
        };

        public async Task<object> AbrirEntradaGeneralAsync(string idEventoTexto, bool abrir)
        {
            int idEvento = IdEvento(idEventoTexto);
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "UPDATE evento SET entrada_general_abierta_en = @valor WHERE id_evento = @ev RETURNING entrada_general_abierta_en;", conexion);
            cmd.Parameters.AddWithValue("valor", abrir ? (object)_ahora() : DBNull.Value);
            cmd.Parameters.AddWithValue("ev", idEvento);
            object? valor = await cmd.ExecuteScalarAsync();
            if (valor == null) throw new ErrorApi("La ceremonia no existe.");
            return new { abierta = abrir, desde = abrir ? ((DateTime)valor).ToString("HH:mm", CultureInfo.InvariantCulture) : null };
        }

        public async Task<string?> NombreEventoAsync(int idEvento)
        {
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT nombre_evento FROM evento WHERE id_evento = @ev;", conexion);
            cmd.Parameters.AddWithValue("ev", idEvento);
            return await cmd.ExecuteScalarAsync() as string;
        }

        public Task<ResultadoAcceso> ValidarDesdeCelularAsync(int idEvento, string? token, string tipoEstacion, string nombreEstacion)
        {
            string tipoBd = TipoBdDeEstacion(tipoEstacion) ?? throw new ErrorApi("Estación no válida.");
            if (nombreEstacion.Length > 60) nombreEstacion = nombreEstacion.Substring(0, 60);
            return ValidarInternoAsync(idEvento, NormalizarToken(token), tipoBd, nombreEstacion);
        }
    }
}