using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{

    public class CarreraConteo
    {
        public string Carrera { get; set; } = "";
        public int Graduados { get; set; }
        public string Departamento { get; set; } = "";
    }

    public class SolicitudPropuesta
    {
        public string? Semestre { get; set; }
        public int? LugaresReserva { get; set; }
        public List<CarreraConteo>? Carreras { get; set; }
    }

    public class GrupoPropuesto
    {
        public int Numero { get; set; }
        public int Dia { get; set; }
        public string Turno { get; set; } = "";
        public bool Emergencia { get; set; }
        public List<CarreraConteo> Carreras { get; set; } = new();
        public int TotalGraduados { get; set; }
        public List<string> Departamentos { get; set; } = new();
        public double PasesEstimados { get; set; }
    }

    public class DepartamentoPartido
    {
        public string Departamento { get; set; } = "";
        public int Graduados { get; set; }
        public List<int> Ceremonias { get; set; } = new();
        public bool MismoDia { get; set; }
        public string Motivo { get; set; } = "";
    }

    public class PropuestaCeremonias
    {
        public string Semestre { get; set; } = "";
        public int MaxPorCeremonia { get; set; } = ReglasFront.MaxGraduadosPorEvento;
        public int LugaresReserva { get; set; }
        public int CapacidadPorCeremonia { get; set; } = ReglasFront.MaxGraduadosPorEvento;
        public int CeremoniasExistentes { get; set; }
        public int CeremoniasOrdinariasExistentes { get; set; }
        public int TotalGraduados { get; set; }
        public int Dias { get; set; }
        public int CeremoniasPorDia { get; set; } = ReglasFront.MaxCeremoniasPorDia;
        public int HoraInicioTarde { get; set; } = ReglasFront.HoraInicioTarde;
        public List<GrupoPropuesto> Grupos { get; set; } = new();
        public List<string> YaAsignadas { get; set; } = new();
        public List<CarreraConteo> Excedidas { get; set; } = new();
        public List<DepartamentoPartido> DepartamentosPartidos { get; set; } = new();
        public List<string> Advertencias { get; set; } = new();
        public bool RequiereConfirmarEmergencia { get; set; }
        public bool Aplicable { get; set; }
    }

    public class CeremoniaAAplicar
    {
        public string? Fecha { get; set; }
        public string? Hora { get; set; }
        public string? Nombre { get; set; }
        public bool? Emergencia { get; set; }
        public List<string>? Carreras { get; set; }
    }

    public class SolicitudAplicarPropuesta
    {
        public List<CeremoniaAAplicar>? Ceremonias { get; set; }
    }


    public static class RepartoCeremonias
    {
        public const int MaxLugaresReserva = 40;


        public static List<List<CarreraConteo>> Repartir(IList<CarreraConteo> carreras, int capacidad, int maxCarreras,
                                                         Func<CarreraConteo, string>? departamento = null)
        {
            if (carreras.Count == 0) return new List<List<CarreraConteo>>();
            if (carreras.Any(c => c.Graduados < 1 || c.Graduados > capacidad))
                throw new ArgumentException("Cada carrera debe tener entre 1 y la capacidad de egresados.");

            CarreraConteo[] items = carreras.OrderByDescending(c => c.Graduados)
                                            .ThenBy(c => c.Carrera, StringComparer.Ordinal).ToArray();
            int total = items.Sum(c => c.Graduados);

            int minimo = Math.Max((total + capacidad - 1) / capacidad, (items.Length + maxCarreras - 1) / maxCarreras);

            for (int k = minimo; k <= items.Length; k++)
            {
                int[]? asignacion = Optimizar(items, k, capacidad, maxCarreras);
                if (asignacion == null) continue;

                if (departamento != null)
                    asignacion = OptimizarDepartamentos(items, k, capacidad, maxCarreras, departamento, asignacion);

                var grupos = Enumerable.Range(0, k).Select(_ => new List<CarreraConteo>()).ToList();
                for (int i = 0; i < items.Length; i++) grupos[asignacion[i]].Add(items[i]);
                return grupos.Where(g => g.Count > 0).ToList();
            }

            return items.Select(c => new List<CarreraConteo> { c }).ToList();
        }

        public static List<List<CarreraConteo>> OrdenarPorDias(List<List<CarreraConteo>> grupos, Func<CarreraConteo, string> departamento)
        {
            int n = grupos.Count;
            if (n <= 2 || n > 12) return grupos;
            var deptos = grupos.Select(g => g.Select(departamento).Where(d => !d.StartsWith("Sin departamento", StringComparison.Ordinal))
                                              .ToHashSet(StringComparer.Ordinal)).ToArray();
            int Compartidos(int a, int b) => deptos[a].Count(deptos[b].Contains);

            (int compartidos, int sola, int distancia) mejorPuntaje = (-1, -1, int.MaxValue);
            List<(int a, int b)>? mejor = null;
            var usado = new bool[n];
            var actual = new List<(int a, int b)>();

            void Buscar(int compartidos, int sola, int distancia)
            {
                int i = Array.IndexOf(usado, false);
                if (i < 0)
                {
                    var p = (compartidos, sola, distancia);
                    if (p.compartidos > mejorPuntaje.compartidos ||
                        (p.compartidos == mejorPuntaje.compartidos && (p.sola > mejorPuntaje.sola ||
                        (p.sola == mejorPuntaje.sola && p.distancia < mejorPuntaje.distancia))))
                    { mejorPuntaje = p; mejor = actual.ToList(); }
                    return;
                }
                usado[i] = true;
                if (n % 2 == 1 && sola < 0)            
                { actual.Add((i, -1)); Buscar(compartidos, i, distancia); actual.RemoveAt(actual.Count - 1); }
                for (int j = i + 1; j < n; j++)
                {
                    if (usado[j]) continue;
                    usado[j] = true; actual.Add((i, j));
                    Buscar(compartidos + Compartidos(i, j), sola, distancia + (j - i));
                    actual.RemoveAt(actual.Count - 1); usado[j] = false;
                }
                usado[i] = false;
            }
            Buscar(0, n % 2 == 1 ? -1 : int.MaxValue, 0);

            var dias = mejor!.OrderBy(d => d.b < 0 ? 1 : 0).ThenBy(d => d.a).ToList();
            var orden = new List<List<CarreraConteo>>();
            foreach (var (a, b) in dias) { orden.Add(grupos[a]); if (b >= 0) orden.Add(grupos[b]); }
            return orden;
        }

        public static int ContarPartidos(IEnumerable<IEnumerable<CarreraConteo>> grupos, Func<CarreraConteo, string> departamento) =>
            grupos.SelectMany((g, i) => g.Select(c => (depto: departamento(c), i)))
                  .GroupBy(x => x.depto)
                  .Sum(d => d.Select(x => x.i).Distinct().Count() - 1);


        private static int[]? Optimizar(CarreraConteo[] items, int k, int capacidad, int maxCarreras)
        {
            int n = items.Length;
            var carga = new int[k];
            var cuenta = new int[k];
            var actual = new int[n];
            int[]? mejor = null;
            int mejorMaximo = int.MaxValue;
            long nodos = 0;
            const long LimiteNodos = 4_000_000;

            var restante = new int[n + 1];
            for (int i = n - 1; i >= 0; i--) restante[i] = restante[i + 1] + items[i].Graduados;
            int total = restante[0];

            void Buscar(int i, int maximoActual)
            {
                if (nodos++ > LimiteNodos) return;
                if (i == n)
                {
                    for (int b = 0; b < k; b++) if (cuenta[b] == 0) return;
                    if (maximoActual < mejorMaximo)
                    {
                        mejorMaximo = maximoActual;
                        mejor = (int[])actual.Clone();
                    }
                    return;
                }

                int cotaParejo = (total + k - 1) / k;
                if (Math.Max(maximoActual, cotaParejo) >= mejorMaximo) return;

                int vacias = 0;
                for (int b = 0; b < k; b++) if (cuenta[b] == 0) vacias++;
                if (vacias > n - i) return;

                for (int b = 0; b < k; b++)
                {
                    bool repetida = false;
                    for (int previa = 0; previa < b; previa++)
                        if (carga[previa] == carga[b] && cuenta[previa] == cuenta[b]) { repetida = true; break; }
                    if (repetida) continue;

                    int nueva = carga[b] + items[i].Graduados;
                    if (nueva > capacidad || cuenta[b] + 1 > maxCarreras) continue;
                    if (nueva >= mejorMaximo) continue;

                    carga[b] = nueva; cuenta[b]++; actual[i] = b;
                    Buscar(i + 1, Math.Max(maximoActual, nueva));
                    carga[b] -= items[i].Graduados; cuenta[b]--;
                }
            }

            Buscar(0, 0);
            return mejor;
        }

        private static int[] OptimizarDepartamentos(CarreraConteo[] items, int k, int capacidad, int maxCarreras,
                                                    Func<CarreraConteo, string> departamento, int[] inicial)
        {
            int n = items.Length;

            var nombres = items.Select(departamento).Distinct(StringComparer.Ordinal).ToList();
            var totalDepto = nombres.ToDictionary(d => d, d => items.Where(c => departamento(c) == d).Sum(c => c.Graduados), StringComparer.Ordinal);
            nombres = nombres.OrderByDescending(d => totalDepto[d]).ThenBy(d => d, StringComparer.Ordinal).ToList();
            var idDepto = nombres.Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i, StringComparer.Ordinal);
            int D = nombres.Count;

            int[] orden = Enumerable.Range(0, n)
                .OrderBy(i => idDepto[departamento(items[i])])
                .ThenByDescending(i => items[i].Graduados)
                .ThenBy(i => items[i].Carrera, StringComparer.Ordinal).ToArray();
            int[] tam = orden.Select(i => items[i].Graduados).ToArray();
            int[] dep = orden.Select(i => idDepto[departamento(items[i])]).ToArray();
            int total = tam.Sum();

            var minCeremonias = new int[D];
            for (int d = 0; d < D; d++)
            {
                int suma = 0, cantidad = 0;
                for (int j = 0; j < n; j++) if (dep[j] == d) { suma += tam[j]; cantidad++; }
                minCeremonias[d] = Math.Max((suma + capacidad - 1) / capacidad, (cantidad + maxCarreras - 1) / maxCarreras);
            }

            int Partidos(int[] asignacionEnOrden)
            {
                var vistos = new HashSet<(int, int)>();
                for (int j = 0; j < n; j++) vistos.Add((dep[j], asignacionEnOrden[j]));
                return vistos.GroupBy(v => v.Item1).Sum(g => g.Count() - 1);
            }

            var mejor = new int[n];
            for (int j = 0; j < n; j++) mejor[j] = inicial[orden[j]];
            int mejorPartidos = Partidos(mejor);
            int mejorMaximo = Enumerable.Range(0, k).Max(b => Enumerable.Range(0, n).Where(j => mejor[j] == b).Sum(j => tam[j]));

            var carga = new int[k];
            var cuenta = new int[k];
            var presentes = new int[k, D];     
            var ceremoniasDepto = new int[D]; 
            var actual = new int[n];
            long nodos = 0;

            var reloj = System.Diagnostics.Stopwatch.StartNew();
            const long MaxMilisegundos = 3000;
            bool agotado = false;
            int cotaParejo = (total + k - 1) / k;

            int CotaPartidos()
            {
                int s = 0;
                for (int d = 0; d < D; d++) s += Math.Max(ceremoniasDepto[d], minCeremonias[d]) - 1;
                return s;
            }

            void Buscar(int j, int maximoActual)
            {
                if (agotado) return;
                if ((++nodos & 0xFFF) == 0 && reloj.ElapsedMilliseconds > MaxMilisegundos) { agotado = true; return; }
                if (j == n)
                {
                    for (int b = 0; b < k; b++) if (cuenta[b] == 0) return;
                    int p = CotaPartidos();
                    if (p < mejorPartidos || (p == mejorPartidos && maximoActual < mejorMaximo))
                    {
                        mejorPartidos = p; mejorMaximo = maximoActual; mejor = (int[])actual.Clone();
                    }
                    return;
                }

                int cotaP = CotaPartidos();
                int cotaM = Math.Max(maximoActual, cotaParejo);
                if (cotaP > mejorPartidos || (cotaP == mejorPartidos && cotaM >= mejorMaximo)) return;

                int vacias = 0;
                for (int b = 0; b < k; b++) if (cuenta[b] == 0) vacias++;
                if (vacias > n - j) return;

                int d = dep[j];
                for (int pasada = 0; pasada < 2; pasada++)
                {
                    bool vaciaProbada = false;
                    for (int b = 0; b < k; b++)
                    {
                        bool tieneDepto = presentes[b, d] > 0;
                        if ((pasada == 0) != tieneDepto) continue;
                        if (cuenta[b] == 0) { if (vaciaProbada) continue; vaciaProbada = true; }  

                        int nueva = carga[b] + tam[j];
                        if (nueva > capacidad || cuenta[b] + 1 > maxCarreras) continue;

                        carga[b] = nueva; cuenta[b]++; actual[j] = b;
                        if (presentes[b, d]++ == 0) ceremoniasDepto[d]++;
                        Buscar(j + 1, Math.Max(maximoActual, nueva));
                        if (--presentes[b, d] == 0) ceremoniasDepto[d]--;
                        carga[b] -= tam[j]; cuenta[b]--;
                    }
                }
            }

            Buscar(0, 0);

            var resultado = new int[n];
            for (int j = 0; j < n; j++) resultado[orden[j]] = mejor[j];
            return resultado;
        }
    }


    public class PropuestaCeremoniasService
    {
        private readonly string _cadenaConexion;
        private readonly EventosFrontService _eventos;

        public PropuestaCeremoniasService(string cadenaConexion, EventosFrontService eventos)
        {
            _cadenaConexion = cadenaConexion;
            _eventos = eventos;
        }

        public static string NombreDepartamento(string? enBaseDeDatos)
        {
            string clave = ReglasFront.Normalizar(enBaseDeDatos);
            switch (clave)
            {
                case "": case "POR ASIGNAR": return "Sin departamento";
                case "SISTEMAS Y COMPUTACION": return "Sistemas y Computación";
                case "CIENCIAS ECONOMICO ADMINISTRATIVAS": return "Ciencias Económico-Administrativas";
                case "ELECTRICA Y ELECTRONICA": return "Eléctrica y Electrónica";
                case "METAL MECANICA": return "Metal-Mecánica";
                case "QUIMICA Y BIOQUIMICA": return "Química y Bioquímica";
                case "CIENCIAS DE LA TIERRA": return "Ciencias de la Tierra";
                case "CENTRO DE GRADUADOS": return "Centro de Graduados";
                case "INDUSTRIAL": return "Industrial";
            }
            string minusculas = CultureInfo.GetCultureInfo("es-MX").TextInfo.ToTitleCase(ReglasFront.Limpio(enBaseDeDatos).ToLowerInvariant());
            return System.Text.RegularExpressions.Regex.Replace(minusculas, @"\b(Y|De|La|Las|Los|Del|En)\b", m => m.Value.ToLowerInvariant());
        }

        public async Task<PropuestaCeremonias> ProponerAsync(SolicitudPropuesta datos)
        {
            string semestre = ReglasFront.Limpio(datos.Semestre);
            if (!System.Text.RegularExpressions.Regex.IsMatch(semestre, @"^\d{4}-[12]$"))
                throw new ErrorApi("Indica el semestre con el formato 2026-1 o 2026-2.");

            int reserva = datos.LugaresReserva ?? 0;
            if (reserva < 0 || reserva > RepartoCeremonias.MaxLugaresReserva)
                throw new ErrorApi($"Los lugares de reserva deben ir de 0 a {RepartoCeremonias.MaxLugaresReserva}.");
            int capacidad = ReglasFront.MaxGraduadosPorEvento - reserva;

            var conteos = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (CarreraConteo c in datos.Carreras ?? new List<CarreraConteo>())
            {
                string? canon = ReglasFront.CarreraCanonica(c.Carrera);
                if (canon == null)
                    throw new ErrorApi($"La carrera “{ReglasFront.Limpio(c.Carrera)}” no está en el catálogo.");
                if (c.Graduados < 0)
                    throw new ErrorApi($"La carrera “{canon}” tiene un número de egresados inválido.");
                conteos[canon] = conteos.GetValueOrDefault(canon) + c.Graduados;
            }

            int existentes = 0, ordinarias = 0;
            var ocupadas = new HashSet<string>(StringComparer.Ordinal);
            var deptoDe = new Dictionary<string, string>(StringComparer.Ordinal);   
            await using (var conexion = new NpgsqlConnection(_cadenaConexion))
            {
                await conexion.OpenAsync();
                var idsSemestre = new Dictionary<int, bool>();   
                await using (var cmd = new NpgsqlCommand("SELECT id_evento, fecha_ceremonia, es_emergencia FROM evento;", conexion))
                await using (var lector = await cmd.ExecuteReaderAsync())
                {
                    while (await lector.ReadAsync())
                        if (ReglasFront.Semestre(lector.GetDateTime(1)) == semestre)
                            idsSemestre[lector.GetInt32(0)] = lector.GetBoolean(2);
                }
                existentes = idsSemestre.Count;
                ordinarias = idsSemestre.Count(e => !e.Value);

                await using (var cmd = new NpgsqlCommand(@"
                    SELECT ec.id_evento, c.nombre_carrera
                      FROM evento_carreras ec JOIN catalogo_carreras c ON c.id_carrera = ec.id_carrera;", conexion))
                await using (var lector = await cmd.ExecuteReaderAsync())
                {
                    while (await lector.ReadAsync())
                        if (idsSemestre.ContainsKey(lector.GetInt32(0)))
                            ocupadas.Add(ReglasFront.NombreParaFront(lector.GetString(1)));
                }

                await using (var cmd = new NpgsqlCommand(@"
                    SELECT c.nombre_carrera, d.nombre_departamento
                      FROM catalogo_carreras c LEFT JOIN catalogo_departamentos d ON d.id_departamento = c.id_departamento;", conexion))
                await using (var lector = await cmd.ExecuteReaderAsync())
                {
                    while (await lector.ReadAsync())
                        deptoDe[ReglasFront.NombreParaFront(lector.GetString(0))] =
                            NombreDepartamento(lector.IsDBNull(1) ? null : lector.GetString(1));
                }
            }

            string Depto(string carrera) => deptoDe.TryGetValue(carrera, out var d) && d != "Sin departamento" ? d : "Sin departamento · " + carrera;
            string DeptoVisible(string carrera) => deptoDe.TryGetValue(carrera, out var d) ? d : "Sin departamento";

            var propuesta = new PropuestaCeremonias
            {
                Semestre = semestre,
                LugaresReserva = reserva,
                CapacidadPorCeremonia = capacidad,
                CeremoniasExistentes = existentes,
                CeremoniasOrdinariasExistentes = ordinarias
            };

            var ordenCatalogo = ReglasFront.CarrerasFront.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i, StringComparer.Ordinal);
            int Orden(string c) => ordenCatalogo.GetValueOrDefault(c, int.MaxValue);

            var porRepartir = new List<CarreraConteo>();
            var propias = new List<CarreraConteo>();   
            foreach (var par in conteos.OrderBy(p => Orden(p.Key)))
            {
                if (par.Value == 0) continue;                                   
                if (ocupadas.Contains(par.Key)) { propuesta.YaAsignadas.Add(par.Key); continue; }
                var conteo = new CarreraConteo { Carrera = par.Key, Graduados = par.Value, Departamento = DeptoVisible(par.Key) };
                if (par.Value > ReglasFront.MaxGraduadosPorEvento) { propuesta.Excedidas.Add(conteo); continue; }
                if (par.Value > capacidad) { propias.Add(conteo); continue; }
                porRepartir.Add(conteo);
            }
            propuesta.TotalGraduados = porRepartir.Sum(c => c.Graduados) + propias.Sum(c => c.Graduados);

            foreach (CarreraConteo e in propuesta.Excedidas)
                propuesta.Advertencias.Add(
                    $"{e.Carrera} tiene {e.Graduados} egresados y el máximo por ceremonia es {ReglasFront.MaxGraduadosPorEvento}. " +
                    $"Una carrera no se parte, así que no se incluyó en la propuesta y hay que resolverlo a mano con la coordinación " +
                    $"(necesitaría al menos {(e.Graduados + ReglasFront.MaxGraduadosPorEvento - 1) / ReglasFront.MaxGraduadosPorEvento} ceremonias propias).");
            foreach (CarreraConteo p in propias)
                propuesta.Advertencias.Add(
                    $"{p.Carrera} tiene {p.Graduados} egresados: no cabe con {reserva} lugares de reserva, así que va sola en su ceremonia " +
                    $"y le quedan {ReglasFront.MaxGraduadosPorEvento - p.Graduados} lugares libres.");
            if (propuesta.YaAsignadas.Count > 0)
                propuesta.Advertencias.Add("Ya tienen ceremonia en este semestre y no se vuelven a repartir: " + string.Join(", ", propuesta.YaAsignadas) + ".");

            List<List<CarreraConteo>> grupos = RepartoCeremonias.Repartir(porRepartir, capacidad, ReglasFront.MaxCarrerasPorEvento, c => Depto(c.Carrera));
            grupos.AddRange(propias.Select(p => new List<CarreraConteo> { p }));

            List<CarreraConteo> OrdenarDentro(List<CarreraConteo> g)
            {
                var porDepto = g.GroupBy(c => Depto(c.Carrera))
                                .OrderByDescending(d => d.Sum(c => c.Graduados))
                                .ThenBy(d => d.Min(c => Orden(c.Carrera)));
                return porDepto.SelectMany(d => d.OrderBy(c => Orden(c.Carrera))).ToList();
            }
            grupos = grupos.Select(OrdenarDentro).OrderBy(g => g.Min(c => Orden(c.Carrera))).ToList();
            grupos = RepartoCeremonias.OrdenarPorDias(grupos, c => Depto(c.Carrera));

            int espaciosOrdinarios = Math.Max(0, ReglasFront.MaxCeremoniasOrdinarias - ordinarias);
            int numero = 0;
            foreach (List<CarreraConteo> g in grupos)
            {
                numero++;
                int suma = g.Sum(c => c.Graduados);
                double? pases = AcomodoFront.PasesFormula(suma);
                propuesta.Grupos.Add(new GrupoPropuesto
                {
                    Numero = numero,
                    Dia = (numero + 1) / ReglasFront.MaxCeremoniasPorDia,
                    Turno = numero % ReglasFront.MaxCeremoniasPorDia == 1 ? "Mañana" : "Tarde",
                    Carreras = g,
                    TotalGraduados = suma,
                    Departamentos = g.Select(c => c.Departamento).Distinct(StringComparer.Ordinal).ToList(),
                    PasesEstimados = Math.Round(Math.Min(pases ?? 0, AcomodoFront.MaxInvitados), 2),
                    Emergencia = numero > espaciosOrdinarios      // lo que no cabe en las 6 ordinarias es emergencia
                });
            }

            foreach (var d in propuesta.Grupos.SelectMany(g => g.Carreras.Select(c => (c, g.Numero)))
                                              .Where(x => !x.c.Departamento.StartsWith("Sin departamento", StringComparison.Ordinal))
                                              .GroupBy(x => x.c.Departamento))
            {
                var ceremonias = d.Select(x => x.Numero).Distinct().OrderBy(x => x).ToList();
                if (ceremonias.Count < 2) continue;
                int egresados = d.Sum(x => x.c.Graduados);
                int carreras = d.Count();
                string motivo = egresados > capacidad
                    ? $"tiene {egresados} egresados y no cabe en una sola ceremonia de {capacidad}"
                    : carreras > ReglasFront.MaxCarrerasPorEvento
                        ? $"tiene {carreras} carreras y el máximo por ceremonia es {ReglasFront.MaxCarrerasPorEvento}"
                        : "juntarlo obligaría a crear una ceremonia más";
                bool mismoDia = ceremonias.Select(c => (c + 1) / ReglasFront.MaxCeremoniasPorDia).Distinct().Count() == 1;
                propuesta.DepartamentosPartidos.Add(new DepartamentoPartido
                {
                    Departamento = d.Key, Graduados = egresados, Ceremonias = ceremonias, MismoDia = mismoDia, Motivo = motivo
                });
            }

            propuesta.Dias = (propuesta.Grupos.Count + ReglasFront.MaxCeremoniasPorDia - 1) / ReglasFront.MaxCeremoniasPorDia;
            int ceremoniasTotales = existentes + propuesta.Grupos.Count;
            propuesta.RequiereConfirmarEmergencia = propuesta.Grupos.Any(g => g.Emergencia) && ceremoniasTotales <= ReglasFront.MaxCeremoniasSemestre;

            if (propuesta.Grupos.Count == 0)
            {
                propuesta.Aplicable = false;
                if (propuesta.Excedidas.Count == 0 && propuesta.YaAsignadas.Count == 0)
                    propuesta.Advertencias.Add("No hay carreras con egresados que repartir.");
            }
            else if (ceremoniasTotales > ReglasFront.MaxCeremoniasSemestre)
            {
                propuesta.Aplicable = false;
                propuesta.Advertencias.Add(
                    $"Se necesitarían {ceremoniasTotales} ceremonias en el semestre {semestre} (ya hay {existentes}) y el máximo es " +
                    $"{ReglasFront.MaxCeremoniasSemestre} ({ReglasFront.MaxCeremoniasOrdinarias} ordinarias + 1 de emergencia). " +
                    (reserva > 0 ? $"Prueba con menos lugares de reserva (ahora {reserva}) o revisa" : "Hay que revisar") + " el reparto con la coordinación.");
            }
            else
            {
                propuesta.Aplicable = true;
                if (propuesta.RequiereConfirmarEmergencia)
                    propuesta.Advertencias.Add(
                        $"Con las {ReglasFront.MaxCeremoniasOrdinarias} ceremonias ordinarias no alcanza: la ceremonia {propuesta.Grupos.Last().Numero} sería la 7.ª, de EMERGENCIA. Confírmala para crearla.");
            }

            if (propuesta.Excedidas.Count > 0 && ceremoniasTotales + propuesta.Excedidas.Sum(e => (e.Graduados + 159) / 160) > ReglasFront.MaxCeremoniasSemestre)
                propuesta.Advertencias.Add(
                    $"Ojo: contando las ceremonias que necesitarían las carreras de más de {ReglasFront.MaxGraduadosPorEvento}, el semestre pasaría de {ReglasFront.MaxCeremoniasSemestre} ceremonias.");

            return propuesta;
        }

        public async Task<List<EventoFront>> AplicarAsync(SolicitudAplicarPropuesta datos)
        {
            var solicitudes = (datos.Ceremonias ?? new List<CeremoniaAAplicar>())
                .Select(c => new SolicitudCrearEvento
                {
                    Fecha = c.Fecha,
                    Hora = c.Hora,
                    Nombre = c.Nombre,
                    Carreras = c.Carreras,
                    Emergencia = c.Emergencia
                }).ToList();

            return await _eventos.CrearEventosAsync(solicitudes);
        }
    }
}