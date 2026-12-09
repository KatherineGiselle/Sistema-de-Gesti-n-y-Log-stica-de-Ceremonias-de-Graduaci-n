#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Data;
using ExcelDataReader;

namespace TeatroCalaFornix.Aforo.Logistico
{
    public enum ZonaFuncional
    {
        AccesibilidadPrioritaria,
        CoordinacionPadrinos,
        TransmisionTecnica,
        General
    }

    public enum EstadoOcupacion
    {
        Libre,
        Ocupada,
        Bloqueada,
        MalEstado      
    }

    public enum TipoOcupante
    {
        Graduado,
        AcompananteFamiliar,
        Coordinador,
        PadrinoMadrina,
        AccesibilidadPrioritaria,
        EquipoTecnico
    }

    public class ButacaTeatro
    {
        public int IdButaca { get; set; }
        public char Fila { get; set; }
        public int NumeroAsiento { get; set; }
        public string IdentificadorButaca => $"{Fila}-{NumeroAsiento:D2}";
        public ZonaFuncional ZonaFuncional { get; set; }
        public EstadoOcupacion EstadoOcupacion { get; set; }
        public string? MotivoMalEstado { get; set; }
    }

    public class RegistroImportacion
    {
        public string MatriculaInstitucional { get; set; }
        public string NombreCompleto { get; set; }
        public TipoOcupante TipoPersona { get; set; }
        public string ProgramaEducativo { get; set; }
        public int? IdCarrera { get; set; }
        public string? CorreoElectronico { get; set; }      
        public int AcompanantesPrioritarios { get; set; }   
    }

    public class AsignacionAforo
    {
        public int IdButaca { get; set; }
        public string IdentificadorButaca { get; set; }
        public TipoOcupante TipoOcupante { get; set; }
        public string NombreCompletoOcupante { get; set; }
        public string MatriculaInstitucional { get; set; }
        public string MatriculaGraduadoAsociado { get; set; }  
    }

    public class ResultadoAsignacion
    {
        public int CapacidadTotalRecinto { get; set; }
        public int TotalButacasOcupadas { get; set; }
        public int TotalButacasBloqueadas { get; set; }
        public int TotalButacasMalEstado { get; set; }
        public int TotalButacasLibres { get; set; }
        public int TotalGraduadosAsignados { get; set; }
        public int TotalAcompanantesAsignados { get; set; }
        public int TotalPrioritariosAsignados { get; set; }
        public List<AsignacionAforo> Asignaciones { get; set; } = new();
        public List<string> Advertencias { get; set; } = new();
    }

    public class AsignacionButacasService
    {
        private const int FilaAccesibilidadInicio = 1;
        private const int FilaAccesibilidadFin = 18;
        private const decimal MultiplicadorAcompanantesPorDefecto = 2.0m;

        public void AplicarBloqueosFijos(List<ButacaTeatro> catalogoButacas)
        {
            foreach (var butaca in catalogoButacas)
            {
                bool enMalEstado = butaca.EstadoOcupacion == EstadoOcupacion.MalEstado;

                bool esAccesibilidad = butaca.Fila == 'A'
                    && butaca.NumeroAsiento >= FilaAccesibilidadInicio
                    && butaca.NumeroAsiento <= FilaAccesibilidadFin;

                bool esCoordinacionPadrinos =
                    (butaca.Fila == 'A' && butaca.NumeroAsiento is >= 19 and <= 26) ||
                    (butaca.Fila == 'B' && butaca.NumeroAsiento is >= 18 and <= 25);

                bool esTransmisionTecnica =
                    (butaca.Fila == 'G' && (butaca.NumeroAsiento == 11 || butaca.NumeroAsiento == 12)) ||
                    (butaca.Fila == 'H' && butaca.NumeroAsiento == 12);

                if (esAccesibilidad)
                {
                    butaca.ZonaFuncional = ZonaFuncional.AccesibilidadPrioritaria;
                    butaca.EstadoOcupacion = EstadoOcupacion.Bloqueada;
                }
                else if (esCoordinacionPadrinos)
                {
                    butaca.ZonaFuncional = ZonaFuncional.CoordinacionPadrinos;
                    butaca.EstadoOcupacion = EstadoOcupacion.Bloqueada;
                }
                else if (esTransmisionTecnica)
                {
                    butaca.ZonaFuncional = ZonaFuncional.TransmisionTecnica;
                    butaca.EstadoOcupacion = EstadoOcupacion.Bloqueada;
                }
                else
                {
                    butaca.ZonaFuncional = ZonaFuncional.General;
                    butaca.EstadoOcupacion = EstadoOcupacion.Libre;
                }

                if (enMalEstado)
                {
                    butaca.EstadoOcupacion = EstadoOcupacion.MalEstado;
                }
            }
        }

