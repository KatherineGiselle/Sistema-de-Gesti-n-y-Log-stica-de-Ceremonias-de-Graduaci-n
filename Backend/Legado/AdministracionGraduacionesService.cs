#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TeatroCalaFornix.Aforo.Logistico; 

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    
    public class RenglonExcelGraduado
    {
        public string Matricula { get; set; }
        public string NombreCompleto { get; set; }
        public string NombreCarrera { get; set; }
        public string TipoPersonaTexto { get; set; } 
        public string CorreoElectronico { get; set; }      
        public int AcompanantesPrioritarios { get; set; }  
    }

    public class ResultadoRegistroEvento
    {
        public int IdEvento { get; set; }
        public string NombreEvento { get; set; }
        public List<string> CarrerasAsociadas { get; set; } = new();
        public List<string> CarrerasNoReconocidas { get; set; } = new();
    }

    public class ResultadoCargaGraduados
    {
        public int IdCarga { get; set; }
        public int TotalRegistrosValidos { get; set; }
        public List<string> RenglonesRechazados { get; set; } = new();
    }

    public class AdministracionGraduacionesService
    {
        private readonly IRepositorioAforo _repositorioAforo;
        private readonly IRepositorioCatalogos _repositorioCatalogos;

        public AdministracionGraduacionesService(
            IRepositorioAforo repositorioAforo,
            IRepositorioCatalogos repositorioCatalogos)
        {
            _repositorioAforo = repositorioAforo;
            _repositorioCatalogos = repositorioCatalogos;
        }

        public async Task<ResultadoRegistroEvento> RegistrarEventoAsync(
            string nombreEvento,
            DateTime fechaCeremonia,
            IEnumerable<string> nombresCarrerasParticipantes,
            decimal multiplicadorAcompanantes = 2.0m)
        {
            int idEvento = await _repositorioAforo.RegistrarEventoAsync(nombreEvento, fechaCeremonia, multiplicadorAcompanantes);

            var carrerasRegistradas = new List<string>();
            var carrerasNoReconocidas = new List<string>();

            foreach (var nombreCarrera in nombresCarrerasParticipantes.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                int? idCarrera = await _repositorioCatalogos.ObtenerIdCarreraPorNombreAsync(nombreCarrera);
                if (idCarrera is null)
                {
                    carrerasNoReconocidas.Add(nombreCarrera);
                    continue;
                }

                await _repositorioCatalogos.AsociarCarreraAEventoAsync(idEvento, idCarrera.Value);
                carrerasRegistradas.Add(nombreCarrera);
            }

            return new ResultadoRegistroEvento
            {
                IdEvento = idEvento,
                NombreEvento = nombreEvento,
                CarrerasAsociadas = carrerasRegistradas,
                CarrerasNoReconocidas = carrerasNoReconocidas
            };
        }

        public async Task<ResultadoCargaGraduados> ProcesarCargaGraduadosAsync(
            int idEvento,
            string nombreArchivoOrigen,
            List<RenglonExcelGraduado> renglonesExcel)
        {
            var registrosValidos = new List<RegistroImportacion>();
            var rechazados = new List<string>();

            foreach (var renglon in renglonesExcel)
            {
                if (string.IsNullOrWhiteSpace(renglon.NombreCompleto))
                {
                    rechazados.Add($"Renglón sin nombre completo (matrícula: {renglon.Matricula ?? "N/D"})");
                    continue;
                }

                if (!Enum.TryParse<TipoOcupante>(renglon.TipoPersonaTexto, ignoreCase: true, out var tipoPersona))
                {
                    rechazados.Add($"Tipo de persona inválido '{renglon.TipoPersonaTexto}' para {renglon.NombreCompleto}");
                    continue;
                }

                int? idCarrera = null;
                if (tipoPersona == TipoOcupante.Graduado)
                {
                    if (string.IsNullOrWhiteSpace(renglon.NombreCarrera))
                    {
                        rechazados.Add($"Graduado sin carrera: {renglon.NombreCompleto}");
                        continue;
                    }

                    idCarrera = await _repositorioCatalogos.ObtenerIdCarreraPorNombreAsync(renglon.NombreCarrera);
                    if (idCarrera is null)
                    {
                        rechazados.Add(
                            $"Carrera no reconocida en el catálogo oficial ('{renglon.NombreCarrera}') " +
                            $"para {renglon.NombreCompleto} — revisa el nombre exacto en el Excel");
                        continue;
                    }
                }

                registrosValidos.Add(new RegistroImportacion
                {
                    MatriculaInstitucional = renglon.Matricula,
                    NombreCompleto = renglon.NombreCompleto.Trim(),
                    TipoPersona = tipoPersona,
                    ProgramaEducativo = renglon.NombreCarrera,
                    IdCarrera = idCarrera,
                    CorreoElectronico = string.IsNullOrWhiteSpace(renglon.CorreoElectronico) ? null : renglon.CorreoElectronico.Trim(),
                    AcompanantesPrioritarios = renglon.AcompanantesPrioritarios < 0 ? 0 : renglon.AcompanantesPrioritarios
                });
            }

            int idCarga = await _repositorioAforo.RegistrarCargaExcelAsync(idEvento, nombreArchivoOrigen, registrosValidos);

            return new ResultadoCargaGraduados
            {
                IdCarga = idCarga,
                TotalRegistrosValidos = registrosValidos.Count,
                RenglonesRechazados = rechazados
            };
        }
    }
}