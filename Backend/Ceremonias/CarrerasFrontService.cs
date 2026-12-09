using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Npgsql;

namespace TeatroCalaFornix.Escritorio.Infraestructura
{
    public class CarreraDetalle
    {
        public string Nombre { get; set; } = "";
        public bool Virtual { get; set; }
        public string Departamento { get; set; } = "";
    }

    public class SolicitudCrearCarrera
    {
        public string? Nombre { get; set; }
        public bool? Virtual { get; set; }
        public string? Departamento { get; set; }
    }

    public class SolicitudActualizarCarrera
    {
        public bool? Virtual { get; set; }
        public string? Departamento { get; set; }
    }

    public class CarrerasFrontService
    {
        private const string DepartamentoPorOmision = "POR ASIGNAR";
        private static readonly TimeSpan VigenciaCatalogo = TimeSpan.FromSeconds(30);

        private readonly string _cadenaConexion;
        private DateTime _cargadoEn = DateTime.MinValue;

        public CarrerasFrontService(string cadenaConexion)
        {
            _cadenaConexion = cadenaConexion;
        }

        public async Task AsegurarCatalogoAsync(bool forzar = false)
        {
            if (!forzar && DateTime.UtcNow - _cargadoEn < VigenciaCatalogo) return;
            try
            {
                await using var conexion = new NpgsqlConnection(_cadenaConexion);
                await conexion.OpenAsync();
                ReglasFront.CargarCatalogo(await LeerNombresAsync(conexion, null));
                _cargadoEn = DateTime.UtcNow;
            }
            catch (PostgresException)
            {
                _cargadoEn = DateTime.UtcNow;
            }
        }