        public List<AsignacionAforo> AsignarGraduados(
            List<ButacaTeatro> catalogoButacas,
            List<RegistroImportacion> graduadosImportados)
        {
            var asignaciones = new List<AsignacionAforo>();

            var butacasDisponiblesOrdenadas = catalogoButacas
                .Where(b => b.Fila >= 'B')
                .Where(b => b.EstadoOcupacion == EstadoOcupacion.Libre)
                .OrderBy(b => b.Fila)
                .ThenBy(b => b.NumeroAsiento)
                .ToList();

            int totalAAsignar = Math.Min(graduadosImportados.Count, butacasDisponiblesOrdenadas.Count);

            for (int i = 0; i < totalAAsignar; i++)
            {
                var butaca = butacasDisponiblesOrdenadas[i];
                var graduado = graduadosImportados[i];

                butaca.EstadoOcupacion = EstadoOcupacion.Ocupada;

                asignaciones.Add(new AsignacionAforo
                {
                    IdButaca = butaca.IdButaca,
                    IdentificadorButaca = butaca.IdentificadorButaca,
                    TipoOcupante = TipoOcupante.Graduado,
                    NombreCompletoOcupante = graduado.NombreCompleto,
                    MatriculaInstitucional = graduado.MatriculaInstitucional
                });
            }

            return asignaciones;
        }

        public List<AsignacionAforo> AsignarAcompanantesFamiliares(
            List<ButacaTeatro> catalogoButacas,
            int totalGraduadosImportados,
            decimal multiplicadorAcompanantes = MultiplicadorAcompanantesPorDefecto)
        {
            var asignaciones = new List<AsignacionAforo>();

            int totalAcompanantesRequeridos =
                (int)Math.Ceiling(totalGraduadosImportados * multiplicadorAcompanantes);

            var butacasDisponiblesOrdenadas = catalogoButacas
                .Where(b => b.Fila >= 'B')
                .Where(b => b.EstadoOcupacion == EstadoOcupacion.Libre)
                .OrderBy(b => b.Fila)
                .ThenBy(b => b.NumeroAsiento)
                .ToList();

            int totalAAsignar = Math.Min(totalAcompanantesRequeridos, butacasDisponiblesOrdenadas.Count);

            for (int i = 0; i < totalAAsignar; i++)
            {
                var butaca = butacasDisponiblesOrdenadas[i];
                butaca.EstadoOcupacion = EstadoOcupacion.Ocupada;

                asignaciones.Add(new AsignacionAforo
                {
                    IdButaca = butaca.IdButaca,
                    IdentificadorButaca = butaca.IdentificadorButaca,
                    TipoOcupante = TipoOcupante.AcompananteFamiliar,
                    NombreCompletoOcupante = null,
                    MatriculaInstitucional = null
                });
            }

            return asignaciones;
        }
        public List<AsignacionAforo> AsignarAcompanantesPorGraduado(
            List<ButacaTeatro> catalogoButacas,
            List<RegistroImportacion> graduadosImportados,
            int acompanantesPorGraduado = 2)
        {
            var asignaciones = new List<AsignacionAforo>();

            var butacasDisponiblesOrdenadas = catalogoButacas
                .Where(b => b.Fila >= 'B')
                .Where(b => b.EstadoOcupacion == EstadoOcupacion.Libre)
                .OrderBy(b => b.Fila)
                .ThenBy(b => b.NumeroAsiento)
                .ToList();

            int indiceButaca = 0;
            foreach (var graduado in graduadosImportados)
            {
                for (int i = 0; i < acompanantesPorGraduado && indiceButaca < butacasDisponiblesOrdenadas.Count; i++, indiceButaca++)
                {
                    var butaca = butacasDisponiblesOrdenadas[indiceButaca];
                    butaca.EstadoOcupacion = EstadoOcupacion.Ocupada;

                    asignaciones.Add(new AsignacionAforo
                    {
                        IdButaca = butaca.IdButaca,
                        IdentificadorButaca = butaca.IdentificadorButaca,
                        TipoOcupante = TipoOcupante.AcompananteFamiliar,
                        NombreCompletoOcupante = null,
                        MatriculaInstitucional = null,
                        MatriculaGraduadoAsociado = graduado.MatriculaInstitucional
                    });
                }
            }

            return asignaciones;
        }

