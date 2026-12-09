#nullable disable warnings
using System;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class ConfiguracionCorreo
    {
        public string ServidorSmtp { get; set; }
        public int Puerto { get; set; } = 587;
        public string CorreoRemitente { get; set; }
        public string NombreRemitente { get; set; } = "Ceremonias de Graduación ITT";
        public string UsuarioSmtp { get; set; }
        public string ContrasenaSmtp { get; set; }
        public bool UsarSsl { get; set; } = true;
    }

    public class EnvioCorreoQrService
    {
        private readonly ConfiguracionCorreo _configuracion;
        private readonly IRepositorioQr _repositorioQr;

        public EnvioCorreoQrService(ConfiguracionCorreo configuracion, IRepositorioQr repositorioQr)
        {
            _configuracion = configuracion;
            _repositorioQr = repositorioQr;
        }

        public async Task EnviarCodigosQrAsync(
            int idQrGraduado,
            string correoDestinoGraduado,
            string nombreGraduado,
            string identificadorButacaGraduado,
            byte[] imagenQrGraduado,
            int? idQrAcompanantes,
            int cantidadAcompanantes,
            byte[] imagenQrAcompanantes,
            int? idQrPrioritario = null,
            int cantidadPrioritarios = 0,
            byte[] imagenQrPrioritario = null)
        {
            if (string.IsNullOrWhiteSpace(correoDestinoGraduado))
            {
                throw new InvalidOperationException(
                    $"El graduado {nombreGraduado} no tiene correo electrónico registrado en el Excel — no se puede enviar su QR.");
            }

            using var mensaje = new MailMessage
            {
                From = new MailAddress(_configuracion.CorreoRemitente, _configuracion.NombreRemitente),
                Subject = "Tus códigos de acceso — Ceremonia de Graduación ITT",
                Body =
                    $"Hola {nombreGraduado},\n\n" +
                    $"Tu asiento asignado es: {identificadorButacaGraduado}.\n" +
                    (cantidadAcompanantes > 0
                        ? $"Adjuntamos también el código QR para tus {cantidadAcompanantes} acompañante(s) — es de un solo uso grupal.\n\n"
                        : "\n") +
                    (cantidadPrioritarios > 0
                        ? $"También adjuntamos el código QR PRIORITARIO para tus {cantidadPrioritarios} invitado(s) de la tercera edad o con discapacidad: da acceso a la zona de accesibilidad (Fila A).\n\n"
                        : "") +
                    "Los códigos son válidos únicamente el día del evento y de un solo uso. " +
                    "Puedes imprimirlos o mostrarlos desde tu celular al ingresar.\n\n" +
                    "Instituto Tecnológico de Tijuana",
                IsBodyHtml = false
            };
            mensaje.To.Add(correoDestinoGraduado);

            mensaje.Attachments.Add(new Attachment(
                new System.IO.MemoryStream(imagenQrGraduado), "qr_graduado.png", "image/png"));

            if (idQrAcompanantes is not null && imagenQrAcompanantes is not null)
            {
                mensaje.Attachments.Add(new Attachment(
                    new System.IO.MemoryStream(imagenQrAcompanantes), "qr_acompanantes.png", "image/png"));
            }

            if (idQrPrioritario is not null && imagenQrPrioritario is not null)
            {
                mensaje.Attachments.Add(new Attachment(
                    new System.IO.MemoryStream(imagenQrPrioritario), "qr_prioritario.png", "image/png"));
            }

            using var clienteSmtp = new SmtpClient(_configuracion.ServidorSmtp, _configuracion.Puerto)
            {
                Credentials = new NetworkCredential(_configuracion.UsuarioSmtp, _configuracion.ContrasenaSmtp),
                EnableSsl = _configuracion.UsarSsl
            };

            await clienteSmtp.SendMailAsync(mensaje);

            var ahora = DateTime.Now;
            await _repositorioQr.RegistrarEnvioCorreoAsync(idQrGraduado, correoDestinoGraduado, ahora);
            if (idQrAcompanantes is not null)
            {
                await _repositorioQr.RegistrarEnvioCorreoAsync(idQrAcompanantes.Value, correoDestinoGraduado, ahora);
            }
            if (idQrPrioritario is not null)
            {
                await _repositorioQr.RegistrarEnvioCorreoAsync(idQrPrioritario.Value, correoDestinoGraduado, ahora);
            }
        }
    }
}