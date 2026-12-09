using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public interface IAlmacenSecretos
    {
        void Guardar(string nombre, string? valor);
        string? Leer(string nombre);
    }

    public class AlmacenSecretosWindows : IAlmacenSecretos
    {
        private static readonly byte[] Entropia = Encoding.UTF8.GetBytes("ITT-CalaFornix-Correo-v1");
        private readonly string _carpeta = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalaFornixAforo", "secretos");

        private string Ruta(string nombre) => Path.Combine(_carpeta, nombre + ".bin");

        public void Guardar(string nombre, string? valor)
        {
            if (string.IsNullOrEmpty(valor))
            {
                if (File.Exists(Ruta(nombre))) File.Delete(Ruta(nombre));
                return;
            }
            Directory.CreateDirectory(_carpeta);
            byte[] cifrado = ProtectedData.Protect(Encoding.UTF8.GetBytes(valor), Entropia, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(Ruta(nombre), cifrado);
        }

        public string? Leer(string nombre)
        {
            if (!File.Exists(Ruta(nombre))) return null;
            try
            {
                byte[] claro = ProtectedData.Unprotect(File.ReadAllBytes(Ruta(nombre)), Entropia, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(claro);
            }
            catch (CryptographicException)
            {
                return null;   
            }
        }
    }
}