        public List<AsignacionAforo> AsignarAcompanantesPrioritarios(
            List<ButacaTeatro> catalogoButacas,
            List<RegistroImportacion> graduadosImportados)
        {
            var asignaciones = new List<AsignacionAforo>();

            var butacasPrioritariasDisponibles = catalogoButacas
                .Where(b => b.ZonaFuncional == ZonaFuncional.AccesibilidadPrioritaria)
                .Where(b => b.EstadoOcupacion == EstadoOcupacion.Bloqueada)   
                .OrderBy(b => b.Fila)
                .ThenBy(b => b.NumeroAsiento)
                .ToList();

            int indiceButaca = 0;
            foreach (var graduado in graduadosImportados)
            {
                for (int i = 0; i < graduado.AcompanantesPrioritarios && indiceButaca < butacasPrioritariasDisponibles.Count; i++, indiceButaca++)
                {
                    var butaca = butacasPrioritariasDisponibles[indiceButaca];
                    butaca.EstadoOcupacion = EstadoOcupacion.Ocupada;

                    asignaciones.Add(new AsignacionAforo
                    {
                        IdButaca = butaca.IdButaca,
                        IdentificadorButaca = butaca.IdentificadorButaca,
                        TipoOcupante = TipoOcupante.AccesibilidadPrioritaria,
                        NombreCompletoOcupante = null,
                        MatriculaInstitucional = null,
                        MatriculaGraduadoAsociado = graduado.MatriculaInstitucional
                    });
                }
            }

            return asignaciones;
        }

        public ResultadoAsignacion ProcesarCargaYAsignarButacas(
            List<ButacaTeatro> catalogoButacas,
            List<RegistroImportacion> registrosImportados,
            decimal multiplicadorAcompanantes = MultiplicadorAcompanantesPorDefecto)
        {
            var resultado = new ResultadoAsignacion
            {
                CapacidadTotalRecinto = catalogoButacas.Count
            };

            AplicarBloqueosFijos(catalogoButacas);

            var graduados = registrosImportados
                .Where(r => r.TipoPersona == TipoOcupante.Graduado)
                .ToList();

            var asignacionesGraduados = AsignarGraduados(catalogoButacas, graduados);
            resultado.Asignaciones.AddRange(asignacionesGraduados);
            resultado.TotalGraduadosAsignados = asignacionesGraduados.Count;

            if (asignacionesGraduados.Count < graduados.Count)
            {
                resultado.Advertencias.Add(
                    $"Solo se asignaron {asignacionesGraduados.Count} de {graduados.Count} graduados: " +
                    "no hay butacas suficientes en la zona general.");
            }

            var asignacionesPrioritarias = AsignarAcompanantesPrioritarios(catalogoButacas, graduados);
            resultado.Asignaciones.AddRange(asignacionesPrioritarias);
            resultado.TotalPrioritariosAsignados = asignacionesPrioritarias.Count;

            int prioritariosSolicitados = graduados.Sum(g => g.AcompanantesPrioritarios);
            if (asignacionesPrioritarias.Count < prioritariosSolicitados)
            {
                resultado.Advertencias.Add(
                    $"Solo se asignaron {asignacionesPrioritarias.Count} de {prioritariosSolicitados} lugares " +
                    "prioritarios solicitados (3ra edad / discapacidad): la zona de accesibilidad no tiene más butacas disponibles.");
            }

            var asignacionesAcompanantes = AsignarAcompanantesFamiliares(
                catalogoButacas, graduados.Count, multiplicadorAcompanantes);
            resultado.Asignaciones.AddRange(asignacionesAcompanantes);
            resultado.TotalAcompanantesAsignados = asignacionesAcompanantes.Count;

            int acompanantesRequeridos = (int)Math.Ceiling(graduados.Count * multiplicadorAcompanantes);
            if (asignacionesAcompanantes.Count < acompanantesRequeridos)
            {
                resultado.Advertencias.Add(
                    $"Solo se asignaron {asignacionesAcompanantes.Count} de {acompanantesRequeridos} " +
                    "acompañantes familiares calculados: aforo restante insuficiente.");
            }

            resultado.TotalButacasBloqueadas = catalogoButacas.Count(b => b.EstadoOcupacion == EstadoOcupacion.Bloqueada);
            resultado.TotalButacasOcupadas = catalogoButacas.Count(b => b.EstadoOcupacion == EstadoOcupacion.Ocupada);
            resultado.TotalButacasMalEstado = catalogoButacas.Count(b => b.EstadoOcupacion == EstadoOcupacion.MalEstado);
            resultado.TotalButacasLibres = catalogoButacas.Count(b => b.EstadoOcupacion == EstadoOcupacion.Libre);

            return resultado;
        }
    }

