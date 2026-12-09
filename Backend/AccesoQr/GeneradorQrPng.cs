using QRCoder;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class GeneradorQrPng : IGeneradorQr
    {
        public byte[] Png(string texto)
        {
            using var generador = new QRCodeGenerator();
            using var datos = generador.CreateQrCode(texto, QRCodeGenerator.ECCLevel.Q);   
            using var png = new PngByteQRCode(datos);
            return png.GetGraphic(10);                                                    
        }
    }
}