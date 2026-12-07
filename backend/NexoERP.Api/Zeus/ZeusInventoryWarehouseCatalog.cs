using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Inventory;

namespace NexoERP.Api.Zeus;

public sealed record ExternalInventoryWarehouse(string Codigo, string Nombre, long? BodegaId, long? SucursalId,
    bool UsaUbicaciones, bool EsTransito, bool Activa);
public sealed record ExternalInventoryWarehouseCatalog(string Estado, string? Mensaje, IReadOnlyList<ExternalInventoryWarehouse> Items);
public sealed record LinkExternalInventoryWarehouse(string Codigo, long SucursalId, bool UsaUbicaciones, bool EsTransito);

public sealed class ZeusInventoryWarehouseCatalog(TenantConnectionFactory nexo, ZeusConnectionStore connections)
{
    internal sealed record Warehouse(string Codigo, string Nombre, bool Activa);

    public async Task<ExternalInventoryWarehouseCatalog> ListAsync(long company, CancellationToken ct)
    {
        try
        {
            var connectionString = await connections.ResolveInventoryAsync(company, ct);
            if (connectionString is null)
                return new("SIN_CONFIGURAR", "Configura la base de inventario de esta empresa en Empresas → Conexiones SQL.", []);
            var destination = new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = 6 };
            await using var external = new SqlConnection(destination.ConnectionString);
            await external.OpenAsync(ct);
            var warehouses = await ReadExternalAsync(external, null, ct);
            var links = await ReadLinksAsync(company, destination.DataSource, destination.InitialCatalog, ct);
            return new("DISPONIBLE", null, warehouses.Select(warehouse =>
            {
                links.TryGetValue(warehouse.Codigo, out var link);
                return new ExternalInventoryWarehouse(warehouse.Codigo, warehouse.Nombre, link?.BodegaId, link?.SucursalId,
                    link?.UsaUbicaciones ?? false, link?.EsTransito ?? false, warehouse.Activa);
            }).ToArray());
        }
        catch (ArgumentException error) { return new("NO_DISPONIBLE", error.Message, []); }
        catch (SqlException) { return new("NO_DISPONIBLE", "No se pudo consultar el catálogo de bodegas. Revisa la conexión y el permiso de lectura de Bodega.", []); }
    }

    public async Task<IReadOnlyList<WarehouseResponse>> SelectableAsync(long company, CancellationToken ct)
    {
        var catalog = await ListAsync(company, ct);
        return catalog.Items.Where(w => w.Activa && w.BodegaId.HasValue && w.SucursalId.HasValue)
            .Select(w => new WarehouseResponse(w.BodegaId!.Value, w.Codigo, w.Nombre, w.UsaUbicaciones, w.EsTransito, w.SucursalId)).ToArray();
    }

    public async Task<ExternalInventoryWarehouse> LinkAsync(long company, long user, LinkExternalInventoryWarehouse input, CancellationToken ct)
    {
        var code = input.Codigo?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 30 || code.Any(char.IsControl) || input.SucursalId <= 0)
            throw new ArgumentException("Selecciona una bodega externa y una sucursal activa de esta empresa.");
        var connectionString = await connections.ResolveInventoryAsync(company, ct)
            ?? throw new ArgumentException("Configura la base de inventario de la empresa antes de vincular bodegas.");
        var destination = new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = 6 };
        await using var external = new SqlConnection(destination.ConnectionString);
        await external.OpenAsync(ct);
        var warehouse = (await ReadExternalAsync(external, code, ct)).SingleOrDefault();
        if (warehouse is null || !warehouse.Activa)
            throw new ArgumentException("La bodega seleccionada debe estar activa en el catálogo de inventario.");
        return await LinkLocalAsync(company, user, input, warehouse, destination.DataSource, destination.InitialCatalog, ct);
    }

    internal static async Task<IReadOnlyList<Warehouse>> ReadExternalAsync(SqlConnection connection, string? code, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 10;
        command.CommandText = """
            SELECT LTRIM(RTRIM(Codigo)), RTRIM(Nombre), CONVERT(bit, CASE WHEN Excluir=0 THEN 1 ELSE 0 END)
            FROM dbo.Bodega
            WHERE NULLIF(LTRIM(RTRIM(Codigo)),'') IS NOT NULL
                AND (@Codigo IS NULL OR LTRIM(RTRIM(Codigo)) COLLATE Latin1_General_100_CI_AS=@Codigo)
            ORDER BY Nombre,Codigo;
            """;
        command.Parameters.Add("@Codigo", SqlDbType.VarChar, 30).Value = (object?)code ?? DBNull.Value;
        var result = new List<Warehouse>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var externalCode = reader.GetString(0);
            if (!codes.Add(externalCode)) throw new ArgumentException("El catálogo de inventario tiene códigos de bodega repetidos.");
            result.Add(new(externalCode, reader.GetString(1), reader.GetBoolean(2)));
        }
        return result;
    }

    private async Task<Dictionary<string, WarehouseResponse>> ReadLinksAsync(long company, string server, string database, CancellationToken ct)
    {
        await using var connection = await nexo.OpenAsync(company, false, ct);
        await using var command = TargetCommand(connection, company, server, database, """
            SELECT b.BodegaId,b.CodigoInventarioExterno,b.Nombre,b.UsaUbicaciones,b.EsTransito,s.SucursalId
            FROM inv.Bodega b
            JOIN core.ZeusConexion z ON z.EmpresaId=b.EmpresaId AND z.Servidor=@Servidor AND z.BaseDatosInventario=@Base
            LEFT JOIN core.Sucursal s ON s.EmpresaId=b.EmpresaId AND s.SucursalId=b.SucursalId AND s.Activa=1
            WHERE b.EmpresaId=@EmpresaId AND b.Activa=1 AND b.ServidorInventarioExterno=@Servidor AND b.BaseInventarioExterno=@Base;
            """);
        var links = new Dictionary<string, WarehouseResponse>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var code = reader.GetString(1);
            links.Add(code, new(reader.GetInt64(0), code, reader.GetString(2), reader.GetBoolean(3), reader.GetBoolean(4),
                reader.IsDBNull(5) ? null : reader.GetInt64(5)));
        }
        return links;
    }

    internal async Task<ExternalInventoryWarehouse> LinkLocalAsync(long company, long user, LinkExternalInventoryWarehouse input,
        Warehouse warehouse, string server, string database, CancellationToken ct)
    {
        await using var connection = await nexo.OpenAsync(company, false, ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await using var cmd = TargetCommand(connection, company, server, database, """
            IF NOT EXISTS(SELECT 1 FROM core.ZeusConexion WITH(UPDLOCK,HOLDLOCK)
                WHERE EmpresaId=@EmpresaId AND Servidor=@Servidor AND BaseDatosInventario=@Base)
                THROW 52160,'Cambió la conexión de inventario. Vuelve a consultar las bodegas.',1;

            DECLARE @Id bigint, @CodigoLocal nvarchar(30);
            SELECT @Id=BodegaId,@CodigoLocal=Codigo FROM inv.Bodega WITH(UPDLOCK,HOLDLOCK)
                WHERE EmpresaId=@EmpresaId AND ServidorInventarioExterno=@Servidor AND BaseInventarioExterno=@Base AND CodigoInventarioExterno=@CodigoExterno;
            IF @Id IS NULL
            BEGIN
                -- Una coincidencia de código local no identifica por sí sola la misma bodega.
                SET @CodigoLocal=@CodigoExterno;
                IF EXISTS(SELECT 1 FROM inv.Bodega WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@EmpresaId AND Codigo=@CodigoLocal)
                    SET @CodigoLocal=@CodigoTecnico;
                IF EXISTS(SELECT 1 FROM inv.Bodega WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@EmpresaId AND Codigo=@CodigoLocal)
                    THROW 52160,'El código de referencia está en uso. Revisa la configuración de bodegas.',1;
            END;

            DECLARE @Guardada table(BodegaId bigint,Creada bit);
            INSERT @Guardada EXEC inv.usp_GuardarBodega @EmpresaId=@EmpresaId,@Codigo=@CodigoLocal,@Nombre=@Nombre,
                @UsaUbicaciones=@UsaUbicaciones,@EsTransito=@EsTransito,@UsuarioId=@UsuarioId,@SucursalId=@SucursalId;
            SELECT @Id=BodegaId FROM @Guardada;
            UPDATE inv.Bodega SET ServidorInventarioExterno=@Servidor,BaseInventarioExterno=@Base,CodigoInventarioExterno=@CodigoExterno
                WHERE EmpresaId=@EmpresaId AND BodegaId=@Id;
            IF @@ROWCOUNT<>1 THROW 52160,'No se pudo vincular la referencia de inventario.',1;
            SELECT @Id;
            """, tx);
        cmd.Parameters.Add("@CodigoExterno", SqlDbType.NVarChar, 30).Value = warehouse.Codigo;
        var identity = Encoding.UTF8.GetBytes($"{server.ToUpperInvariant()}\n{database.ToUpperInvariant()}\n{warehouse.Codigo.ToUpperInvariant()}");
        cmd.Parameters.Add("@CodigoTecnico", SqlDbType.NVarChar, 30).Value = "EXT-" + Convert.ToHexString(SHA256.HashData(identity))[..26];
        cmd.Parameters.Add("@Nombre", SqlDbType.NVarChar, 120).Value = warehouse.Nombre;
        cmd.Parameters.Add("@SucursalId", SqlDbType.BigInt).Value = input.SucursalId;
        cmd.Parameters.Add("@UsuarioId", SqlDbType.BigInt).Value = user;
        cmd.Parameters.Add("@UsaUbicaciones", SqlDbType.Bit).Value = input.UsaUbicaciones;
        cmd.Parameters.Add("@EsTransito", SqlDbType.Bit).Value = input.EsTransito;
        var id = (long)(await cmd.ExecuteScalarAsync(ct))!;
        await tx.CommitAsync(ct);
        return new(warehouse.Codigo, warehouse.Nombre, id, input.SucursalId, input.UsaUbicaciones, input.EsTransito, warehouse.Activa);
    }

    private static SqlCommand TargetCommand(SqlConnection connection, long company, string server, string database, string sql, SqlTransaction? transaction = null)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.Add("@EmpresaId", SqlDbType.BigInt).Value = company;
        command.Parameters.Add("@Servidor", SqlDbType.NVarChar, 150).Value = server;
        command.Parameters.Add("@Base", SqlDbType.NVarChar, 128).Value = database;
        return command;
    }
}