    public static class LectorCargaExcel
    {
        public static List<RegistroImportacion> LeerArchivo(string rutaArchivo)
        {
            var registros = new List<RegistroImportacion>();
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

            using var flujo = File.Open(rutaArchivo, FileMode.Open, FileAccess.Read);
            using var lector = ExcelReaderFactory.CreateReader(flujo);
            var conjuntoDatos = lector.AsDataSet(new ExcelDataSetConfiguration
            {
                ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = true }
            });

            var tabla = conjuntoDatos.Tables[0];

            foreach (DataRow fila in tabla.Rows)
            {
                string? correo = tabla.Columns.Contains("Correo")
                    ? fila["Correo"]?.ToString()
                    : null;

                int prioritarios = 0;
                if (tabla.Columns.Contains("AcompanantesPrioritarios"))
                {
                    int.TryParse(fila["AcompanantesPrioritarios"]?.ToString(), out prioritarios);
                }

                registros.Add(new RegistroImportacion
                {
                    MatriculaInstitucional = fila["Matricula"]?.ToString(),
                    NombreCompleto = fila["NombreCompleto"]?.ToString(),
                    TipoPersona = Enum.Parse<TipoOcupante>(fila["TipoPersona"].ToString(), ignoreCase: true),
                    ProgramaEducativo = fila["Programa"]?.ToString(),
                    CorreoElectronico = string.IsNullOrWhiteSpace(correo) ? null : correo.Trim(),
                    AcompanantesPrioritarios = prioritarios < 0 ? 0 : prioritarios
                });
            }
            return registros;
        }
    }

    public static class ProgramaDemostracion
    {
        public static void Ejecutar()
        {
            var catalogo = GenerarCatalogoDemostracion();

            var registrosImportados = new List<RegistroImportacion>
            {
                new() { MatriculaInstitucional = "T20123456", NombreCompleto = "Alumno Uno", TipoPersona = TipoOcupante.Graduado },
                new() { MatriculaInstitucional = "T20123457", NombreCompleto = "Alumno Dos", TipoPersona = TipoOcupante.Graduado },
            };

            var servicio = new AsignacionButacasService();
            var resultado = servicio.ProcesarCargaYAsignarButacas(catalogo, registrosImportados, multiplicadorAcompanantes: 2.0m);

            Console.WriteLine($"Ocupadas: {resultado.TotalButacasOcupadas}");
            Console.WriteLine($"Bloqueadas: {resultado.TotalButacasBloqueadas}");
            Console.WriteLine($"En mal estado: {resultado.TotalButacasMalEstado}");
            Console.WriteLine($"Libres: {resultado.TotalButacasLibres}");
        }

        private static List<ButacaTeatro> GenerarCatalogoDemostracion()
        {
            var definicionFilas = new (char Fila, int Inicio, int Fin)[]
            {
                ('A', 1, 26), ('B', 1, 25), ('C', 1, 28), ('D', 1, 29),
                ('E', 1, 30), ('F', 1, 31), ('G', 1, 33), ('H', 1, 32),
                ('I', 1, 34), ('J', 1, 35), ('K', 1, 36), ('L', 1, 37),
                ('M', 1, 40), ('N', 1, 37), ('Ñ', 1, 40), ('O', 1, 42)
            };

            var catalogo = new List<ButacaTeatro>();
            int id = 1;
            foreach (var (fila, inicio, fin) in definicionFilas)
                for (int numero = inicio; numero <= fin; numero++)
                    catalogo.Add(new ButacaTeatro { IdButaca = id++, Fila = fila, NumeroAsiento = numero });

            return catalogo;
        }
    }
}