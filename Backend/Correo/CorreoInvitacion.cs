using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public interface IGeneradorQr
    {
        byte[] Png(string texto);
    }

    public class BoletoInvitacion
    {
        public string Tipo { get; set; } = "";
        public string Token { get; set; } = "";
        public int Personas { get; set; } = 1;
    }

    public class DatosInvitacion
    {
        public string NombreCompleto { get; set; } = "";
        public string NombrePila { get; set; } = "";
        public string Carrera { get; set; } = "";
        public string? NumControl { get; set; }
        public string? Asiento { get; set; }
        public string Ceremonia { get; set; } = "";
        public DateTime Fecha { get; set; }
        public int MinutosApertura { get; set; } = 30;
        public string Lugar { get; set; } = "Teatro Cala-Fórnix";
        public List<BoletoInvitacion> Boletos { get; set; } = new();
        public bool EsPrueba { get; set; }
    }

    public class ImagenCorreo
    {
        public string Cid { get; set; } = "";
        public string NombreArchivo { get; set; } = "";
        public string NombreIncrustado => "QR_" + Cid.Split('@')[0] + ".png";
        public byte[] Bytes { get; set; } = Array.Empty<byte>();
    }

    public class MensajeCorreo
    {
        public string Para { get; set; } = "";
        public string Asunto { get; set; } = "";
        public string Html { get; set; } = "";
        public string Texto { get; set; } = "";
        public List<ImagenCorreo> Imagenes { get; set; } = new();
    }

    public static class CorreoInvitacion
    {
        private const string Azul = "#17233d", Dorado = "#b8892d", Fondo = "#eef1f6", Texto = "#1f2a44", Tenue = "#5b6680";

        private static readonly string[] Dias = { "domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado" };
        private static readonly string[] Meses = { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };

        public static string FechaLarga(DateTime f)
        {
            string s = $"{Dias[(int)f.DayOfWeek]} {f.Day} de {Meses[f.Month - 1]} de {f.Year}";
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        public static string Hora(DateTime f)
        {
            int h12 = f.Hour % 12 == 0 ? 12 : f.Hour % 12;
            return $"{h12}:{f.Minute:00} {(f.Hour >= 12 ? "p. m." : "a. m.")}";
        }

        private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");

        private static (string titulo, string color, string detalle, string archivo) DescribirBoleto(BoletoInvitacion b, DatosInvitacion d)
        {
            string personas = b.Personas == 1 ? "1 persona" : $"{b.Personas} personas";
            return b.Tipo switch
            {
                "GRADUADO" => ("BOLETO DEL GRADUADO", Azul,
                    $"Personal e intransferible · 1 persona{(string.IsNullOrEmpty(d.Asiento) ? "" : " · Asiento " + d.Asiento)}. Preséntalo en la entrada de graduados.",
                    "Boleto_Graduado"),
                "ACOMPANANTES" => ($"INVITADOS · {personas.ToUpperInvariant()}", Dorado,
                    $"Pase grupal para tus {personas}. Deben ingresar juntos con este mismo código por la entrada de invitados.",
                    $"Boleto_Invitados_{b.Personas}_personas"),
                _ => ($"ACCESO PRIORITARIO · {personas.ToUpperInvariant()}", "#1f7a4d",
                    $"Para {personas} de la tercera edad o con discapacidad. Ingresan por el acceso prioritario.",
                    "Boleto_Prioritario")
            };
        }

        private static int Orden(string tipo) => tipo switch { "GRADUADO" => 0, "ACOMPANANTES" => 1, _ => 2 };

        public static MensajeCorreo Construir(DatosInvitacion d, IGeneradorQr qr, string para, bool imagenesComoDatos = false)
        {
            var boletos = d.Boletos.Where(b => b.Personas > 0).OrderBy(b => Orden(b.Tipo)).ToList();
            var m = new MensajeCorreo
            {
                Para = para,
                Asunto = (d.EsPrueba ? "[PRUEBA – QR NO VÁLIDOS] " : "") +
                         $"Tus boletos digitales · Ceremonia de Graduación ITT · {FechaLarga(d.Fecha)}"
            };

            string apertura = Hora(d.Fecha.AddMinutes(-d.MinutosApertura));
            string nombreArchivo = new string((d.NombreCompleto ?? "").Normalize(NormalizationForm.FormD)
                .Where(c => char.IsLetterOrDigit(c) && c < 128 || c == ' ').ToArray()).Trim().Replace(' ', '_');
            if (nombreArchivo.Length > 40) nombreArchivo = nombreArchivo.Substring(0, 40);

            var tarjetas = new StringBuilder();
            int i = 0;
            foreach (var b in boletos)
            {
                i++;
                var (titulo, color, detalle, archivo) = DescribirBoleto(b, d);
                byte[] png = qr.Png(b.Token);
                string cid = $"boleto{i}@itt-ceremonias";
                m.Imagenes.Add(new ImagenCorreo { Cid = cid, NombreArchivo = $"{archivo}_{nombreArchivo}.png", Bytes = png });
                string src = imagenesComoDatos ? "data:image/png;base64," + Convert.ToBase64String(png) : "cid:" + cid;

                tarjetas.Append($@"
          <tr><td style=""padding:0 0 14px 0;"">
            <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""border:2px solid {color};border-radius:12px;border-collapse:separate;page-break-inside:avoid;"">
              <tr><td colspan=""2"" style=""background:{color};color:#ffffff;font:bold 13px Arial,Helvetica,sans-serif;letter-spacing:1px;padding:8px 14px;border-radius:9px 9px 0 0;"">{H(titulo)}{(d.EsPrueba ? " · PRUEBA (NO VÁLIDO)" : "")}</td></tr>
              <tr>
                <td class=""bq"" width=""190"" align=""center"" valign=""middle"" style=""padding:12px;"">
                  <img src=""{src}"" width=""170"" height=""170"" alt=""Código QR {H(titulo)}"" style=""display:block;width:170px;height:170px;border:0;"" />
                </td>
                <td class=""bt"" valign=""middle"" style=""padding:12px 14px 12px 4px;font:14px/1.45 Arial,Helvetica,sans-serif;color:{Texto};"">
                  <div style=""font-weight:bold;font-size:16px;margin-bottom:4px;"">{H(b.Tipo == "GRADUADO" ? d.NombreCompleto : "Invitados de " + d.NombreCompleto)}</div>
                  <div style=""color:{Tenue};margin-bottom:6px;"">{H(d.Carrera)}</div>
                  <div>{H(detalle)}</div>
                  <div style=""margin-top:8px;font:11px 'Courier New',monospace;color:{Tenue};"">{H(b.Token)}</div>
                  <div style=""margin-top:6px;font:12px Arial,Helvetica,sans-serif;color:{Tenue};"">¿No ves el código? Ábrelo en el archivo adjunto <strong>{H(archivo + "_" + nombreArchivo)}.png</strong> al final del correo.</div>
                </td>
              </tr>
            </table>
          </td></tr>");
            }

            string fila(string etiqueta, string valor) =>
                $@"<tr><td style=""padding:3px 10px 3px 0;color:{Tenue};white-space:nowrap;vertical-align:top;"">{H(etiqueta)}</td><td style=""padding:3px 0;font-weight:bold;color:{Texto};"">{H(valor)}</td></tr>";

            string aviso = d.EsPrueba
                ? $@"<tr><td style=""background:#fff3cd;border:1px solid #e0b84f;padding:10px 14px;font:bold 13px Arial,Helvetica,sans-serif;color:#6a4b00;border-radius:8px;"">CORREO DE PRUEBA: los códigos QR de este mensaje NO son válidos para entrar. Sirve solo para revisar cómo se ve.</td></tr><tr><td height=""14""></td></tr>"
                : "";

            m.Html = $@"<!DOCTYPE html>
<html lang=""es""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>{H(m.Asunto)}</title>
<style>
  @media print {{ body {{ background:#ffffff !important; }} .marco {{ box-shadow:none !important; }} }}
  @media screen and (max-width:620px) {{
    .contenedor {{ width:100% !important; }}
    .pad {{ padding-left:16px !important; padding-right:16px !important; }}
    .bq, .bt {{ display:block !important; width:100% !important; box-sizing:border-box; text-align:center !important; }}
    .bq {{ padding:14px 0 4px 0 !important; }} .bq img {{ margin:0 auto !important; width:210px !important; height:210px !important; }}
    .bt {{ padding:4px 16px 16px 16px !important; }}
  }}
</style></head>
<body style=""margin:0;padding:0;background:{Fondo};"">
<div style=""display:none;max-height:0;overflow:hidden;color:{Fondo};"">Tus boletos digitales con código QR para la Ceremonia de Graduación del {H(FechaLarga(d.Fecha))}. Consérvalos y no los compartas.</div>
<table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background:{Fondo};""><tr><td align=""center"" style=""padding:20px 10px;"">
  <table role=""presentation"" class=""contenedor marco"" width=""640"" cellpadding=""0"" cellspacing=""0"" style=""width:640px;max-width:640px;background:#ffffff;border-radius:14px;overflow:hidden;box-shadow:0 2px 10px rgba(0,0,0,.08);"">
    <tr><td class=""pad"" style=""background:{Azul};padding:22px 28px;"">
      <div style=""font:12px Arial,Helvetica,sans-serif;letter-spacing:2px;color:#c9d2e6;"">TECNOLÓGICO NACIONAL DE MÉXICO</div>
      <div style=""font:bold 22px Arial,Helvetica,sans-serif;color:#ffffff;margin-top:4px;"">Instituto Tecnológico de Tijuana</div>
      <div style=""font:15px Arial,Helvetica,sans-serif;color:{Dorado};margin-top:6px;"">Ceremonia de Graduación · Boletos digitales</div>
    </td></tr>
    <tr><td style=""height:5px;background:{Dorado};font-size:0;line-height:0;"">&nbsp;</td></tr>
    <tr><td class=""pad"" style=""padding:26px 28px 6px 28px;font:15px/1.6 Arial,Helvetica,sans-serif;color:{Texto};"">
      <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"">{aviso}</table>
      <p style=""margin:0 0 12px 0;font-size:18px;""><strong>¡Felicidades, {H(d.NombrePila)}!</strong></p>
      <p style=""margin:0 0 12px 0;"">El <strong>Instituto Tecnológico de Tijuana</strong> se enorgullece de acompañarte en la culminación de tu carrera de <strong>{H(d.Carrera)}</strong>. Por este medio te hacemos llegar, de manera digital, tus boletos para la Ceremonia de Graduación.</p>
      <p style=""margin:0 0 18px 0;"">Cada boleto tiene un <strong>código QR único</strong> que se escaneará en la entrada. Puedes mostrarlo desde tu celular o imprimir este correo. Los códigos también vienen como <strong>imágenes adjuntas al final del correo</strong>, por si tu aplicación no los muestra aquí; puedes guardarlas en tu galería.</p>
    </td></tr>
    <tr><td class=""pad"" style=""padding:0 28px;"">
      <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background:#f6f8fc;border:1px solid #dde3ee;border-radius:10px;"">
        <tr><td style=""padding:14px 18px;font:14px Arial,Helvetica,sans-serif;"">
          <div style=""font:bold 13px Arial,Helvetica,sans-serif;letter-spacing:1px;color:{Azul};margin-bottom:6px;"">TU CEREMONIA</div>
          <table role=""presentation"" cellpadding=""0"" cellspacing=""0"" style=""font:14px Arial,Helvetica,sans-serif;"">
            {fila("Fecha:", FechaLarga(d.Fecha))}
            {fila("Hora:", Hora(d.Fecha))}
            {fila("Lugar:", d.Lugar)}
            {fila("Carrera:", d.Carrera)}
            {(string.IsNullOrEmpty(d.Asiento) ? "" : fila("Tu asiento:", d.Asiento!))}
            {(string.IsNullOrEmpty(d.NumControl) ? "" : fila("No. de control:", d.NumControl!))}
            {fila("Acceso desde:", apertura + $" ({d.MinutosApertura} minutos antes)")}
          </table>
        </td></tr>
      </table>
    </td></tr>
    <tr><td class=""pad"" style=""padding:22px 28px 4px 28px;"">
      <div style=""font:bold 13px Arial,Helvetica,sans-serif;letter-spacing:1px;color:{Azul};margin-bottom:10px;"">TUS BOLETOS</div>
      <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"">{tarjetas}
      </table>
    </td></tr>
    <tr><td class=""pad"" style=""padding:6px 28px 6px 28px;font:14px/1.6 Arial,Helvetica,sans-serif;color:{Texto};"">
      <div style=""font:bold 13px Arial,Helvetica,sans-serif;letter-spacing:1px;color:{Azul};margin:6px 0 8px 0;"">IMPORTANTE: CUIDA TUS BOLETOS</div>
      <ul style=""margin:0 0 14px 0;padding-left:20px;"">
        <li style=""margin-bottom:6px;""><strong>Conserva este correo y no lo borres.</strong> Es tu comprobante de acceso a la ceremonia.</li>
        <li style=""margin-bottom:6px;""><strong>No compartas ni reenvíes tus códigos QR.</strong> Son únicos y de un solo uso: una vez escaneados no se pueden volver a usar.</li>
        <li style=""margin-bottom:6px;"">Los códigos son válidos <strong>únicamente para tu carrera, fecha y horario asignados</strong>; no sirven para otras ceremonias, días u horarios.</li>
        <li style=""margin-bottom:6px;"">El QR de invitados es <strong>grupal</strong>: tus invitados deben llegar e ingresar juntos.</li>
        <li style=""margin-bottom:6px;"">El acceso se abre <strong>{d.MinutosApertura} minutos antes</strong> del inicio ({H(apertura)}). Presenta el QR con el brillo de la pantalla alto, o impreso.</li>
      </ul>
      <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background:#fbf6ea;border-left:4px solid {Dorado};border-radius:6px;"">
        <tr><td style=""padding:12px 16px;font:14px/1.6 Arial,Helvetica,sans-serif;color:{Texto};"">
          Este es un día para celebrar tu esfuerzo junto a tu familia y compañeros. Te invitamos a <strong>llegar con tiempo de anticipación</strong>, a ser <strong>responsable y respetuoso</strong> con los demás graduados, sus familias y el personal del evento, para que todos disfrutemos una ceremonia ordenada y memorable. <strong>¡Te esperamos!</strong>
        </td></tr>
      </table>
    </td></tr>
    <tr><td class=""pad"" style=""padding:20px 28px 24px 28px;font:12px/1.6 Arial,Helvetica,sans-serif;color:{Tenue};border-top:1px solid #e3e7ef;"">
      Este correo fue enviado por el <strong>Instituto Tecnológico de Tijuana</strong> (Tecnológico Nacional de México) a través del Sistema de Gestión de Asientos del Teatro Cala-Fórnix, únicamente a tu correo institucional.
      Si tienes dudas o algún dato es incorrecto, responde a este correo o acude a la coordinación de tu carrera.
    </td></tr>
  </table>
</td></tr></table>
</body></html>";

            var t = new StringBuilder();
            if (d.EsPrueba) t.AppendLine("*** CORREO DE PRUEBA: LOS CÓDIGOS NO SON VÁLIDOS ***\n");
            t.AppendLine("TECNOLÓGICO NACIONAL DE MÉXICO · INSTITUTO TECNOLÓGICO DE TIJUANA");
            t.AppendLine("Ceremonia de Graduación · Boletos digitales\n");
            t.AppendLine($"¡Felicidades, {d.NombrePila}!\n");
            t.AppendLine($"Te hacemos llegar tus boletos digitales para la Ceremonia de Graduación de {d.Carrera}.");
            t.AppendLine($"Fecha: {FechaLarga(d.Fecha)} · Hora: {Hora(d.Fecha)} · Lugar: {d.Lugar}");
            if (!string.IsNullOrEmpty(d.Asiento)) t.AppendLine($"Tu asiento: {d.Asiento}");
            t.AppendLine($"Acceso desde: {apertura} ({d.MinutosApertura} minutos antes)\n");
            t.AppendLine("Tus boletos (los códigos QR van adjuntos como imágenes):");
            foreach (var b in boletos) t.AppendLine($" - {DescribirBoleto(b, d).titulo}: {b.Token}");
            t.AppendLine("\nIMPORTANTE: conserva este correo y no lo borres; no compartas tus QR (son únicos y de un solo uso);");
            t.AppendLine("solo son válidos para tu carrera, fecha y horario. El QR de invitados es grupal: deben ingresar juntos.");
            t.AppendLine("Llega con tiempo, sé responsable y respetuoso. ¡Te esperamos!\n");
            t.AppendLine("Instituto Tecnológico de Tijuana · Sistema de Gestión de Asientos del Teatro Cala-Fórnix");
            m.Texto = t.ToString();
            return m;
        }
    }
}