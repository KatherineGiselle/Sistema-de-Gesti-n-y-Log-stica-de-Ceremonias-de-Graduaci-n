using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class ErrorApi : Exception
    {
        public string? Codigo { get; }
        public ErrorApi(string mensaje) : base(mensaje) { }
        public ErrorApi(string mensaje, string codigo) : base(mensaje) { Codigo = codigo; }
    }

    public class SolicitudCrearEvento
    {
        public string? Nombre { get; set; }
        public string? Fecha { get; set; }   
        public string? Hora { get; set; }   
        public List<string>? Carreras { get; set; }

        public bool? Emergencia { get; set; }
    }

    public class SolicitudEditarEvento
    {
        public string? Nombre { get; set; }
        public string? Fecha { get; set; }
        public string? Hora { get; set; }
        public List<string>? Carreras { get; set; }

        public bool? QuitarAlumnos { get; set; }
    }

    public class EventoFront
    {
        public string Id { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Fecha { get; set; } = "";
        public string Hora { get; set; } = "";
        public List<string> Carreras { get; set; } = new();
        public decimal? Pases { get; set; }
        public string? PasesFuente { get; set; }
        public string Semestre { get; set; } = "";
        public long TotalGraduados { get; set; }
        public long TotalInvitados { get; set; }
        public long ButacasOcupadas { get; set; }
        public long ButacasLibres { get; set; }
        public int CapacidadTeatro { get; set; }
        public bool Emergencia { get; set; }
    }

    public class EventosFrontService
    {
        private readonly string _cadenaConexion;

        public EventosFrontService(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }

        public List<string> ObtenerCarreras() => ReglasFront.CarrerasFront.ToList();

        public async Task<List<EventoFront>> ObtenerEventosAsync() => await LeerEventosAsync(null);

        private async Task<List<EventoFront>> LeerEventosAsync(int? idEvento)
        {
            var eventos = new List<EventoFront>();
            string filtroEvento = idEvento.HasValue ? "WHERE e.id_evento = @id" : "";
            string filtroCarreras = idEvento.HasValue ? "WHERE ec.id_evento = @id" : "";

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();

            await using (var comando = new NpgsqlCommand($@"
                SELECT e.id_evento, e.nombre_evento, e.fecha_ceremonia,
                       e.pases_por_graduado, e.pases_fuente, e.capacidad_total_recinto, e.es_emergencia,
                       (SELECT count(*)
                          FROM registro_importacion r JOIN carga_datos c ON c.id_carga = r.id_carga
                         WHERE c.id_evento = e.id_evento AND r.tipo_persona = 'GRADUADO') AS graduados,
                       (SELECT COALESCE(SUM(r.invitados_asignados), 0)
                          FROM registro_importacion r JOIN carga_datos c ON c.id_carga = r.id_carga
                         WHERE c.id_evento = e.id_evento AND r.tipo_persona = 'GRADUADO') AS invitados
                  FROM evento e
                  {filtroEvento}
                 ORDER BY e.fecha_ceremonia, e.id_evento;", conexion))
            {
                if (idEvento.HasValue) comando.Parameters.AddWithValue("id", idEvento.Value);

                await using var lector = await comando.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                {
                    DateTime fecha = lector.GetDateTime(2);
                    int capacidad = lector.GetInt32(5);
                    bool emergencia = lector.GetBoolean(6);
                    long graduados = lector.GetInt64(7);
                    long invitados = lector.GetInt64(8);
                    long ocupadas = graduados + invitados;

                    eventos.Add(new EventoFront
                    {
                        Id = lector.GetInt32(0).ToString(CultureInfo.InvariantCulture),
                        Nombre = lector.GetString(1),
                        Fecha = fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        Hora = fecha.ToString("HH:mm", CultureInfo.InvariantCulture),
                        Pases = lector.IsDBNull(3) ? null : lector.GetDecimal(3),
                        PasesFuente = lector.IsDBNull(4) ? null : lector.GetString(4),
                        Semestre = ReglasFront.Semestre(fecha),
                        TotalGraduados = graduados,
                        TotalInvitados = invitados,
                        ButacasOcupadas = ocupadas,
                        ButacasLibres = Math.Max(capacidad - ocupadas, 0),
                        CapacidadTeatro = capacidad,
                        Emergencia = emergencia
                    });
                }
            }

            var carrerasPorEvento = new Dictionary<string, List<string>>();
            await using (var comando = new NpgsqlCommand($@"
                SELECT ec.id_evento, c.nombre_carrera
                  FROM evento_carreras ec
                  JOIN catalogo_carreras c ON c.id_carrera = ec.id_carrera
                  {filtroCarreras}
                 ORDER BY ec.id_evento, ec.orden, c.id_carrera;", conexion))
            {
                if (idEvento.HasValue) comando.Parameters.AddWithValue("id", idEvento.Value);

                await using var lector = await comando.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                {
                    string clave = lector.GetInt32(0).ToString(CultureInfo.InvariantCulture);
                    if (!carrerasPorEvento.TryGetValue(clave, out var lista))
                        carrerasPorEvento[clave] = lista = new List<string>();
                    lista.Add(ReglasFront.NombreParaFront(lector.GetString(1)));
                }
            }

            foreach (var evento in eventos)
                if (carrerasPorEvento.TryGetValue(evento.Id, out var carreras))
                    evento.Carreras = carreras;

            return eventos;
        }


        private class EventoValidado
        {
            public List<string> Carreras = new();
            public DateTime Fecha;
            public string Nombre = "";
            public bool Emergencia;
        }

        /// <summary>Validaciones que no necesitan la base de datos (mismos mensajes que el backend simulado del front).</summary>
        private static EventoValidado ValidarSolicitud(SolicitudCrearEvento datos)
        {
            if (string.IsNullOrWhiteSpace(datos.Fecha) || string.IsNullOrWhiteSpace(datos.Hora))
                throw new ErrorApi("Indica la fecha y la hora del evento.");

            var carreras = datos.Carreras ?? new List<string>();
            if (carreras.Count < 1)
                throw new ErrorApi("Agrega al menos una carrera.");
            if (carreras.Count > ReglasFront.MaxCarrerasPorEvento)
                throw new ErrorApi($"Máximo {ReglasFront.MaxCarrerasPorEvento} carreras por evento.");
            if (carreras.Distinct(StringComparer.Ordinal).Count() != carreras.Count)
                throw new ErrorApi("Hay carreras repetidas.");
            if (carreras.Any(c => !ReglasFront.EsCarreraFront(c)))
                throw new ErrorApi("Hay una carrera que no está en el catálogo.");

            if (!DateTime.TryParseExact(
                    datos.Fecha.Trim() + " " + datos.Hora.Trim(),
                    new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fechaCeremonia))
                throw new ErrorApi("La fecha u hora no tienen un formato válido.");

            string nombre = ReglasFront.Limpio(datos.Nombre);
            if (nombre.Length == 0) nombre = ReglasFront.NombreEvento(fechaCeremonia);
            if (nombre.Length > 150) throw new ErrorApi("El nombre de la ceremonia es demasiado largo (máximo 150 caracteres).");

            return new EventoValidado
            {
                Carreras = carreras.ToList(),
                Fecha = fechaCeremonia,
                Nombre = nombre,
                Emergencia = datos.Emergencia ?? false
            };
        }

        public async Task<EventoFront> CrearEventoAsync(SolicitudCrearEvento datos)
        {
            EventoValidado v = ValidarSolicitud(datos);

            int idEvento;
            await using (var conexion = new NpgsqlConnection(_cadenaConexion))
            {
                await conexion.OpenAsync();
                await using var transaccion = await conexion.BeginTransactionAsync();
                idEvento = await InsertarEventoAsync(conexion, transaccion, v);
                await transaccion.CommitAsync();
            }

            return (await LeerEventosAsync(idEvento)).First();
        }

        public async Task<List<EventoFront>> CrearEventosAsync(List<SolicitudCrearEvento> solicitudes)
        {
            if (solicitudes.Count == 0) throw new ErrorApi("No hay ceremonias que crear.");
            var validadas = solicitudes.Select(ValidarSolicitud).ToList();

            var ids = new List<int>();
            await using (var conexion = new NpgsqlConnection(_cadenaConexion))
            {
                await conexion.OpenAsync();
                await using var transaccion = await conexion.BeginTransactionAsync();
                foreach (EventoValidado v in validadas)
                    ids.Add(await InsertarEventoAsync(conexion, transaccion, v));
                await transaccion.CommitAsync();
            }

            var todos = await LeerEventosAsync(null);
            return ids.Select(id => todos.First(e => e.Id == id.ToString(CultureInfo.InvariantCulture))).ToList();
        }

        internal static async Task ValidarTurnoAsync(NpgsqlConnection conexion, NpgsqlTransaction tx, DateTime fecha, int? excluirId)
        {
            var mismoDia = new List<(string nombre, DateTime fecha)>();
            await using (var cmd = new NpgsqlCommand(@"
                SELECT nombre_evento, fecha_ceremonia FROM evento
                 WHERE fecha_ceremonia >= @d AND fecha_ceremonia < @d + INTERVAL '1 day' AND id_evento <> @ex
                 ORDER BY fecha_ceremonia;", conexion, tx))
            {
                cmd.Parameters.AddWithValue("d", fecha.Date);
                cmd.Parameters.AddWithValue("ex", excluirId ?? -1);
                await using var lector = await cmd.ExecuteReaderAsync();
                while (await lector.ReadAsync()) mismoDia.Add((lector.GetString(0), lector.GetDateTime(1)));
            }
            string dia = fecha.ToString("dddd d 'de' MMMM", new CultureInfo("es-MX"));
            if (mismoDia.Count >= ReglasFront.MaxCeremoniasPorDia)
                throw new ErrorApi($"El {dia} ya tiene {mismoDia.Count} ceremonias ({string.Join(" y ", mismoDia.Select(m => $"“{m.nombre}”"))}). " +
                                   $"Máximo {ReglasFront.MaxCeremoniasPorDia} por día: una en la mañana y otra en la tarde.");
            string turno = ReglasFront.Turno(fecha);
            foreach (var m in mismoDia)
                if (ReglasFront.Turno(m.fecha) == turno)
                    throw new ErrorApi($"El {dia} ya tiene ceremonia en la {turno.ToLowerInvariant()}: “{m.nombre}” ({m.fecha:HH:mm}). " +
                                       (turno == "Mañana"
                                           ? $"Ponla en la tarde (desde las {ReglasFront.HoraInicioTarde}:00) o en otro día."
                                           : $"Ponla en la mañana (antes de las {ReglasFront.HoraInicioTarde}:00) o en otro día."));
        }

        private static async Task<int> InsertarEventoAsync(NpgsqlConnection conexion, NpgsqlTransaction transaccion, EventoValidado v)
        {
            await using (var bloqueo = new NpgsqlCommand("SELECT pg_advisory_xact_lock(80002);", conexion, transaccion))
                await bloqueo.ExecuteScalarAsync();

            var idsPorClave = new Dictionary<string, int>();
            await using (var comando = new NpgsqlCommand("SELECT id_carrera, nombre_carrera FROM catalogo_carreras;", conexion, transaccion))
            await using (var lector = await comando.ExecuteReaderAsync())
            {
                while (await lector.ReadAsync())
                    idsPorClave[ReglasFront.NormalizarCarrera(lector.GetString(1))] = lector.GetInt32(0);
            }

            var idsCarreras = new List<int>();
            foreach (string carrera in v.Carreras)
            {
                if (!idsPorClave.TryGetValue(ReglasFront.NormalizarCarrera(carrera), out int idCarrera))
                    throw new ErrorApi($"La carrera \"{carrera}\" no está en el catálogo de la base de datos. Revisa que se hayan aplicado las migraciones.");
                idsCarreras.Add(idCarrera);
            }

            await ValidarTurnoAsync(conexion, transaccion, v.Fecha, null);

            string semestre = ReglasFront.Semestre(v.Fecha);
            var delSemestre = new List<(int id, string nombre, bool emergencia)>();
            await using (var comando = new NpgsqlCommand("SELECT id_evento, nombre_evento, fecha_ceremonia, es_emergencia FROM evento;", conexion, transaccion))
            await using (var lector = await comando.ExecuteReaderAsync())
            {
                while (await lector.ReadAsync())
                    if (ReglasFront.Semestre(lector.GetDateTime(2)) == semestre)
                        delSemestre.Add((lector.GetInt32(0), lector.GetString(1), lector.GetBoolean(3)));
            }

            int ordinarias = delSemestre.Count(e => !e.emergencia);
            if (delSemestre.Count >= ReglasFront.MaxCeremoniasSemestre)
                throw new ErrorApi($"El semestre {semestre} ya tiene {ReglasFront.MaxCeremoniasSemestre} ceremonias ({ReglasFront.MaxCeremoniasOrdinarias} ordinarias y 1 de emergencia). No se pueden crear más.");
            if (!v.Emergencia && ordinarias >= ReglasFront.MaxCeremoniasOrdinarias)
                throw new ErrorApi($"El semestre {semestre} ya tiene las {ReglasFront.MaxCeremoniasOrdinarias} ceremonias ordinarias. Una ceremonia más se considera de EMERGENCIA: confírmalo para crearla.");
            if (v.Emergencia && ordinarias < ReglasFront.MaxCeremoniasOrdinarias)
                throw new ErrorApi($"Solo se puede crear una ceremonia de emergencia cuando el semestre {semestre} ya tiene sus {ReglasFront.MaxCeremoniasOrdinarias} ceremonias ordinarias (ahora tiene {ordinarias}).");

            if (delSemestre.Count > 0)
            {
                var carrerasOcupadas = new Dictionary<string, string>();   
                await using var comando = new NpgsqlCommand(@"
                    SELECT ec.id_evento, c.nombre_carrera
                      FROM evento_carreras ec JOIN catalogo_carreras c ON c.id_carrera = ec.id_carrera;", conexion, transaccion);
                await using var lector = await comando.ExecuteReaderAsync();
                var nombres = delSemestre.ToDictionary(e => e.id, e => e.nombre);
                while (await lector.ReadAsync())
                    if (nombres.TryGetValue(lector.GetInt32(0), out string? nombreEvento))
                        carrerasOcupadas[ReglasFront.NombreParaFront(lector.GetString(1))] = nombreEvento;

                foreach (string carrera in v.Carreras)
                    if (carrerasOcupadas.TryGetValue(carrera, out string? donde))
                        throw new ErrorApi($"La carrera “{carrera}” ya está en la ceremonia “{donde}” de este semestre. Una carrera solo puede estar en una ceremonia.");
            }

            int idEvento;
            await using (var comando = new NpgsqlCommand(@"
                INSERT INTO evento (nombre_evento, fecha_ceremonia, semestre, es_emergencia)
                VALUES (@nombre, @fecha, @semestre, @emergencia)
                RETURNING id_evento;", conexion, transaccion))
            {
                comando.Parameters.AddWithValue("nombre", v.Nombre);
                comando.Parameters.AddWithValue("fecha", v.Fecha);
                comando.Parameters.AddWithValue("semestre", semestre);
                comando.Parameters.AddWithValue("emergencia", v.Emergencia);
                idEvento = (int)(await comando.ExecuteScalarAsync())!;
            }

            for (int posicion = 0; posicion < idsCarreras.Count; posicion++)
            {
                await using var comando = new NpgsqlCommand(@"
                    INSERT INTO evento_carreras (id_evento, id_carrera, orden)
                    VALUES (@evento, @carrera, @orden);", conexion, transaccion);
                comando.Parameters.AddWithValue("evento", idEvento);
                comando.Parameters.AddWithValue("carrera", idsCarreras[posicion]);
                comando.Parameters.AddWithValue("orden", posicion);
                await comando.ExecuteNonQueryAsync();
            }

            return idEvento;
        }

        public const string CodigoCarreraConAlumnos = "CARRERA_CON_ALUMNOS";

        public async Task<EventoFront> EditarEventoAsync(string idTexto, SolicitudEditarEvento datos)
        {
            if (!int.TryParse(idTexto, NumberStyles.None, CultureInfo.InvariantCulture, out int idEvento))
                throw new ErrorApi("La ceremonia no existe.");
            if (datos.Nombre == null && datos.Fecha == null && datos.Hora == null && datos.Carreras == null)
                throw new ErrorApi("No hay cambios que guardar.");

            if (datos.Carreras != null)
            {
                if (datos.Carreras.Count < 1) throw new ErrorApi("Agrega al menos una carrera.");
                if (datos.Carreras.Count > ReglasFront.MaxCarrerasPorEvento)
                    throw new ErrorApi($"Máximo {ReglasFront.MaxCarrerasPorEvento} carreras por evento.");
                if (datos.Carreras.Distinct(StringComparer.Ordinal).Count() != datos.Carreras.Count)
                    throw new ErrorApi("Hay carreras repetidas.");
                if (datos.Carreras.Any(c => !ReglasFront.EsCarreraFront(c)))
                    throw new ErrorApi("Hay una carrera que no está en el catálogo.");
            }
            if ((datos.Fecha != null && string.IsNullOrWhiteSpace(datos.Fecha)) ||
                (datos.Hora != null && string.IsNullOrWhiteSpace(datos.Hora)))
                throw new ErrorApi("Indica la fecha y la hora del evento.");

            await using (var conexion = new NpgsqlConnection(_cadenaConexion))
            {
                await conexion.OpenAsync();
                await using var tx = await conexion.BeginTransactionAsync();

                await using (var bloqueo = new NpgsqlCommand("SELECT pg_advisory_xact_lock(80002);", conexion, tx))
                    await bloqueo.ExecuteScalarAsync();

                string nombreActual;
                DateTime fechaActual;
                bool emergencia;
                await using (var cmd = new NpgsqlCommand(
                    "SELECT nombre_evento, fecha_ceremonia, es_emergencia FROM evento WHERE id_evento = @id FOR UPDATE;", conexion, tx))
                {
                    cmd.Parameters.AddWithValue("id", idEvento);
                    await using var lector = await cmd.ExecuteReaderAsync();
                    if (!await lector.ReadAsync()) throw new ErrorApi("La ceremonia no existe.");
                    nombreActual = lector.GetString(0);
                    fechaActual = lector.GetDateTime(1);
                    emergencia = lector.GetBoolean(2);
                }

                DateTime fechaNueva = fechaActual;
                if (datos.Fecha != null || datos.Hora != null)
                {
                    string f = ReglasFront.Limpio(datos.Fecha ?? fechaActual.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    string h = ReglasFront.Limpio(datos.Hora ?? fechaActual.ToString("HH:mm", CultureInfo.InvariantCulture));
                    if (!DateTime.TryParseExact(f + " " + h, new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss" },
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out fechaNueva))
                        throw new ErrorApi("La fecha u hora no tienen un formato válido.");
                }

                string nombreNuevo = nombreActual;
                if (datos.Nombre != null)
                {
                    nombreNuevo = ReglasFront.Limpio(datos.Nombre);
                    if (nombreNuevo.Length == 0) nombreNuevo = ReglasFront.NombreEvento(fechaNueva);
                }
                else if (nombreActual == ReglasFront.NombreEvento(fechaActual))
                {
                    nombreNuevo = ReglasFront.NombreEvento(fechaNueva);  
                }
                if (nombreNuevo.Length > 150) throw new ErrorApi("El nombre de la ceremonia es demasiado largo (máximo 150 caracteres).");

                var actuales = new List<(int id, string nombre)>();
                await using (var cmd = new NpgsqlCommand(@"
                    SELECT c.id_carrera, c.nombre_carrera
                      FROM evento_carreras ec JOIN catalogo_carreras c ON c.id_carrera = ec.id_carrera
                     WHERE ec.id_evento = @id ORDER BY ec.orden, c.id_carrera;", conexion, tx))
                {
                    cmd.Parameters.AddWithValue("id", idEvento);
                    await using var lector = await cmd.ExecuteReaderAsync();
                    while (await lector.ReadAsync())
                        actuales.Add((lector.GetInt32(0), ReglasFront.NombreParaFront(lector.GetString(1))));
                }

                var idsPorClave = new Dictionary<string, int>();
                await using (var cmd = new NpgsqlCommand("SELECT id_carrera, nombre_carrera FROM catalogo_carreras;", conexion, tx))
                await using (var lector = await cmd.ExecuteReaderAsync())
                {
                    while (await lector.ReadAsync())
                        idsPorClave[ReglasFront.NormalizarCarrera(lector.GetString(1))] = lector.GetInt32(0);
                }

                List<(int id, string nombre)> finales;
                if (datos.Carreras == null)
                {
                    finales = actuales;
                }
                else
                {
                    finales = new List<(int id, string nombre)>();
                    foreach (string carrera in datos.Carreras)
                    {
                        if (!idsPorClave.TryGetValue(ReglasFront.NormalizarCarrera(carrera), out int idCarrera))
                            throw new ErrorApi($"La carrera \"{carrera}\" no está en el catálogo de la base de datos.");
                        finales.Add((idCarrera, carrera));
                    }
                }

                var quitadasConAlumnos = new List<(int id, string nombre, long alumnos, long correos)>();
                foreach (var quitada in actuales.Where(a => finales.All(f => f.id != a.id)))
                {
                    await using var cmd = new NpgsqlCommand(@"
                        SELECT count(*) AS alumnos,
                               count(*) FILTER (WHERE EXISTS (SELECT 1 FROM envio_correo ec
                                                               WHERE ec.id_registro_importacion = r.id_registro_importacion
                                                                 AND ec.estado = 'ENVIADO')) AS con_invitacion
                          FROM registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga
                         WHERE cd.id_evento = @ev AND r.tipo_persona = 'GRADUADO' AND r.id_carrera = @c;", conexion, tx);
                    cmd.Parameters.AddWithValue("ev", idEvento);
                    cmd.Parameters.AddWithValue("c", quitada.id);
                    await using var lector = await cmd.ExecuteReaderAsync();
                    await lector.ReadAsync();
                    long alumnos = lector.GetInt64(0), correos = lector.GetInt64(1);
                    if (alumnos > 0) quitadasConAlumnos.Add((quitada.id, quitada.nombre, alumnos, correos));
                }
                if (quitadasConAlumnos.Count > 0 && datos.QuitarAlumnos != true)
                {
                    string detalle = string.Join("; ", quitadasConAlumnos.Select(q =>
                        $"“{q.nombre}”: {q.alumnos} egresado(s)" + (q.correos > 0 ? $", {q.correos} ya recibieron su invitación" : "")));
                    long total = quitadasConAlumnos.Sum(q => q.alumnos);
                    throw new ErrorApi(
                        $"Al quitar {(quitadasConAlumnos.Count == 1 ? "esta carrera" : "estas carreras")} se eliminarán {total} egresado(s) de la ceremonia " +
                        $"y se anularán sus códigos QR, también los que ya se enviaron por correo ({detalle}).",
                        CodigoCarreraConAlumnos);
                }

                if (fechaNueva != fechaActual) await ValidarTurnoAsync(conexion, tx, fechaNueva, idEvento);

                string semestreActual = ReglasFront.Semestre(fechaActual);
                string semestreNuevo = ReglasFront.Semestre(fechaNueva);

                var otras = new Dictionary<int, (string nombre, bool emergencia)>();
                await using (var cmd = new NpgsqlCommand("SELECT id_evento, nombre_evento, fecha_ceremonia, es_emergencia FROM evento WHERE id_evento <> @id;", conexion, tx))
                {
                    cmd.Parameters.AddWithValue("id", idEvento);
                    await using var lector = await cmd.ExecuteReaderAsync();
                    while (await lector.ReadAsync())
                        if (ReglasFront.Semestre(lector.GetDateTime(2)) == semestreNuevo)
                            otras[lector.GetInt32(0)] = (lector.GetString(1), lector.GetBoolean(3));
                }

                if (semestreNuevo != semestreActual)
                {
                    int ordinariasOtras = otras.Count(o => !o.Value.emergencia);
                    if (otras.Count >= ReglasFront.MaxCeremoniasSemestre || ordinariasOtras >= ReglasFront.MaxCeremoniasOrdinarias)
                        throw new ErrorApi($"No se puede mover la ceremonia al semestre {semestreNuevo}: ya tiene sus {ReglasFront.MaxCeremoniasOrdinarias} ceremonias ordinarias.");
                    emergencia = false;   
                }

                if (otras.Count > 0)
                {
                    var ocupadas = new Dictionary<int, string>();   
                    await using var cmd = new NpgsqlCommand("SELECT id_evento, id_carrera FROM evento_carreras;", conexion, tx);
                    await using var lector = await cmd.ExecuteReaderAsync();
                    while (await lector.ReadAsync())
                        if (otras.TryGetValue(lector.GetInt32(0), out var o))
                            ocupadas[lector.GetInt32(1)] = o.nombre;

                    foreach (var carrera in finales)
                        if (ocupadas.TryGetValue(carrera.id, out string? donde))
                            throw new ErrorApi($"La carrera “{carrera.nombre}” ya está en la ceremonia “{donde}” de ese semestre. Una carrera solo puede estar en una ceremonia.");
                }

                // --- Guardar ---
                await using (var cmd = new NpgsqlCommand(@"
                    UPDATE evento
                       SET nombre_evento = @nombre, fecha_ceremonia = @fecha, semestre = @semestre, es_emergencia = @emergencia
                     WHERE id_evento = @id;", conexion, tx))
                {
                    cmd.Parameters.AddWithValue("nombre", nombreNuevo);
                    cmd.Parameters.AddWithValue("fecha", fechaNueva);
                    cmd.Parameters.AddWithValue("semestre", semestreNuevo);
                    cmd.Parameters.AddWithValue("emergencia", emergencia);
                    cmd.Parameters.AddWithValue("id", idEvento);
                    await cmd.ExecuteNonQueryAsync();
                }

                bool carrerasCambiaron = !actuales.Select(a => a.id).SequenceEqual(finales.Select(f => f.id));
                if (carrerasCambiaron)
                {
                    if (quitadasConAlumnos.Count > 0)
                        await GraduadosEscrituraService.EliminarGraduadosDeCarrerasAsync(
                            conexion, tx, idEvento, quitadasConAlumnos.Select(q => q.id).ToArray());

                    await using (var cmd = new NpgsqlCommand("DELETE FROM evento_carreras WHERE id_evento = @id;", conexion, tx))
                    {
                        cmd.Parameters.AddWithValue("id", idEvento);
                        await cmd.ExecuteNonQueryAsync();
                    }
                    for (int posicion = 0; posicion < finales.Count; posicion++)
                    {
                        await using var cmd = new NpgsqlCommand(
                            "INSERT INTO evento_carreras (id_evento, id_carrera, orden) VALUES (@e, @c, @o);", conexion, tx);
                        cmd.Parameters.AddWithValue("e", idEvento);
                        cmd.Parameters.AddWithValue("c", finales[posicion].id);
                        cmd.Parameters.AddWithValue("o", posicion);
                        await cmd.ExecuteNonQueryAsync();
                    }

                    await GraduadosEscrituraService.ReacomodarAsync(conexion, tx, idEvento);
                }

                await tx.CommitAsync();
            }

            return (await LeerEventosAsync(idEvento)).First();
        }

        public async Task EliminarEventoAsync(string idTexto)
        {
            if (!int.TryParse(idTexto, NumberStyles.None, CultureInfo.InvariantCulture, out int idEvento))
                throw new ErrorApi("La ceremonia no existe.");

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();

            await using (var existe = new NpgsqlCommand("SELECT 1 FROM evento WHERE id_evento = @id;", conexion, transaccion))
            {
                existe.Parameters.AddWithValue("id", idEvento);
                if (await existe.ExecuteScalarAsync() is null)
                    throw new ErrorApi("La ceremonia no existe.");
            }

            await using (var comando = new NpgsqlCommand(@"
                DELETE FROM qr_butacas WHERE id_qr IN (SELECT id_qr FROM codigo_qr WHERE id_evento = @id);
                DELETE FROM acceso_escaneo WHERE id_evento = @id;
                DELETE FROM codigo_qr WHERE id_evento = @id;
                DELETE FROM asiento_reservado_nombre WHERE id_evento = @id;
                DELETE FROM aforo_logistico WHERE id_evento = @id;
                DELETE FROM registro_importacion WHERE id_carga IN (SELECT id_carga FROM carga_datos WHERE id_evento = @id);
                DELETE FROM carga_datos WHERE id_evento = @id;
                DELETE FROM evento_carreras WHERE id_evento = @id;
                DELETE FROM evento WHERE id_evento = @id;", conexion, transaccion))
            {
                comando.Parameters.AddWithValue("id", idEvento);
                await comando.ExecuteNonQueryAsync();
            }

            await transaccion.CommitAsync();
        }
    }
}