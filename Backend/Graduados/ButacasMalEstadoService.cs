using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class ButacaFueraServicio
    {
        public string Asiento { get; set; } = "";
        public string Identificador { get; set; } = "";
        public string Motivo { get; set; } = "";
        public string Fecha { get; set; } = "";
        public string Zona { get; set; } = "";
    }

    public class SolicitudButacaMalEstado
    {
        public string? Motivo { get; set; }
    }

    public class MovimientoAsiento
    {
        public string Ceremonia { get; set; } = "";
        public string Persona { get; set; } = "";
        /// <summary>"Graduado" o "Reservado".</summary>
        public string Tipo { get; set; } = "";
        public string De { get; set; } = "";
        public string A { get; set; } = "";
    }

    public class ResultadoButacaMalEstado
    {
        public ButacaFueraServicio Butaca { get; set; } = new();
        public List<MovimientoAsiento> Movidos { get; set; } = new();
    }

    public class ButacasMalEstadoService
    {
        public const int MaxMotivo = 200;
        private readonly string _cadenaConexion;

        public ButacasMalEstadoService(string cadenaConexion) => _cadenaConexion = cadenaConexion;

        public async Task<List<ButacaFueraServicio>> ListarAsync()
        {
            var lista = new List<ButacaFueraServicio>();
            await using var c = new NpgsqlConnection(_cadenaConexion);
            await c.OpenAsync();
            await using var cmd = new NpgsqlCommand(@"
                SELECT m.identificador_butaca, m.motivo, m.fecha_reporte, b.zona_funcional::text, b.fila, b.numero_asiento
                  FROM butacas_mal_estado m
                  LEFT JOIN catalogo_butacas b ON b.identificador_butaca = m.identificador_butaca
                 ORDER BY b.id_butaca NULLS LAST, m.identificador_butaca;", c);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
            {
                string identificador = l.GetString(0);
                lista.Add(new ButacaFueraServicio
                {
                    Identificador = identificador,
                    Asiento = l.IsDBNull(4) ? (PlanoTeatro.ClaveDesdeIdentificador(identificador) ?? identificador)
                                            : l.GetString(4).Trim() + l.GetInt32(5).ToString(CultureInfo.InvariantCulture),
                    Motivo = l.GetString(1),
                    Fecha = l.GetDateTime(2).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                    Zona = l.IsDBNull(3) ? "" : NombreZona(l.GetString(3))
                });
            }
            return lista;
        }

        public async Task<ResultadoButacaMalEstado> MarcarAsync(string asientoTexto, SolicitudButacaMalEstado datos)
        {
            string motivo = ReglasFront.Limpio(datos.Motivo);
            if (motivo.Length == 0) motivo = "Sin especificar";
            if (motivo.Length > MaxMotivo) throw new ErrorApi($"El motivo es demasiado largo (máximo {MaxMotivo} caracteres).");

            await using var c = new NpgsqlConnection(_cadenaConexion);
            await c.OpenAsync();
            await using var tx = await c.BeginTransactionAsync();

            await using (var bloqueo = new NpgsqlCommand("SELECT pg_advisory_xact_lock(80003);", c, tx))
                await bloqueo.ExecuteScalarAsync();

            Butaca rota = await BuscarButacaAsync(c, tx, asientoTexto);

            await using (var cmd = new NpgsqlCommand(@"
                INSERT INTO butacas_mal_estado (identificador_butaca, motivo, fecha_reporte)
                VALUES (@id, @motivo, now())
                ON CONFLICT (identificador_butaca) DO UPDATE SET motivo = EXCLUDED.motivo;", c, tx))
            {
                cmd.Parameters.AddWithValue("id", rota.Identificador);
                cmd.Parameters.AddWithValue("motivo", motivo);
                await cmd.ExecuteNonQueryAsync();
            }

            var resultado = new ResultadoButacaMalEstado();

            var ocupantes = new List<(string tipo, int idFila, int idEvento, string ceremonia, string persona)>();
            await using (var cmd = new NpgsqlCommand(@"
                SELECT 'Graduado', a.id_registro_aforo, a.id_evento, e.nombre_evento, COALESCE(a.nombre_completo_ocupante, 'Graduado')
                  FROM aforo_logistico a JOIN evento e ON e.id_evento = a.id_evento
                 WHERE a.id_butaca = @b AND e.fecha_ceremonia >= CURRENT_DATE
                UNION ALL
                SELECT 'Reservado', r.id_reservado, r.id_evento, e.nombre_evento, r.nombre_completo
                  FROM asiento_reservado_nombre r JOIN evento e ON e.id_evento = r.id_evento
                 WHERE r.id_butaca = @b AND e.fecha_ceremonia >= CURRENT_DATE
                 ORDER BY 3;", c, tx))
            {
                cmd.Parameters.AddWithValue("b", rota.Id);
                await using var l = await cmd.ExecuteReaderAsync();
                while (await l.ReadAsync())
                    ocupantes.Add((l.GetString(0), l.GetInt32(1), l.GetInt32(2), l.GetString(3), l.GetString(4)));
            }

            if (ocupantes.Count > 0)
            {
                List<Butaca> plano = await LeerPlanoAsync(c, tx);
                var filas = plano.Select(b => b.Fila).Distinct().ToList();   // en el orden del plano
                var malEstado = await LeerMalEstadoAsync(c, tx);

                foreach (int idEvento in ocupantes.Select(o => o.idEvento).Distinct())
                {
                    await using (var bloquear = new NpgsqlCommand("SELECT 1 FROM evento WHERE id_evento = @e FOR UPDATE;", c, tx))
                    {
                        bloquear.Parameters.AddWithValue("e", idEvento);
                        await bloquear.ExecuteScalarAsync();
                    }
                    var ocupadas = await LeerOcupadasAsync(c, tx, idEvento);

                    foreach (var o in ocupantes.Where(x => x.idEvento == idEvento))
                    {
                        Butaca? nueva = Cercana(rota, plano, filas, b => !ocupadas.Contains(b.Id) && !malEstado.Contains(b.Identificador));
                        if (nueva == null)
                            throw new ErrorApi($"No hay una butaca libre de la zona {NombreZona(rota.Zona)} en “{o.ceremonia}” para mover a {o.persona}. No se marcó la butaca {rota.Clave}.");

                        string sql = o.tipo == "Graduado"
                            ? "UPDATE aforo_logistico SET id_butaca = @n WHERE id_registro_aforo = @id;"
                            : "UPDATE asiento_reservado_nombre SET id_butaca = @n WHERE id_reservado = @id;";
                        await using (var mover = new NpgsqlCommand(sql, c, tx))
                        {
                            mover.Parameters.AddWithValue("n", nueva.Id);
                            mover.Parameters.AddWithValue("id", o.idFila);
                            await mover.ExecuteNonQueryAsync();
                        }
                        ocupadas.Add(nueva.Id);
                        resultado.Movidos.Add(new MovimientoAsiento
                        {
                            Ceremonia = o.ceremonia, Persona = o.persona, Tipo = o.tipo, De = rota.Clave, A = nueva.Clave
                        });
                    }
                }
            }

            await tx.CommitAsync();

            resultado.Butaca = new ButacaFueraServicio
            {
                Asiento = rota.Clave, Identificador = rota.Identificador, Motivo = motivo,
                Fecha = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), Zona = NombreZona(rota.Zona)
            };
            return resultado;
        }
        public async Task<ButacaFueraServicio> QuitarAsync(string asientoTexto)
        {
            await using var c = new NpgsqlConnection(_cadenaConexion);
            await c.OpenAsync();
            await using var tx = await c.BeginTransactionAsync();
            Butaca b = await BuscarButacaAsync(c, tx, asientoTexto);
            await using (var cmd = new NpgsqlCommand("DELETE FROM butacas_mal_estado WHERE identificador_butaca = @id;", c, tx))
            {
                cmd.Parameters.AddWithValue("id", b.Identificador);
                if (await cmd.ExecuteNonQueryAsync() == 0)
                    throw new ErrorApi($"La butaca {b.Clave} no estaba marcada en mal estado.");
            }
            await tx.CommitAsync();
            return new ButacaFueraServicio { Asiento = b.Clave, Identificador = b.Identificador, Zona = NombreZona(b.Zona) };
        }

        private sealed class Butaca
        {
            public int Id; public string Fila = ""; public int Numero; public string Identificador = ""; public string Zona = "";
            public string Clave => Fila + Numero.ToString(CultureInfo.InvariantCulture);
        }

        private static Butaca? Cercana(Butaca rota, List<Butaca> plano, List<string> filas, Func<Butaca, bool> libre)
        {
            int filaRota = filas.IndexOf(rota.Fila);
            return plano.Where(b => b.Id != rota.Id && b.Zona == rota.Zona && libre(b))
                        .OrderBy(b => Math.Abs(filas.IndexOf(b.Fila) - filaRota) * 3 + Math.Abs(b.Numero - rota.Numero))
                        .ThenBy(b => Math.Abs(filas.IndexOf(b.Fila) - filaRota))
                        .ThenBy(b => b.Id)
                        .FirstOrDefault();
        }

        private static async Task<Butaca> BuscarButacaAsync(NpgsqlConnection c, NpgsqlTransaction tx, string asientoTexto)
        {
            string texto = (asientoTexto ?? "").Replace(" ", "");
            string? clave = PlanoTeatro.ClaveDesdeIdentificador(texto);
            if (clave == null) throw new ErrorApi("Escribe el asiento como fila y número, por ejemplo C5.");
            string fila = clave.Substring(0, 1);
            int numero = int.Parse(clave.Substring(1), CultureInfo.InvariantCulture);

            await using var cmd = new NpgsqlCommand(@"
                SELECT id_butaca, fila, numero_asiento, identificador_butaca, zona_funcional::text
                  FROM catalogo_butacas WHERE fila = @f AND numero_asiento = @n;", c, tx);
            cmd.Parameters.AddWithValue("f", fila);
            cmd.Parameters.AddWithValue("n", numero);
            await using var l = await cmd.ExecuteReaderAsync();
            if (!await l.ReadAsync()) throw new ErrorApi($"La butaca {clave} no existe en el plano del teatro.");
            return new Butaca { Id = l.GetInt32(0), Fila = l.GetString(1).Trim(), Numero = l.GetInt32(2), Identificador = l.GetString(3), Zona = l.GetString(4) };
        }

        private static async Task<List<Butaca>> LeerPlanoAsync(NpgsqlConnection c, NpgsqlTransaction tx)
        {
            var plano = new List<Butaca>();
            await using var cmd = new NpgsqlCommand(
                "SELECT id_butaca, fila, numero_asiento, identificador_butaca, zona_funcional::text FROM catalogo_butacas ORDER BY id_butaca;", c, tx);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync())
                plano.Add(new Butaca { Id = l.GetInt32(0), Fila = l.GetString(1).Trim(), Numero = l.GetInt32(2), Identificador = l.GetString(3), Zona = l.GetString(4) });
            return plano;
        }

        private static async Task<HashSet<string>> LeerMalEstadoAsync(NpgsqlConnection c, NpgsqlTransaction tx)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            await using var cmd = new NpgsqlCommand("SELECT identificador_butaca FROM butacas_mal_estado;", c, tx);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync()) ids.Add(l.GetString(0));
            return ids;
        }

        private static async Task<HashSet<int>> LeerOcupadasAsync(NpgsqlConnection c, NpgsqlTransaction tx, int idEvento)
        {
            var ids = new HashSet<int>();
            await using var cmd = new NpgsqlCommand(@"
                SELECT id_butaca FROM aforo_logistico WHERE id_evento = @e
                UNION SELECT id_butaca FROM asiento_reservado_nombre WHERE id_evento = @e;", c, tx);
            cmd.Parameters.AddWithValue("e", idEvento);
            await using var l = await cmd.ExecuteReaderAsync();
            while (await l.ReadAsync()) ids.Add(l.GetInt32(0));
            return ids;
        }

        private static string NombreZona(string zona) => zona switch
        {
            "GENERAL" => "General",
            "ACCESIBILIDAD_PRIORITARIA" => "Accesibilidad prioritaria",
            "COORDINACION_PADRINOS" => "Coordinación y padrinos",
            "TRANSMISION_TECNICA" => "Transmisión técnica",
            _ => zona
        };
    }
}