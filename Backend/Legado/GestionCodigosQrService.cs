#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using QRCoder;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public enum ResultadoEscaneoQr
    {
        TokenNoEncontrado,
        ValidoPruebaAntesDelEvento,   
        AccesoConcedido,               
        YaFueUtilizado,                 
        FueraDeHorarioDeSuCarrera      
    }

    public class ReporteEscaneoQr
    {
        public ResultadoEscaneoQr Resultado { get; set; }
        public string MensajeParaPersonal { get; set; }
        public string NombreCarrera { get; set; }
        public List<string> ButacasCubiertas { get; set; } = new();
        public string TipoQr { get; set; }                      
        public bool EsPrioritario => TipoQr == "PRIORITARIO";    
    }

    public class CodigosQrGraduado
    {
        public string TokenQrGraduado { get; set; }
        public byte[] ImagenQrGraduado { get; set; }
        public string TokenQrAcompanantes { get; set; }
        public byte[] ImagenQrAcompanantes { get; set; }
        public int CantidadAcompanantes { get; set; }
        public string TokenQrPrioritario { get; set; }           
        public byte[] ImagenQrPrioritario { get; set; }
        public int CantidadPrioritarios { get; set; }
    }

    public class GestionCodigosQrService
    {
        private readonly IRepositorioQr _repositorioQr;

        public GestionCodigosQrService(IRepositorioQr repositorioQr)
        {
            _repositorioQr = repositorioQr;
        }

        public static string GenerarTokenSeguro()
        {
            byte[] bytesAleatorios = RandomNumberGenerator.GetBytes(32);
            return Convert.ToBase64String(bytesAleatorios)
                .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        public static byte[] GenerarImagenPng(string contenido)
        {
            using var generador = new QRCodeGenerator();
            using var datosQr = generador.CreateQrCode(contenido, QRCodeGenerator.ECCLevel.Q);
            using var qrPng = new PngByteQRCode(datosQr);
            return qrPng.GetGraphic(20); 
        }

        public async Task<CodigosQrGraduado> GenerarCodigosQrParaGraduadoAsync(
            int idEvento,
            int idRegistroImportacionGraduado,
            int idCarrera,
            int idButacaGraduado,
            List<int> idsButacasAcompanantes,
            List<int> idsButacasPrioritarias = null)
        {
            idsButacasPrioritarias ??= new List<int>();

            string tokenGraduado = GenerarTokenSeguro();
            await _repositorioQr.CrearCodigoQrAsync(
                idEvento, idRegistroImportacionGraduado, idCarrera,
                "GRADUADO", tokenGraduado, new List<int> { idButacaGraduado });

            string tokenAcompanantes = GenerarTokenSeguro();
            if (idsButacasAcompanantes.Count > 0)
            {
                await _repositorioQr.CrearCodigoQrAsync(
                    idEvento, idRegistroImportacionGraduado, idCarrera,
                    "ACOMPANANTES", tokenAcompanantes, idsButacasAcompanantes);
            }

            string tokenPrioritario = GenerarTokenSeguro();
            if (idsButacasPrioritarias.Count > 0)
            {
                await _repositorioQr.CrearCodigoQrAsync(
                    idEvento, idRegistroImportacionGraduado, idCarrera,
                    "PRIORITARIO", tokenPrioritario, idsButacasPrioritarias);
            }

            return new CodigosQrGraduado
            {
                TokenQrGraduado = tokenGraduado,
                ImagenQrGraduado = GenerarImagenPng(tokenGraduado),
                TokenQrAcompanantes = idsButacasAcompanantes.Count > 0 ? tokenAcompanantes : null,
                ImagenQrAcompanantes = idsButacasAcompanantes.Count > 0 ? GenerarImagenPng(tokenAcompanantes) : null,
                CantidadAcompanantes = idsButacasAcompanantes.Count,
                TokenQrPrioritario = idsButacasPrioritarias.Count > 0 ? tokenPrioritario : null,
                ImagenQrPrioritario = idsButacasPrioritarias.Count > 0 ? GenerarImagenPng(tokenPrioritario) : null,
                CantidadPrioritarios = idsButacasPrioritarias.Count
            };
        }

        public async Task<ReporteEscaneoQr> ValidarEscaneoAsync(string tokenQr, DateTime momentoEscaneo)
        {
            var info = await _repositorioQr.ObtenerQrPorTokenAsync(tokenQr);
            if (info is null)
            {
                return new ReporteEscaneoQr
                {
                    Resultado = ResultadoEscaneoQr.TokenNoEncontrado,
                    MensajeParaPersonal = "Este código QR no está registrado en el sistema."
                };
            }

            bool esDiaDelEvento = momentoEscaneo.Date == info.FechaCeremonia.Date;

            if (!esDiaDelEvento && momentoEscaneo.Date < info.FechaCeremonia.Date)
            {
                return new ReporteEscaneoQr
                {
                    Resultado = ResultadoEscaneoQr.ValidoPruebaAntesDelEvento,
                    MensajeParaPersonal = "QR válido (escaneo de prueba, aún no es el día del evento).",
                    NombreCarrera = info.NombreCarrera,
                    ButacasCubiertas = info.IdentificadoresButacas,
                    TipoQr = info.TipoQr
                };
            }

            if (info.Validado)
            {
                return new ReporteEscaneoQr
                {
                    Resultado = ResultadoEscaneoQr.YaFueUtilizado,
                    MensajeParaPersonal = $"Este QR ya fue utilizado el {info.FechaValidacion:HH:mm}.",
                    NombreCarrera = info.NombreCarrera,
                    ButacasCubiertas = info.IdentificadoresButacas,
                    TipoQr = info.TipoQr
                };
            }

            bool dentroDeHorario =
                info.HorarioInicio is null || info.HorarioFin is null || // si no se configuró horario, no se restringe
                (momentoEscaneo.TimeOfDay >= info.HorarioInicio && momentoEscaneo.TimeOfDay <= info.HorarioFin);

            if (!dentroDeHorario)
            {
                return new ReporteEscaneoQr
                {
                    Resultado = ResultadoEscaneoQr.FueraDeHorarioDeSuCarrera,
                    MensajeParaPersonal =
                        $"Fuera del horario de {info.NombreCarrera} " +
                        $"({info.HorarioInicio:hh\\:mm} - {info.HorarioFin:hh\\:mm}).",
                    NombreCarrera = info.NombreCarrera,
                    ButacasCubiertas = info.IdentificadoresButacas,
                    TipoQr = info.TipoQr
                };
            }

            await _repositorioQr.MarcarQrValidadoAsync(info.IdQr, momentoEscaneo);

            return new ReporteEscaneoQr
            {
                Resultado = ResultadoEscaneoQr.AccesoConcedido,
                MensajeParaPersonal = info.TipoQr == "PRIORITARIO"
                    ? "ACCESO PRIORITARIO concedido — dirigir a la zona de accesibilidad (Fila A)."
                    : "Acceso concedido.",
                NombreCarrera = info.NombreCarrera,
                ButacasCubiertas = info.IdentificadoresButacas,
                TipoQr = info.TipoQr
            };
        }
    }
}