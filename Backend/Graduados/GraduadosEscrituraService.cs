using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{

    public class SolicitudCrearGraduado
    {
        public string? ApellidoPaterno { get; set; }
        public string? ApellidoMaterno { get; set; }
        public string? Nombre { get; set; }
        public string? NumControl { get; set; }
        public string? Carrera { get; set; }
        public int? Invitados { get; set; }
        public string? Fila { get; set; }
        public JsonElement? Asiento { get; set; }   
    }

    public class AlumnoImportado
    {
        public string? NumControl { get; set; }
        public string? Correo { get; set; }
        public string? ApellidoPaterno { get; set; }
        public string? ApellidoMaterno { get; set; }
        public string? Nombre { get; set; }
        public string? Carrera { get; set; }
        public JsonElement? Promedio { get; set; }
    }

    public class CarreraDeBloque
    {
        public string? Raw { get; set; }
        public string? Canonica { get; set; }
    }

    public class BloqueTotal
    {
        public List<CarreraDeBloque>? Carreras { get; set; }
        public double? Pases { get; set; }
        public string? Fuente { get; set; }
    }

    public class HojaTotalImportada
    {
        public List<BloqueTotal>? Bloques { get; set; }
    }

    public class SolicitudImportar
    {
        public List<AlumnoImportado>? Alumnos { get; set; }
        public HojaTotalImportada? HojaTotal { get; set; }
    }

    public class SolicitudReservado
    {
        public string? Nombre { get; set; }
    }

    public class ResumenCeremoniaImportada
    {
        public string EventoId { get; set; } = "";
        public string Nombre { get; set; } = "";
        public int Graduados { get; set; }
        public int Invitados { get; set; }
        public double? Pases { get; set; }
        public string? Fuente { get; set; }
    }

    public class ResultadoImportacion
    {
        public int Leidos { get; set; }
        public int Agregados { get; set; }
        public int Actualizados { get; set; }
        public Dictionary<string, int> CarreraDesconocida { get; set; } = new();
        public Dictionary<string, int> SinCeremonia { get; set; } = new();
        public List<ResumenCeremoniaImportada> PorEvento { get; set; } = new();
        public string Semestre { get; set; } = "";
    }

    public class GraduadosEscrituraService
    {
        private const int MaxNumControl = 20;
        private const int MaxCampoNombre = 80;
        private const int MaxNombreCompleto = 150;

        private readonly string _cadenaConexion;
        private readonly GraduadosFrontService _lector;

        public GraduadosEscrituraService(string cadenaConexion, GraduadosFrontService lector)
        {
            _cadenaConexion = cadenaConexion;
            _lector = lector;
        }

        private class DatosEvento
        {
            public int Id;
            public string Nombre = "";
            public DateTime Fecha;
            public List<string> Carreras = new();
            public double? Pases;
            public string? PasesFuente;
        }


        private static int LeerIdEvento(string idTexto)
        {
            if (!int.TryParse(idTexto, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                throw new ErrorApi("La ceremonia no existe.");
            return id;
        }

        private static NpgsqlCommand Comando(NpgsqlConnection c, NpgsqlTransaction t, string sql) =>
            new NpgsqlCommand(sql, c, t);

        private static string NombreCompleto(string? paterno, string? materno, string? nombre) =>
            string.Join(" ", new[] { nombre, paterno, materno }
                .Select(ReglasFront.Limpio).Where(x => x.Length > 0));

        private static string Recortar(string texto, int maximo) =>
            texto.Length <= maximo ? texto : texto.Substring(0, maximo);

        private static int? LeerEntero(JsonElement? valor)
        {
            if (valor is not JsonElement v) return null;
            switch (v.ValueKind)
            {
                case JsonValueKind.Number:
                    return v.TryGetInt32(out int n) ? n : null;
                case JsonValueKind.String:
                    string t = ReglasFront.Limpio(v.GetString());
                    if (t.Length == 0) return null;
                    return int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) ? m : -1;
                default:
                    return null;
            }
        }

        private static async Task<DatosEvento> BloquearEventoAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento)
        {
            var ev = new DatosEvento { Id = idEvento };

            await using (var cmd = Comando(c, t, @"
                SELECT nombre_evento, fecha_ceremonia, pases_por_graduado, pases_fuente
                  FROM evento WHERE id_evento = @id FOR UPDATE;"))
            {
                cmd.Parameters.AddWithValue("id", idEvento);
                await using var lector = await cmd.ExecuteReaderAsync();
                if (!await lector.ReadAsync()) throw new ErrorApi("La ceremonia no existe.");
                ev.Nombre = lector.GetString(0);
                ev.Fecha = lector.GetDateTime(1);
                ev.Pases = lector.IsDBNull(2) ? null : (double)lector.GetDecimal(2);
                ev.PasesFuente = lector.IsDBNull(3) ? null : lector.GetString(3);
            }

            ev.Carreras = await LeerCarrerasAsync(c, t, idEvento);
            return ev;
        }

        private static async Task<List<string>> LeerCarrerasAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento)
        {
            var carreras = new List<string>();
            await using var cmd = Comando(c, t, @"
                SELECT cc.nombre_carrera
                  FROM evento_carreras ec JOIN catalogo_carreras cc ON cc.id_carrera = ec.id_carrera
                 WHERE ec.id_evento = @id
                 ORDER BY ec.orden, ec.id_carrera;");
            cmd.Parameters.AddWithValue("id", idEvento);
            await using var lector = await cmd.ExecuteReaderAsync();
            while (await lector.ReadAsync())
                carreras.Add(ReglasFront.NombreParaFront(lector.GetString(0)));
            return carreras;
        }

        private static async Task<Dictionary<string, int>> LeerIdsCarrerasAsync(NpgsqlConnection c, NpgsqlTransaction t)
        {
            var ids = new Dictionary<string, int>();
            await using var cmd = Comando(c, t, "SELECT id_carrera, nombre_carrera FROM catalogo_carreras;");
            await using var lector = await cmd.ExecuteReaderAsync();
            while (await lector.ReadAsync())
                ids[ReglasFront.NormalizarCarrera(lector.GetString(1))] = lector.GetInt32(0);
            return ids;
        }

        private static int IdCarreraDeFront(Dictionary<string, int> ids, string carreraFront)
        {
            if (ids.TryGetValue(ReglasFront.NormalizarCarrera(carreraFront), out int id)) return id;
            throw new ErrorApi($"La carrera “{carreraFront}” no está en el catálogo de la base de datos.");
        }

        private static async Task<Dictionary<string, int>> LeerIdsButacasAsync(NpgsqlConnection c, NpgsqlTransaction t)
        {
            var ids = new Dictionary<string, int>();
            await using var cmd = Comando(c, t, "SELECT id_butaca, fila, numero_asiento FROM catalogo_butacas;");
            await using var lector = await cmd.ExecuteReaderAsync();
            while (await lector.ReadAsync())
                ids[lector.GetString(1).Trim() + lector.GetInt32(2).ToString(CultureInfo.InvariantCulture)] = lector.GetInt32(0);
            return ids;
        }

        private static async Task<List<DatosEvento>> LeerEventosDelSemestreAsync(NpgsqlConnection c, NpgsqlTransaction t, string semestre)
        {
            var eventos = new List<DatosEvento>();
            await using (var cmd = Comando(c, t, "SELECT id_evento, nombre_evento, fecha_ceremonia FROM evento ORDER BY id_evento;"))
            await using (var lector = await cmd.ExecuteReaderAsync())
            {
                while (await lector.ReadAsync())
                {
                    DateTime fecha = lector.GetDateTime(2);
                    if (ReglasFront.Semestre(fecha) != semestre) continue;
                    eventos.Add(new DatosEvento { Id = lector.GetInt32(0), Nombre = lector.GetString(1), Fecha = fecha });
                }
            }
            foreach (DatosEvento ev in eventos)
                ev.Carreras = await LeerCarrerasAsync(c, t, ev.Id);
            return eventos;
        }

        private static async Task<int> ContarGraduadosAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento)
        {
            await using var cmd = Comando(c, t, @"
                SELECT count(*)
                  FROM registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga
                 WHERE cd.id_evento = @id AND r.tipo_persona = 'GRADUADO';");
            cmd.Parameters.AddWithValue("id", idEvento);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }

        private static async Task<int> ObtenerCargaAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento)
        {
            await using (var cmd = Comando(c, t, "SELECT id_carga FROM carga_datos WHERE id_evento = @id ORDER BY id_carga LIMIT 1;"))
            {
                cmd.Parameters.AddWithValue("id", idEvento);
                object? existente = await cmd.ExecuteScalarAsync();
                if (existente != null) return Convert.ToInt32(existente, CultureInfo.InvariantCulture);
            }

            await using var crear = Comando(c, t, @"
                INSERT INTO carga_datos (id_evento, nombre_archivo_origen, estatus_procesamiento)
                VALUES (@id, 'Captura desde el sistema', 'COMPLETADO') RETURNING id_carga;");
            crear.Parameters.AddWithValue("id", idEvento);
            return Convert.ToInt32(await crear.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }

        private class FilaAlumno
        {
            public AlumnoAcomodo Datos = new();
            public string Completo = "";
            public string? Matricula;
            public int? ButacaActual;
            public int InvitadosActuales;
        }

        private static async Task<(int graduados, int invitados, double? pases)> RecalcularEventoAsync(
            NpgsqlConnection c, NpgsqlTransaction t, DatosEvento ev)
        {
            var alumnos = new List<FilaAlumno>();

            await using (var cmd = Comando(c, t, @"
                SELECT r.id_registro_importacion, cc.nombre_carrera,
                       r.apellido_paterno, r.apellido_materno, COALESCE(r.nombre_pila, r.nombre_completo),
                       r.nombre_completo, r.matricula_institucional,
                       r.asiento_fijo, r.invitados_manual, r.invitados_asignados,
                       b.fila, b.numero_asiento, a.id_butaca
                  FROM registro_importacion r
                  JOIN carga_datos cd ON cd.id_carga = r.id_carga
                  LEFT JOIN catalogo_carreras cc ON cc.id_carrera = r.id_carrera
                  LEFT JOIN aforo_logistico a ON a.id_registro_importacion = r.id_registro_importacion
                                             AND a.id_evento = cd.id_evento AND a.tipo_ocupante = 'GRADUADO'
                  LEFT JOIN catalogo_butacas b ON b.id_butaca = a.id_butaca
                 WHERE cd.id_evento = @ev AND r.tipo_persona = 'GRADUADO';"))
            {
                cmd.Parameters.AddWithValue("ev", ev.Id);
                await using var l = await cmd.ExecuteReaderAsync();
                while (await l.ReadAsync())
                {
                    string? fila = l.IsDBNull(10) ? null : l.GetString(10).Trim();
                    int? numero = l.IsDBNull(11) ? null : l.GetInt32(11);
                    bool fijo = l.GetBoolean(7) && fila != null && numero.HasValue;

                    alumnos.Add(new FilaAlumno
                    {
                        Completo = l.GetString(5),
                        Matricula = l.IsDBNull(6) ? null : l.GetString(6),
                        ButacaActual = l.IsDBNull(12) ? null : l.GetInt32(12),
                        InvitadosActuales = l.GetInt32(9),
                        Datos = new AlumnoAcomodo
                        {
                            Id = l.GetInt32(0),
                            Carrera = l.IsDBNull(1) ? "" : ReglasFront.NombreParaFront(l.GetString(1)),
                            ApellidoPaterno = l.IsDBNull(2) ? "" : l.GetString(2),
                            ApellidoMaterno = l.IsDBNull(3) ? "" : l.GetString(3),
                            Nombre = l.GetString(4),
                            AsientoFijo = fijo,
                            Fila = fijo ? fila : null,
                            Asiento = fijo ? numero : null,
                            InvitadosManual = l.GetBoolean(8),
                            Invitados = l.GetInt32(9)
                        }
                    });
                }
            }

            var noDisponibles = new HashSet<string>();
            await using (var cmd = Comando(c, t, "SELECT identificador_butaca FROM butacas_mal_estado;"))
            await using (var l = await cmd.ExecuteReaderAsync())
            {
                while (await l.ReadAsync())
                {
                    string? clave = PlanoTeatro.ClaveDesdeIdentificador(l.GetString(0));
                    if (clave != null) noDisponibles.Add(clave);
                }
            }
            await using (var cmd = Comando(c, t, @"
                SELECT b.fila, b.numero_asiento
                  FROM aforo_logistico a JOIN catalogo_butacas b ON b.id_butaca = a.id_butaca
                 WHERE a.id_evento = @ev AND a.tipo_ocupante <> 'GRADUADO';"))
            {
                cmd.Parameters.AddWithValue("ev", ev.Id);
                await using var l = await cmd.ExecuteReaderAsync();
                while (await l.ReadAsync())
                    noDisponibles.Add(l.GetString(0).Trim() + l.GetInt32(1).ToString(CultureInfo.InvariantCulture));
            }

            var lista = alumnos.Select(a => a.Datos).ToList();
            AcomodoFront.Acomodar(lista, ev.Carreras, noDisponibles);

            int n = lista.Count;
            double? pases = ev.Pases;
            string? fuente = ev.PasesFuente;
            if (fuente != "excel")
            {
                pases = AcomodoFront.PasesFormula(n);
                fuente = n > 0 ? "formula" : null;
            }
            AcomodoFront.DistribuirInvitados(lista, pases ?? 0, ev.Carreras);

            Dictionary<string, int> idsButacas = await LeerIdsButacasAsync(c, t);
            var cambian = new List<(FilaAlumno alumno, int? butacaNueva)>();
            foreach (FilaAlumno a in alumnos)
            {
                int? nueva = null;
                if (a.Datos.Fila != null && a.Datos.Asiento.HasValue)
                {
                    string clave = a.Datos.Fila + a.Datos.Asiento.Value.ToString(CultureInfo.InvariantCulture);
                    if (!idsButacas.TryGetValue(clave, out int idButaca))
                        throw new ErrorApi($"La butaca {clave} no existe en la base de datos.");
                    nueva = idButaca;
                }
                if (nueva != a.ButacaActual) cambian.Add((a, nueva));
            }

            if (cambian.Count > 0)
            {
                await using (var borrar = Comando(c, t, @"
                    DELETE FROM aforo_logistico
                     WHERE id_evento = @ev AND tipo_ocupante = 'GRADUADO'
                       AND id_registro_importacion = ANY(@ids);"))
                {
                    borrar.Parameters.AddWithValue("ev", ev.Id);
                    borrar.Parameters.AddWithValue("ids", cambian.Select(x => x.alumno.Datos.Id).ToArray());
                    await borrar.ExecuteNonQueryAsync();
                }

                foreach (var (alumno, butacaNueva) in cambian)
                {
                    if (!butacaNueva.HasValue) continue;
                    await using var insertar = Comando(c, t, @"
                        INSERT INTO aforo_logistico
                            (id_evento, id_butaca, id_registro_importacion, tipo_ocupante, nombre_completo_ocupante, matricula_institucional)
                        VALUES (@ev, @butaca, @reg, 'GRADUADO', @nombre, @matricula);");
                    insertar.Parameters.AddWithValue("ev", ev.Id);
                    insertar.Parameters.AddWithValue("butaca", butacaNueva.Value);
                    insertar.Parameters.AddWithValue("reg", alumno.Datos.Id);
                    insertar.Parameters.AddWithValue("nombre", Recortar(alumno.Completo, MaxNombreCompleto));
                    insertar.Parameters.AddWithValue("matricula", (object?)alumno.Matricula ?? DBNull.Value);
                    await insertar.ExecuteNonQueryAsync();
                }
            }

            foreach (FilaAlumno a in alumnos)
            {
                if (a.Datos.Invitados == a.InvitadosActuales) continue;
                await using var actualizar = Comando(c, t,
                    "UPDATE registro_importacion SET invitados_asignados = @inv WHERE id_registro_importacion = @id;");
                actualizar.Parameters.AddWithValue("inv", a.Datos.Invitados);
                actualizar.Parameters.AddWithValue("id", a.Datos.Id);
                await actualizar.ExecuteNonQueryAsync();
            }

            int totalInvitados = lista.Sum(x => x.Invitados);
            await using (var cmd = Comando(c, t, @"
                UPDATE evento
                   SET pases_por_graduado = @pases, pases_fuente = @fuente,
                       total_graduados_registrados = @grad, total_acompanantes_calculado = @inv
                 WHERE id_evento = @ev;"))
            {
                cmd.Parameters.AddWithValue("pases", pases.HasValue ? (object)(decimal)pases.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("fuente", (object?)fuente ?? DBNull.Value);
                cmd.Parameters.AddWithValue("grad", n);
                cmd.Parameters.AddWithValue("inv", totalInvitados);
                cmd.Parameters.AddWithValue("ev", ev.Id);
                await cmd.ExecuteNonQueryAsync();
            }

            ev.Pases = pases;
            ev.PasesFuente = fuente;
            return (n, totalInvitados, pases);
        }

        public static async Task ReacomodarAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento)
        {
            DatosEvento ev = await BloquearEventoAsync(c, t, idEvento);
            await RecalcularEventoAsync(c, t, ev);
        }

        public async Task<GraduadoFront> CrearGraduadoAsync(string idEventoTexto, SolicitudCrearGraduado d)
        {
            int idEvento = LeerIdEvento(idEventoTexto);
            int idNuevo;

            await using (var conexion = new NpgsqlConnection(_cadenaConexion))
            {
                await conexion.OpenAsync();
                await using var tx = await conexion.BeginTransactionAsync();

                DatosEvento ev = await BloquearEventoAsync(conexion, tx, idEvento);

                string carrera = ReglasFront.CarreraCanonica(d.Carrera) ?? ReglasFront.Limpio(d.Carrera);
                if (!ev.Carreras.Contains(carrera, StringComparer.Ordinal))
                    throw new ErrorApi("Esa carrera no pertenece a esta ceremonia.");

                if (await ContarGraduadosAsync(conexion, tx, idEvento) >= ReglasFront.MaxGraduadosPorEvento)
                    throw new ErrorApi($"Esta ceremonia ya tiene {ReglasFront.MaxGraduadosPorEvento} egresados, que es el máximo por ceremonia.");

                string paterno = ReglasFront.Limpio(d.ApellidoPaterno);
                string materno = ReglasFront.Limpio(d.ApellidoMaterno);
                string nombre = ReglasFront.Limpio(d.Nombre);
                string control = ReglasFront.Limpio(d.NumControl);
                if (paterno.Length == 0 || nombre.Length == 0)
                    throw new ErrorApi("Escribe al menos apellido paterno y nombre.");
                if (paterno.Length > MaxCampoNombre || materno.Length > MaxCampoNombre || nombre.Length > MaxCampoNombre)
                    throw new ErrorApi($"Cada nombre o apellido puede tener máximo {MaxCampoNombre} caracteres.");
                if (control.Length > MaxNumControl)
                    throw new ErrorApi($"El número de control puede tener máximo {MaxNumControl} caracteres.");
                string completo = NombreCompleto(paterno, materno, nombre);
                if (completo.Length > MaxNombreCompleto)
                    throw new ErrorApi($"El nombre completo puede tener máximo {MaxNombreCompleto} caracteres.");

                string fila = ReglasFront.Limpio(d.Fila).ToUpperInvariant();
                int? numeroAsiento = LeerEntero(d.Asiento);
                int? idButacaFija = null;
                bool fijo = fila.Length > 0 || numeroAsiento.HasValue;
                if (fijo)
                {
                    string textoAsiento = fila + (numeroAsiento.HasValue && numeroAsiento.Value > 0
                        ? numeroAsiento.Value.ToString(CultureInfo.InvariantCulture) : "");
                    InfoAsiento? info = numeroAsiento.HasValue && fila.Length > 0
                        ? PlanoTeatro.Info(fila + numeroAsiento.Value.ToString(CultureInfo.InvariantCulture))
                        : null;
                    if (info == null)
                        throw new ErrorApi($"El asiento {textoAsiento} no existe en el teatro.");
                    if (info.Categoria != "general")
                        throw new ErrorApi($"El asiento {info.Clave} es una zona reservada ({PlanoTeatro.NombresCategorias[info.Categoria]}).");

                    Dictionary<string, int> idsButacas = await LeerIdsButacasAsync(conexion, tx);
                    if (!idsButacas.TryGetValue(info.Clave, out int idButaca))
                        throw new ErrorApi($"El asiento {info.Clave} no existe en el teatro.");

                    await using (var ocupado = Comando(conexion, tx,
                        "SELECT 1 FROM aforo_logistico WHERE id_evento = @ev AND id_butaca = @b;"))
                    {
                        ocupado.Parameters.AddWithValue("ev", idEvento);
                        ocupado.Parameters.AddWithValue("b", idButaca);
                        if (await ocupado.ExecuteScalarAsync() != null)
                            throw new ErrorApi($"El asiento {info.Clave} ya está asignado a otro alumno.");
                    }
                    await using (var malEstado = Comando(conexion, tx, @"
                        SELECT 1 FROM butacas_mal_estado m
                          JOIN catalogo_butacas b ON b.identificador_butaca = m.identificador_butaca
                         WHERE b.id_butaca = @b;"))
                    {
                        malEstado.Parameters.AddWithValue("b", idButaca);
                        if (await malEstado.ExecuteScalarAsync() != null)
                            throw new ErrorApi($"El asiento {info.Clave} está fuera de servicio.");
                    }
                    idButacaFija = idButaca;
                }

                int invitados = Math.Max(0, Math.Min(d.Invitados ?? AcomodoFront.MaxInvitados, AcomodoFront.MaxInvitados));

                Dictionary<string, int> idsCarreras = await LeerIdsCarrerasAsync(conexion, tx);
                int idCarrera = IdCarreraDeFront(idsCarreras, carrera);
                int idCarga = await ObtenerCargaAsync(conexion, tx, idEvento);

                await using (var insertar = Comando(conexion, tx, @"
                    INSERT INTO registro_importacion
                        (id_carga, matricula_institucional, nombre_completo, tipo_persona, id_carrera,
                         apellido_paterno, apellido_materno, nombre_pila,
                         invitados_asignados, invitados_manual, asiento_fijo)
                    VALUES (@carga, @control, @completo, 'GRADUADO', @carrera,
                            @paterno, @materno, @nombre, @inv, TRUE, @fijo)
                    RETURNING id_registro_importacion;"))
                {
                    insertar.Parameters.AddWithValue("carga", idCarga);
                    insertar.Parameters.AddWithValue("control", control.Length > 0 ? (object)control : DBNull.Value);
                    insertar.Parameters.AddWithValue("completo", completo);
                    insertar.Parameters.AddWithValue("carrera", idCarrera);
                    insertar.Parameters.AddWithValue("paterno", paterno);
                    insertar.Parameters.AddWithValue("materno", materno);
                    insertar.Parameters.AddWithValue("nombre", nombre);
                    insertar.Parameters.AddWithValue("inv", invitados);
                    insertar.Parameters.AddWithValue("fijo", fijo);
                    idNuevo = Convert.ToInt32(await insertar.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
                }

                if (idButacaFija.HasValue)
                {
                    await using var asiento = Comando(conexion, tx, @"
                        INSERT INTO aforo_logistico
                            (id_evento, id_butaca, id_registro_importacion, tipo_ocupante, nombre_completo_ocupante, matricula_institucional)
                        VALUES (@ev, @b, @reg, 'GRADUADO', @nombre, @control);");
                    asiento.Parameters.AddWithValue("ev", idEvento);
                    asiento.Parameters.AddWithValue("b", idButacaFija.Value);
                    asiento.Parameters.AddWithValue("reg", idNuevo);
                    asiento.Parameters.AddWithValue("nombre", completo);
                    asiento.Parameters.AddWithValue("control", control.Length > 0 ? (object)control : DBNull.Value);
                    await asiento.ExecuteNonQueryAsync();
                }

                await RecalcularEventoAsync(conexion, tx, ev);
                await tx.CommitAsync();
            }

            List<GraduadoFront> todos = await _lector.ObtenerGraduadosAsync(idEvento.ToString(CultureInfo.InvariantCulture));
            return todos.First(g => g.Id == idNuevo);
        }

        public async Task EliminarGraduadoAsync(string idTexto)
        {
            if (!int.TryParse(idTexto, NumberStyles.None, CultureInfo.InvariantCulture, out int idGraduado))
                throw new ErrorApi("El alumno no existe.");

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();

            int idEvento;
            await using (var buscar = Comando(conexion, tx, @"
                SELECT cd.id_evento
                  FROM registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga
                 WHERE r.id_registro_importacion = @id AND r.tipo_persona = 'GRADUADO';"))
            {
                buscar.Parameters.AddWithValue("id", idGraduado);
                object? encontrado = await buscar.ExecuteScalarAsync();
                if (encontrado == null) throw new ErrorApi("El alumno no existe.");
                idEvento = Convert.ToInt32(encontrado, CultureInfo.InvariantCulture);
            }

            DatosEvento ev = await BloquearEventoAsync(conexion, tx, idEvento);

            string[] pasos =
            {
                "DELETE FROM qr_butacas WHERE id_qr IN (SELECT id_qr FROM codigo_qr WHERE id_registro_importacion = @id);",
                "UPDATE acceso_escaneo SET id_qr = NULL WHERE id_qr IN (SELECT id_qr FROM codigo_qr WHERE id_registro_importacion = @id);",
                "DELETE FROM codigo_qr WHERE id_registro_importacion = @id;",
                "DELETE FROM aforo_logistico WHERE id_registro_importacion = @id OR id_graduado_asociado = @id;",
                "DELETE FROM registro_importacion WHERE id_registro_importacion = @id;"
            };
            foreach (string sql in pasos)
            {
                await using var cmd = Comando(conexion, tx, sql);
                cmd.Parameters.AddWithValue("id", idGraduado);
                await cmd.ExecuteNonQueryAsync();
            }

            await RecalcularEventoAsync(conexion, tx, ev);
            await tx.CommitAsync();
        }

        public static async Task<int> EliminarGraduadosDeCarrerasAsync(NpgsqlConnection c, NpgsqlTransaction t, int idEvento, int[] idsCarrera)
        {
            var ids = new List<int>();
            await using (var buscar = new NpgsqlCommand(@"
                SELECT r.id_registro_importacion
                  FROM registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga
                 WHERE cd.id_evento = @ev AND r.tipo_persona = 'GRADUADO' AND r.id_carrera = ANY(@cs);", c, t))
            {
                buscar.Parameters.AddWithValue("ev", idEvento);
                buscar.Parameters.AddWithValue("cs", idsCarrera);
                await using var l = await buscar.ExecuteReaderAsync();
                while (await l.ReadAsync()) ids.Add(l.GetInt32(0));
            }
            if (ids.Count == 0) return 0;

            string[] pasos =
            {
                "DELETE FROM qr_butacas WHERE id_qr IN (SELECT id_qr FROM codigo_qr WHERE id_registro_importacion = ANY(@ids));",
                "UPDATE acceso_escaneo SET id_qr = NULL WHERE id_qr IN (SELECT id_qr FROM codigo_qr WHERE id_registro_importacion = ANY(@ids));",
                "DELETE FROM codigo_qr WHERE id_registro_importacion = ANY(@ids);",
                "DELETE FROM aforo_logistico WHERE id_registro_importacion = ANY(@ids) OR id_graduado_asociado = ANY(@ids);",
                "DELETE FROM registro_importacion WHERE id_registro_importacion = ANY(@ids);"   // envio_correo se borra en cascada
            };
            int[] arreglo = ids.ToArray();
            foreach (string sql in pasos)
            {
                await using var cmd = new NpgsqlCommand(sql, c, t);
                cmd.Parameters.AddWithValue("ids", arreglo);
                await cmd.ExecuteNonQueryAsync();
            }
            return ids.Count;
        }

        public async Task<ResultadoImportacion> ImportarAsync(string idEventoTexto, SolicitudImportar solicitud)
        {
            int idEventoActual = LeerIdEvento(idEventoTexto);
            List<AlumnoImportado> alumnos = solicitud.Alumnos ?? new List<AlumnoImportado>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();

            DatosEvento actual = await BloquearEventoAsync(conexion, tx, idEventoActual);
            string semestre = ReglasFront.Semestre(actual.Fecha);
            List<DatosEvento> candidatos = await LeerEventosDelSemestreAsync(conexion, tx, semestre);

          
            foreach (DatosEvento c in candidatos.OrderBy(x => x.Id))
            {
                await using var bloqueo = Comando(conexion, tx, "SELECT 1 FROM evento WHERE id_evento = @id FOR UPDATE;");
                bloqueo.Parameters.AddWithValue("id", c.Id);
                await bloqueo.ExecuteScalarAsync();
            }

            Dictionary<string, int> idsCarreras = await LeerIdsCarrerasAsync(conexion, tx);
            var res = new ResultadoImportacion { Leidos = alumnos.Count, Semestre = semestre };
            var tocados = new List<int>();            
            var cargas = new Dictionary<int, int>();  

            foreach (AlumnoImportado a in alumnos)
            {
                string carreraTexto = ReglasFront.Limpio(a.Carrera);
                string? canon = ReglasFront.CarreraCanonica(carreraTexto);
                if (canon == null)
                {
                    res.CarreraDesconocida[carreraTexto] = res.CarreraDesconocida.GetValueOrDefault(carreraTexto) + 1;
                    continue;
                }

                DatosEvento? destino = candidatos.FirstOrDefault(e => e.Carreras.Contains(canon, StringComparer.Ordinal));
                if (destino == null)
                {
                    res.SinCeremonia[canon] = res.SinCeremonia.GetValueOrDefault(canon) + 1;
                    continue;
                }

                string paterno = ReglasFront.Limpio(a.ApellidoPaterno);
                string materno = ReglasFront.Limpio(a.ApellidoMaterno);
                string nombre = ReglasFront.Limpio(a.Nombre);
                string control = ReglasFront.Limpio(a.NumControl);
                string correoExcel = (a.Correo ?? "").Trim().ToLowerInvariant();
                object correo = EnvioCorreoService.CorreoValido(correoExcel) ? correoExcel : DBNull.Value;   // inválido o vacío: se arma con el número de control

                if (paterno.Length == 0 && nombre.Length == 0) continue;
                if (paterno.Length > MaxCampoNombre || materno.Length > MaxCampoNombre || nombre.Length > MaxCampoNombre)
                    throw new ErrorApi($"El alumno “{NombreCompleto(paterno, materno, nombre)}” tiene un nombre o apellido de más de {MaxCampoNombre} caracteres.");
                if (control.Length > MaxNumControl)
                    throw new ErrorApi($"El número de control “{control}” tiene más de {MaxNumControl} caracteres.");
                string completo = Recortar(NombreCompleto(paterno, materno, nombre), MaxNombreCompleto);

                if (!cargas.TryGetValue(destino.Id, out int idCarga))
                {
                    idCarga = await ObtenerCargaAsync(conexion, tx, destino.Id);
                    cargas[destino.Id] = idCarga;
                }
                int idCarrera = IdCarreraDeFront(idsCarreras, canon);

                int? idExistente = null;
                if (control.Length > 0)
                {
                    await using var buscar = Comando(conexion, tx, @"
                        SELECT r.id_registro_importacion
                          FROM registro_importacion r JOIN carga_datos cd ON cd.id_carga = r.id_carga
                         WHERE cd.id_evento = @ev AND r.tipo_persona = 'GRADUADO' AND r.matricula_institucional = @control
                         ORDER BY r.id_registro_importacion LIMIT 1;");
                    buscar.Parameters.AddWithValue("ev", destino.Id);
                    buscar.Parameters.AddWithValue("control", control);
                    object? encontrado = await buscar.ExecuteScalarAsync();
                    if (encontrado != null) idExistente = Convert.ToInt32(encontrado, CultureInfo.InvariantCulture);
                }

                if (idExistente.HasValue)
                {
                    await using (var actualizar = Comando(conexion, tx, @"
                        UPDATE registro_importacion
                           SET apellido_paterno = @paterno, apellido_materno = @materno, nombre_pila = @nombre,
                               nombre_completo = @completo, id_carrera = @carrera,
                               correo_electronico = COALESCE(@correo, correo_electronico)
                         WHERE id_registro_importacion = @id;"))
                    {
                        actualizar.Parameters.AddWithValue("correo", correo);
                        actualizar.Parameters.AddWithValue("paterno", paterno);
                        actualizar.Parameters.AddWithValue("materno", materno);
                        actualizar.Parameters.AddWithValue("nombre", nombre);
                        actualizar.Parameters.AddWithValue("completo", completo);
                        actualizar.Parameters.AddWithValue("carrera", idCarrera);
                        actualizar.Parameters.AddWithValue("id", idExistente.Value);
                        await actualizar.ExecuteNonQueryAsync();
                    }
                    await using (var nombreAsiento = Comando(conexion, tx, @"
                        UPDATE aforo_logistico SET nombre_completo_ocupante = @completo
                         WHERE id_registro_importacion = @id AND tipo_ocupante = 'GRADUADO';"))
                    {
                        nombreAsiento.Parameters.AddWithValue("completo", completo);
                        nombreAsiento.Parameters.AddWithValue("id", idExistente.Value);
                        await nombreAsiento.ExecuteNonQueryAsync();
                    }
                    res.Actualizados++;
                }
                else
                {
                    await using var insertar = Comando(conexion, tx, @"
                        INSERT INTO registro_importacion
                            (id_carga, matricula_institucional, nombre_completo, tipo_persona, id_carrera,
                             apellido_paterno, apellido_materno, nombre_pila, promedio, correo_electronico)
                        VALUES (@carga, @control, @completo, 'GRADUADO', @carrera,
                                @paterno, @materno, @nombre, @promedio, @correo);");
                    insertar.Parameters.AddWithValue("correo", correo);
                    insertar.Parameters.AddWithValue("carga", idCarga);
                    insertar.Parameters.AddWithValue("control", control.Length > 0 ? (object)control : DBNull.Value);
                    insertar.Parameters.AddWithValue("completo", completo);
                    insertar.Parameters.AddWithValue("carrera", idCarrera);
                    insertar.Parameters.AddWithValue("paterno", paterno);
                    insertar.Parameters.AddWithValue("materno", materno);
                    insertar.Parameters.AddWithValue("nombre", nombre);
                    insertar.Parameters.AddWithValue("promedio", LeerPromedio(a.Promedio) is decimal p ? (object)p : DBNull.Value);
                    await insertar.ExecuteNonQueryAsync();
                    res.Agregados++;
                }

                if (!tocados.Contains(destino.Id)) tocados.Add(destino.Id);
            }

            var excedidas = new List<string>();
            foreach (int idTocado in tocados)
            {
                int total = await ContarGraduadosAsync(conexion, tx, idTocado);
                if (total > ReglasFront.MaxGraduadosPorEvento)
                    excedidas.Add($"«{candidatos.First(e => e.Id == idTocado).Nombre}» quedaría con {total}");
            }
            if (excedidas.Count > 0)
                throw new ErrorApi(
                    $"No se importó nada: el máximo es {ReglasFront.MaxGraduadosPorEvento} egresados por ceremonia y " +
                    string.Join("; ", excedidas) + ". Usa «Sugerir ceremonias» para repartir las carreras en más ceremonias.");

            List<BloqueTotal> bloques = solicitud.HojaTotal?.Bloques ?? new List<BloqueTotal>();
            foreach (int idTocado in tocados)
            {
                DatosEvento ev = candidatos.First(e => e.Id == idTocado);

                BloqueTotal? mejor = null;
                int mejorCoincidencias = 0;
                foreach (BloqueTotal b in bloques)
                {
                    int n = (b.Carreras ?? new List<CarreraDeBloque>())
                        .Count(cb => !string.IsNullOrEmpty(cb.Canonica) && ev.Carreras.Contains(cb.Canonica, StringComparer.Ordinal));
                    if (n > mejorCoincidencias) { mejor = b; mejorCoincidencias = n; }
                }

                ev.Pases = mejor?.Pases;
                ev.PasesFuente = mejor != null ? (string.IsNullOrEmpty(mejor.Fuente) ? "excel" : mejor.Fuente) : "formula";
                if (ev.Pases == null && ev.PasesFuente == "excel") ev.PasesFuente = "formula";

                var (graduados, invitados, pases) = await RecalcularEventoAsync(conexion, tx, ev);

                await using (var cmd = Comando(conexion, tx, @"
                    UPDATE carga_datos SET total_registros_procesados = @n, fecha_procesamiento = now(),
                                           estatus_procesamiento = 'COMPLETADO'
                     WHERE id_carga = @carga;"))
                {
                    cmd.Parameters.AddWithValue("n", graduados);
                    cmd.Parameters.AddWithValue("carga", cargas[idTocado]);
                    await cmd.ExecuteNonQueryAsync();
                }

                res.PorEvento.Add(new ResumenCeremoniaImportada
                {
                    EventoId = ev.Id.ToString(CultureInfo.InvariantCulture),
                    Nombre = ev.Nombre,
                    Graduados = graduados,
                    Invitados = invitados,
                    Pases = pases,
                    Fuente = ev.PasesFuente
                });
            }

            await tx.CommitAsync();
            return res;
        }

        private static decimal? LeerPromedio(JsonElement? valor)
        {
            if (valor is not JsonElement v) return null;
            decimal numero;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out numero)) { }
            else if (v.ValueKind == JsonValueKind.String &&
                     decimal.TryParse(v.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out numero)) { }
            else return null;
            return numero >= 0 && numero < 1000 ? Math.Round(numero, 2) : null;   
        }

        public async Task AsignarReservadoAsync(string idEventoTexto, string asiento, SolicitudReservado solicitud)
        {
            int idEvento = LeerIdEvento(idEventoTexto);
            string clave = ReglasFront.Limpio(asiento).ToUpperInvariant();
            InfoAsiento? info = PlanoTeatro.Info(clave);
            if (info == null || info.Categoria == "general")
                throw new ErrorApi("Ese asiento no es una zona reservada.");

            string nombre = ReglasFront.Limpio(solicitud.Nombre);
            if (nombre.Length > MaxNombreCompleto)
                throw new ErrorApi($"El nombre puede tener máximo {MaxNombreCompleto} caracteres.");

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();

            await BloquearEventoAsync(conexion, tx, idEvento);

            Dictionary<string, int> idsButacas = await LeerIdsButacasAsync(conexion, tx);
            if (!idsButacas.TryGetValue(info.Clave, out int idButaca))
                throw new ErrorApi("Ese asiento no es una zona reservada.");

            await using (var borrar = Comando(conexion, tx,
                "DELETE FROM asiento_reservado_nombre WHERE id_evento = @ev AND id_butaca = @b;"))
            {
                borrar.Parameters.AddWithValue("ev", idEvento);
                borrar.Parameters.AddWithValue("b", idButaca);
                await borrar.ExecuteNonQueryAsync();
            }

            if (nombre.Length > 0)
            {
                await using var insertar = Comando(conexion, tx, @"
                    INSERT INTO asiento_reservado_nombre (id_evento, id_butaca, nombre_completo)
                    VALUES (@ev, @b, @nombre);");
                insertar.Parameters.AddWithValue("ev", idEvento);
                insertar.Parameters.AddWithValue("b", idButaca);
                insertar.Parameters.AddWithValue("nombre", nombre);
                await insertar.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }
    }
}