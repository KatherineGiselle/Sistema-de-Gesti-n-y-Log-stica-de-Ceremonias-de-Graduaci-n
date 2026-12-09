using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class InfoAsiento
    {
        public string Clave { get; init; } = "";
        public string Fila { get; init; } = "";
        public int Numero { get; init; }
        public string Bloque { get; init; } = "";
        public string Categoria { get; init; } = "general";
    }

    public static class PlanoTeatro
    {
        public static readonly string[] Filas =
            { "O", "Ñ", "N", "M", "L", "K", "J", "I", "H", "G", "F", "E", "D", "C", "B", "A" };

        private static readonly string[] NombresBloques = { "izquierda", "centro", "derecha" };

        private static readonly Dictionary<string, int[]> Tabla = new()
        {
            ["O"] = new[] { 1, 14, 15, 28, 29, 42 }, ["Ñ"] = new[] { 1, 13, 14, 27, 28, 40 },
            ["N"] = new[] { 1, 12, 13, 25, 26, 37 }, ["M"] = new[] { 1, 13, 14, 27, 28, 40 },
            ["L"] = new[] { 1, 12, 13, 25, 26, 37 }, ["K"] = new[] { 1, 12, 13, 24, 25, 36 },
            ["J"] = new[] { 1, 12, 13, 24, 25, 35 }, ["I"] = new[] { 1, 11, 12, 23, 24, 34 },
            ["H"] = new[] { 1, 11, 12, 22, 23, 32 }, ["G"] = new[] { 1, 10, 11, 22, 23, 33 },
            ["F"] = new[] { 1, 10, 11, 21, 22, 31 }, ["E"] = new[] { 1, 10, 11, 20, 21, 30 },
            ["D"] = new[] { 1, 10, 11, 20, 21, 29 }, ["C"] = new[] { 1, 9, 10, 19, 20, 28 },
            ["B"] = new[] { 1, 8, 9, 17, 18, 25 },   ["A"] = new[] { 1, 8, 9, 18, 19, 26 },
        };

        public static readonly Dictionary<string, string> NombresCategorias = new()
        {
            ["general"] = "General",
            ["tercera_edad"] = "3ra edad",
            ["padrinos_coordinadores"] = "Padrinos y coordinadores",
            ["transmision"] = "Transmisión en vivo",
        };

        private static readonly Dictionary<string, InfoAsiento> Indice = new();
        
        private static readonly Dictionary<string, Dictionary<string, List<InfoAsiento>>> Bloques = new();

        static PlanoTeatro()
        {
            foreach (string bloque in NombresBloques)
                Bloques[bloque] = new Dictionary<string, List<InfoAsiento>>();

            foreach (string fila in Filas)
            {
                int[] t = Tabla[fila];
                for (int b = 0; b < NombresBloques.Length; b++)
                {
                    var asientos = new List<InfoAsiento>();
                    for (int n = t[b * 2]; n <= t[b * 2 + 1]; n++)
                    {
                        var info = new InfoAsiento
                        {
                            Clave = fila + n,
                            Fila = fila,
                            Numero = n,
                            Bloque = NombresBloques[b],
                            Categoria = CategoriaDe(fila, n)
                        };
                        asientos.Add(info);
                        Indice[info.Clave] = info;
                    }
                    Bloques[NombresBloques[b]][fila] = asientos;
                }
            }
        }

        public static int CapacidadTotal => Indice.Count; 

        public static InfoAsiento? Info(string clave) => Indice.TryGetValue(clave, out var i) ? i : null;

        public static string CategoriaDe(string fila, int num)
        {
            if (fila == "A" && num >= 1 && num <= 18) return "tercera_edad";
            if ((fila == "A" && num >= 19 && num <= 26) || (fila == "B" && num >= 18 && num <= 25)) return "padrinos_coordinadores";
            if ((fila == "H" && num == 12) || (fila == "G" && (num == 11 || num == 12))) return "transmision";
            return "general";
        }
        public static List<string> SecuenciaGraduados()
        {
            var secuencia = new List<string>();

            void Agregar(string bloque, string fila)
            {
                foreach (var asiento in Bloques[bloque][fila])
                    if (asiento.Categoria == "general") secuencia.Add(asiento.Clave);
            }

            foreach (string bloque in new[] { "izquierda", "centro", "derecha" })
                foreach (string fila in new[] { "B", "C", "D", "E", "F" })
                    Agregar(bloque, fila);

            foreach (string fila in new[] { "G", "H", "I", "J", "K", "L", "M", "N", "Ñ", "O" })
                foreach (string bloque in new[] { "derecha", "centro", "izquierda" })
                    Agregar(bloque, fila);

            return secuencia;
        }

        public static string? ClaveDesdeIdentificador(string? identificador)
        {
            if (string.IsNullOrWhiteSpace(identificador)) return null;
            Match m = Regex.Match(identificador.Trim().ToUpperInvariant(), @"^([A-ZÑ])-?0*(\d+)$");
            return m.Success ? m.Groups[1].Value + m.Groups[2].Value : null;
        }
    }
}