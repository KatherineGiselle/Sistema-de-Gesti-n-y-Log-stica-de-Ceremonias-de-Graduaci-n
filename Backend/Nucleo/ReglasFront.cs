using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public static class ReglasFront
    {
        public const int MaxCarrerasPorEvento = 10;

        public const int MaxGraduadosPorEvento = 160;

        public const int MaxCeremoniasOrdinarias = 6;
        public const int MaxCeremoniasSemestre = 7;
        public const int MaxCeremoniasPorDia = 2;
        public const int HoraInicioTarde = 14;

        private static readonly string[] CarrerasPredeterminadas =
        {
            "Arquitectura", "Contador Público", "Ing. Aeronáutica", "Ing. Ambiental", "Ing. Biomédica",
            "Ing. Bioquímica", "Ing. Civil", "Ing. Electromecánica", "Ing. Electrónica", "Ing. en Diseño Industrial",
            "Ing. en Gestión Empresarial", "Ing. en Gestión Empresarial - virtual", "Ing. en Logística", "Ing. en Nanotecnología",
            "Ing. en Sistemas Computacionales", "Ing. en Sistemas Computacionales - virtual", "Ing. en Tecnologías de la Información y Comunicaciones",
            "Ing. Industrial", "Ing. Industrial Semipresencial", "Ing. Industrial Semipresencial - virtual", "Ing. Informática", "Ing. Mecánica",
            "Ing. Química", "Lic. en Administración", "Ing. en Ciberseguridad", "Ing. en Inteligencia Artificial"
        };

        private sealed class CatalogoCarreras
        {
            public readonly string[] Nombres;
            public readonly Dictionary<string, string> PorClave = new();

            public CatalogoCarreras(IEnumerable<string> nombres)
            {
                Nombres = nombres.ToArray();
                foreach (string nombre in Nombres) PorClave[NormalizarCarrera(nombre)] = nombre;
            }
        }

        private static volatile CatalogoCarreras _catalogo = new(CarrerasPredeterminadas);

        public static IReadOnlyList<string> CarrerasFront => _catalogo.Nombres;

        public static void CargarCatalogo(IEnumerable<string> nombresFront)
        {
            var lista = nombresFront.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            if (lista.Count > 0) _catalogo = new CatalogoCarreras(lista);
        }

        private static readonly string[] Dias =
            { "Domingo", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado" };

        private static readonly string[] Meses =
            { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };

        public static bool EsCarreraFront(string? nombre) =>
            nombre != null && _catalogo.Nombres.Contains(nombre, StringComparer.Ordinal);

        public static string Normalizar(string? texto)
        {
            string descompuesto = (texto ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in descompuesto)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            return Regex.Replace(sb.ToString().ToUpperInvariant(), @"\s+", " ").Trim();
        }

        public static string NormalizarCarrera(string? texto)
        {
            string s = Normalizar(texto);
            s = Regex.Replace(s, @"[.,]", ". ");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            s = Regex.Replace(s, @"^ING\.? ", "INGENIERIA ");
            s = Regex.Replace(s, @"^LIC\.? ", "LICENCIATURA ");
            s = s.Replace(".", "");
            s = Regex.Replace(s, @"[()\[\]\-–—/]", " ");
            s = Regex.Replace(s, @"\b(MODALIDAD )?(A DISTANCIA|EN LINEA|NO ESCOLARIZAD[AO]|VIRTUAL)\b", "VIRTUAL");
            s = Regex.Replace(s, @"\b(MODALIDAD )?PRESENCIAL\b", " ");
            if (Regex.IsMatch(s, @"\bVIRTUAL\b"))
                s = Regex.Replace(s, @"\bVIRTUAL\b", " ") + " VIRTUAL";
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        public static string? CarreraCanonica(string? texto) =>
            _catalogo.PorClave.TryGetValue(NormalizarCarrera(texto), out var nombreFront) ? nombreFront : null;

        public static string NombreParaFront(string nombreEnBaseDeDatos) =>
            _catalogo.PorClave.TryGetValue(NormalizarCarrera(nombreEnBaseDeDatos), out var nombreFront)
                ? nombreFront
                : nombreEnBaseDeDatos;

        public static string Turno(DateTime fecha) => fecha.Hour < HoraInicioTarde ? "Mañana" : "Tarde";

        public static string Semestre(DateTime fecha) => $"{fecha.Year}-{(fecha.Month <= 6 ? 1 : 2)}";

        public static string HoraLegible(DateTime fecha)
        {
            int h12 = fecha.Hour % 12 == 0 ? 12 : fecha.Hour % 12;
            return $"{h12}:{fecha.Minute:00} {(fecha.Hour >= 12 ? "PM" : "AM")}";
        }

        public static string NombreEvento(DateTime fecha) =>
            $"{Dias[(int)fecha.DayOfWeek]} {fecha.Day} de {Meses[fecha.Month - 1]}, {HoraLegible(fecha)}";

        public static string Limpio(string? texto) => Regex.Replace(texto ?? "", @"\s+", " ").Trim();
    }
}