using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class AlumnoAcomodo
    {
        public int Id { get; set; }
        public string Carrera { get; set; } = "";          
        public string ApellidoPaterno { get; set; } = "";
        public string ApellidoMaterno { get; set; } = "";
        public string Nombre { get; set; } = "";
        public bool AsientoFijo { get; set; }
        public string? Fila { get; set; }
        public int? Asiento { get; set; }
        public bool InvitadosManual { get; set; }
        public int Invitados { get; set; }
    }

    public sealed class ComparadorEspanol : IComparer<string>
    {
        public static readonly ComparadorEspanol Instancia = new();

        private const string OrdenSignos = " _-,;:!?.'\"()[]{}@*/\\&#%`^+<=>|~$";

        private readonly struct Pieza
        {
            public readonly int Clase;      
            public readonly int Peso;       
            public readonly string Digitos; 
            public Pieza(int clase, int peso, string digitos) { Clase = clase; Peso = peso; Digitos = digitos; }
        }
        private const string ConAcento = "ÀÁÂÃÄÅàáâãäåÈÉÊËèéêëÌÍÎÏìíîïÒÓÔÕÖòóôõöÙÚÛÜùúûüÝýÿÇç";
        private const string SinAcento  = "AAAAAAaaaaaaEEEEeeeeIIIIiiiiOOOOOoooooUUUUuuuuYyyCc";

        private static char QuitarAcento(char c)
        {
            int i = ConAcento.IndexOf(c);
            return i >= 0 ? SinAcento[i] : c;
        }

        private static List<Pieza> Descomponer(string texto)
        {
            var piezas = new List<Pieza>();
            string t = texto ?? "";
            var sb = new StringBuilder();
            int i = 0;
            while (i < t.Length)
            {
                char c = t[i];

                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                {
                    if (c == '̃' && piezas.Count > 0)
                    {
                        Pieza ultima = piezas[^1];
                        if (ultima.Clase == 2 && ultima.Peso == ('n' - 'a') * 2)
                            piezas[^1] = new Pieza(2, ultima.Peso + 1, "");
                    }
                    i++;
                    continue;
                }

                if (c >= '0' && c <= '9')
                {
                    sb.Clear();
                    while (i < t.Length && t[i] >= '0' && t[i] <= '9') { sb.Append(t[i]); i++; }
                    piezas.Add(new Pieza(1, 0, sb.ToString().TrimStart('0')));
                    continue;
                }

                if (c == 'ñ' || c == 'Ñ')
                {
                    piezas.Add(new Pieza(2, ('n' - 'a') * 2 + 1, ""));
                    i++;
                    continue;
                }

                char minuscula = char.ToLowerInvariant(QuitarAcento(c));
                if (minuscula >= 'a' && minuscula <= 'z')
                {
                    piezas.Add(new Pieza(2, (minuscula - 'a') * 2, ""));
                    i++;
                    continue;
                }

                if (char.IsLetter(c)) 
                {
                    piezas.Add(new Pieza(2, 100 + char.ToLowerInvariant(c), ""));
                    i++;
                    continue;
                }

                int posicion = OrdenSignos.IndexOf(c);
                piezas.Add(new Pieza(0, posicion >= 0 ? posicion : 1000 + c, ""));
                i++;
            }
            return piezas;
        }

        public int Compare(string? x, string? y)
        {
            List<Pieza> a = Descomponer(x ?? ""), b = Descomponer(y ?? "");
            int n = Math.Min(a.Count, b.Count);
            for (int i = 0; i < n; i++)
            {
                Pieza p = a[i], q = b[i];
                if (p.Clase != q.Clase) return p.Clase < q.Clase ? -1 : 1;
                if (p.Clase == 1)
                {
                    if (p.Digitos.Length != q.Digitos.Length) return p.Digitos.Length < q.Digitos.Length ? -1 : 1;
                    int c = string.CompareOrdinal(p.Digitos, q.Digitos);
                    if (c != 0) return c < 0 ? -1 : 1;
                }
                else if (p.Peso != q.Peso)
                {
                    return p.Peso < q.Peso ? -1 : 1;
                }
            }
            return a.Count == b.Count ? 0 : (a.Count < b.Count ? -1 : 1);
        }
    }

    public static class AcomodoFront
    {
        public const int CapacidadTeatro = 535;
        public const int CapacidadBaseInvitados = 500;   
        public const int MaxInvitados = 3;


        private static int CompararCampo(string? x, string? y)
        {
            string a = ReglasFront.Limpio(x), b = ReglasFront.Limpio(y);
            if (a.Length == 0 && b.Length > 0) return 1;
            if (a.Length > 0 && b.Length == 0) return -1;
            return ComparadorEspanol.Instancia.Compare(a, b);
        }

        public static List<AlumnoAcomodo> Ordenar(IEnumerable<AlumnoAcomodo> alumnos, IList<string> carrerasEvento)
        {
            int Pos(string carrera)
            {
                int i = carrerasEvento.IndexOf(carrera);
                return i < 0 ? 999 : i;
            }

            var lista = alumnos.OrderBy(a => a.Id).ToList();   
            var comparacion = Comparer<AlumnoAcomodo>.Create((a, b) =>
            {
                int c = Pos(a.Carrera).CompareTo(Pos(b.Carrera));
                if (c != 0) return c;
                c = CompararCampo(a.ApellidoPaterno, b.ApellidoPaterno);
                if (c != 0) return c;
                c = CompararCampo(a.ApellidoMaterno, b.ApellidoMaterno);
                if (c != 0) return c;
                return CompararCampo(a.Nombre, b.Nombre);
            });

            return lista.OrderBy(a => a, comparacion).ToList();
        }

        public static List<AlumnoAcomodo> Acomodar(
            IList<AlumnoAcomodo> alumnos, IList<string> carrerasEvento, ISet<string>? asientosNoDisponibles = null)
        {
            List<AlumnoAcomodo> orden = Ordenar(alumnos, carrerasEvento);

            var fijos = new HashSet<string>(
                alumnos.Where(a => a.AsientoFijo && !string.IsNullOrEmpty(a.Fila) && a.Asiento.HasValue)
                       .Select(a => a.Fila + a.Asiento!.Value.ToString(CultureInfo.InvariantCulture)));

            List<string> secuencia = PlanoTeatro.SecuenciaGraduados()
                .Where(k => !fijos.Contains(k) && (asientosNoDisponibles == null || !asientosNoDisponibles.Contains(k)))
                .ToList();

            int i = 0;
            foreach (AlumnoAcomodo a in orden)
            {
                if (a.AsientoFijo) continue;
                if (i >= secuencia.Count) { a.Fila = null; a.Asiento = null; continue; }
                InfoAsiento info = PlanoTeatro.Info(secuencia[i++])!;
                a.Fila = info.Fila;
                a.Asiento = info.Numero;
            }
            return orden;
        }

        public static double? PasesFormula(int totalGraduados) =>
            totalGraduados > 0 ? (CapacidadBaseInvitados - (double)totalGraduados) / totalGraduados : null;

        public static void DistribuirInvitados(IList<AlumnoAcomodo> alumnos, double pases, IList<string> carrerasEvento)
        {
            List<AlumnoAcomodo> auto = Ordenar(alumnos.Where(a => !a.InvitadosManual), carrerasEvento);
            int n = auto.Count;
            if (n == 0) return;

            int baseInvitados = (int)Math.Floor(pases + 1e-9);
            if (baseInvitados >= MaxInvitados)
            {
                foreach (AlumnoAcomodo a in auto) a.Invitados = MaxInvitados;
                return;
            }
            double r0 = Math.Floor((pases - baseInvitados) * n + 0.5);
            int r = (int)Math.Max(0, Math.Min(n, r0));
            for (int i = 0; i < n; i++)
            {
                int extra = (int)(Math.Floor((double)((i + 1) * r) / n) - Math.Floor((double)(i * r) / n));
                auto[i].Invitados = Math.Max(0, Math.Min(baseInvitados + extra, MaxInvitados));
            }
        }
    }
}