        private static async Task<List<string>> LeerNombresAsync(NpgsqlConnection c, NpgsqlTransaction? t)
        {
            var nombres = new List<string>();
            await using var cmd = new NpgsqlCommand(@"
                SELECT nombre_front FROM catalogo_carreras
                 WHERE nombre_front IS NOT NULL
                 ORDER BY orden_front, id_carrera;", c, t);
            await using var lector = await cmd.ExecuteReaderAsync();
            while (await lector.ReadAsync()) nombres.Add(lector.GetString(0));
            return nombres;
        }


        public async Task<List<string>> ObtenerCarrerasAsync()
        {
            await AsegurarCatalogoAsync();
            return ReglasFront.CarrerasFront.ToList();
        }

        public async Task<List<CarreraDetalle>> ObtenerDetalleAsync()
        {
            await AsegurarCatalogoAsync();
            var lista = new List<CarreraDetalle>();

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            try
            {
                await using var cmd = new NpgsqlCommand(@"
                    SELECT c.nombre_front, c.es_virtual, d.nombre_departamento
                      FROM catalogo_carreras c JOIN catalogo_departamentos d ON d.id_departamento = c.id_departamento
                     WHERE c.nombre_front IS NOT NULL
                     ORDER BY c.orden_front, c.id_carrera;", conexion);
                await using var lector = await cmd.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                    lista.Add(new CarreraDetalle { Nombre = lector.GetString(0), Virtual = lector.GetBoolean(1), Departamento = lector.GetString(2) });
            }
            catch (PostgresException)
            {
                throw new ErrorApi("Falta aplicar la migración del paso 8 en la base de datos (migracion_paso8_carreras_limites.sql).");
            }
            return lista;
        }

        public async Task<List<string>> ObtenerDepartamentosAsync()
        {
            var lista = new List<string>();
            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT nombre_departamento FROM catalogo_departamentos ORDER BY nombre_departamento;", conexion);
            await using var lector = await cmd.ExecuteReaderAsync();
            while (await lector.ReadAsync()) lista.Add(lector.GetString(0));
            return lista;
        }

        public async Task<CarreraDetalle> CrearCarreraAsync(SolicitudCrearCarrera datos)
        {
            string nombre = ReglasFront.Limpio(datos.Nombre);
            if (nombre.Length < 3)
                throw new ErrorApi("Escribe el nombre de la carrera (mínimo 3 letras).");
            if (nombre.Length > 120)
                throw new ErrorApi("El nombre de la carrera es demasiado largo (máximo 120 caracteres).");

            string clave = ReglasFront.NormalizarCarrera(nombre);
            string nombreBd = clave;                                   
            string nombreCorto = nombre.ToUpperInvariant();
            if (nombreCorto.Length > 30) nombreCorto = nombreCorto.Substring(0, 30);

            await AsegurarCatalogoAsync(true);

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();

            await using (var bloqueo = new NpgsqlCommand("SELECT pg_advisory_xact_lock(80001);", conexion, tx))
                await bloqueo.ExecuteScalarAsync();

            int? idExistente = null;
            bool existenteYaVisible = false;
            string? nombreVisible = null;
            try
            {
                await using var cmd = new NpgsqlCommand("SELECT id_carrera, nombre_carrera, nombre_front FROM catalogo_carreras;", conexion, tx);
                await using var lector = await cmd.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                {
                    if (ReglasFront.NormalizarCarrera(lector.GetString(1)) != clave) continue;
                    idExistente = lector.GetInt32(0);
                    existenteYaVisible = !lector.IsDBNull(2);
                    nombreVisible = lector.IsDBNull(2) ? null : lector.GetString(2);
                }
            }
            catch (PostgresException)
            {
                throw new ErrorApi("Falta aplicar la migración del paso 8 en la base de datos (migracion_paso8_carreras_limites.sql).");
            }

            if (existenteYaVisible)
                throw new ErrorApi($"Esa carrera ya existe en el catálogo: «{nombreVisible}».");

            int idDepartamento = await ObtenerIdDepartamentoAsync(conexion, tx, datos.Departamento);
            bool esVirtual = datos.Virtual ?? false;

            int siguienteOrden;
            await using (var cmd = new NpgsqlCommand("SELECT COALESCE(MAX(orden_front), 0) + 1 FROM catalogo_carreras;", conexion, tx))
                siguienteOrden = Convert.ToInt32(await cmd.ExecuteScalarAsync());

            if (idExistente.HasValue)
            {
                await using var cmd = new NpgsqlCommand(@"
                    UPDATE catalogo_carreras
                       SET nombre_front = @front, orden_front = @orden, es_virtual = @virtual, id_departamento = @depto
                     WHERE id_carrera = @id;", conexion, tx);
                cmd.Parameters.AddWithValue("front", nombre);
                cmd.Parameters.AddWithValue("orden", siguienteOrden);
                cmd.Parameters.AddWithValue("virtual", esVirtual);
                cmd.Parameters.AddWithValue("depto", idDepartamento);
                cmd.Parameters.AddWithValue("id", idExistente.Value);
                await cmd.ExecuteNonQueryAsync();
            }
            else
            {
                await using var cmd = new NpgsqlCommand(@"
                    INSERT INTO catalogo_carreras (nombre_carrera, nombre_corto, id_departamento, nombre_front, orden_front, es_virtual)
                    VALUES (@bd, @corto, @depto, @front, @orden, @virtual);", conexion, tx);
                cmd.Parameters.AddWithValue("bd", nombreBd);
                cmd.Parameters.AddWithValue("corto", nombreCorto);
                cmd.Parameters.AddWithValue("depto", idDepartamento);
                cmd.Parameters.AddWithValue("front", nombre);
                cmd.Parameters.AddWithValue("orden", siguienteOrden);
                cmd.Parameters.AddWithValue("virtual", esVirtual);
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            await AsegurarCatalogoAsync(true);

            return (await ObtenerDetalleAsync()).First(c => c.Nombre == nombre);
        }

        public async Task<CarreraDetalle> ActualizarCarreraAsync(string nombre, SolicitudActualizarCarrera datos)
        {
            await AsegurarCatalogoAsync(true);
            string? canonica = ReglasFront.CarreraCanonica(nombre);
            if (canonica == null) throw new ErrorApi("Esa carrera no está en el catálogo.");

            await using var conexion = new NpgsqlConnection(_cadenaConexion);
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();

            int? idDepartamento = null;
            if (!string.IsNullOrWhiteSpace(datos.Departamento))
                idDepartamento = await ObtenerIdDepartamentoAsync(conexion, tx, datos.Departamento);

            await using (var cmd = new NpgsqlCommand(@"
                UPDATE catalogo_carreras
                   SET es_virtual = COALESCE(@virtual, es_virtual),
                       id_departamento = COALESCE(@depto, id_departamento)
                 WHERE nombre_front = @front;", conexion, tx))
            {
                cmd.Parameters.AddWithValue("virtual", datos.Virtual.HasValue ? (object)datos.Virtual.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("depto", idDepartamento.HasValue ? (object)idDepartamento.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("front", canonica);
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return (await ObtenerDetalleAsync()).First(c => c.Nombre == canonica);
        }

        private static async Task<int> ObtenerIdDepartamentoAsync(NpgsqlConnection c, NpgsqlTransaction t, string? nombreDepartamento)
        {
            string buscado = ReglasFront.Normalizar(string.IsNullOrWhiteSpace(nombreDepartamento) ? DepartamentoPorOmision : nombreDepartamento);

            await using (var cmd = new NpgsqlCommand("SELECT id_departamento, nombre_departamento FROM catalogo_departamentos;", c, t))
            await using (var lector = await cmd.ExecuteReaderAsync())
            {
                while (await lector.ReadAsync())
                    if (ReglasFront.Normalizar(lector.GetString(1)) == buscado) return lector.GetInt32(0);
            }

            if (!string.IsNullOrWhiteSpace(nombreDepartamento))
                throw new ErrorApi($"El departamento «{ReglasFront.Limpio(nombreDepartamento)}» no existe.");

            await using var crear = new NpgsqlCommand(
                "INSERT INTO catalogo_departamentos (nombre_departamento) VALUES (@n) RETURNING id_departamento;", c, t);
            crear.Parameters.AddWithValue("n", DepartamentoPorOmision);
            return Convert.ToInt32(await crear.ExecuteScalarAsync());
        }
    }
}