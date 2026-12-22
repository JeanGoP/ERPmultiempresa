using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Inventory;

namespace NexoERP.Api.Zeus;

public sealed record ExternalInventoryWarehouse(string Codigo, string Nombre, long? BodegaId, long? SucursalId,
    bool UsaUbicaciones, bool EsTransito, bool Activa);
public sealed record ExternalInventoryWarehouseCatalog(string Estado, string? Mensaje, IReadOnlyList<ExternalInventoryWarehouse> Items);
public sealed record LinkExternalInventoryWarehouse(string Codigo, bool UsaUbicaciones, bool EsTransito);

public sealed class ZeusInventoryWarehouseCatalog(TenantConnectionFactory nexo, ZeusConnectionStore connections)
{
    internal sealed record Warehouse(string Codigo, string Nombre, bool Activa);

    public Task<ExternalInventoryWarehouseCatalog> ListAsync(long company, CancellationToken ct) => ReadAsync(company, null, ct);

    public Task<ExternalInventoryWarehouseCatalog> SyncAsync(long company, long user, CancellationToken ct) => ReadAsync(company, user, ct);

    private async Task<ExternalInventoryWarehouseCatalog> ReadAsync(long company, long? user, CancellationToken ct)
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
            if (user.HasValue)
            {
                await using var local = await nexo.OpenAsync(company, false, ct);
                await SyncLocalAsync(local, null, company, user.Value, destination.DataSource, destination.InitialCatalog, warehouses, true, ct);
            }
            var links = await ReadLinksAsync(company, destination.DataSource, destination.InitialCatalog, ct);
            return new("DISPONIBLE", null, warehouses.Select(warehouse =>
            {
                links.TryGetValue(warehouse.Codigo, out var link);
                return new ExternalInventoryWarehouse(warehouse.Codigo, warehouse.Nombre, link?.BodegaId, link?.SucursalId,
                    link?.UsaUbicaciones ?? false, link?.EsTransito ?? false, warehouse.Activa);
            }).ToArray());
        }
        catch (ArgumentException error) { return new("NO_DISPONIBLE", error.Message, []); }
        catch (SqlException error) when (error.Number == 52160) { return new("NO_DISPONIBLE", error.Message, []); }
        catch (SqlException) { return new("NO_DISPONIBLE", "No se pudo actualizar el catálogo de bodegas. Revisa la conexión de inventario y la versión de la base de Nexo.", []); }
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
        if (string.IsNullOrEmpty(code) || code.Length > 30 || code.Any(char.IsControl))
            throw new ArgumentException("Selecciona una bodega de Zeus de esta empresa.");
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
            var active = reader.GetBoolean(2);
            var name = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim();
            if (externalCode.Length > 30 || externalCode.Any(char.IsControl) || name.Length > 120 || name.Any(char.IsControl) || active && name.Length == 0)
                throw new ArgumentException($"Revisa el código y el nombre de la bodega {externalCode} en Zeus.");
            result.Add(new(externalCode, name.Length == 0 ? externalCode : name, active));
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
        await SyncLocalAsync(connection, tx, company, user, server, database, [warehouse], false, ct);
        await using var cmd = TargetCommand(connection, company, server, database, """
            DECLARE @Id bigint, @Punto bigint;
            SELECT @Id=BodegaId,@Punto=SucursalId FROM inv.Bodega WITH(UPDLOCK,HOLDLOCK)
                WHERE EmpresaId=@EmpresaId AND ServidorInventarioExterno=@Servidor AND BaseInventarioExterno=@Base
                  AND CodigoInventarioExterno=@CodigoExterno AND Activa=1;
            IF @Punto IS NULL THROW 52160,'No se pudo confirmar la bodega en Nexo.',1;
            UPDATE inv.Bodega SET UsaUbicaciones=@UsaUbicaciones,EsTransito=@EsTransito WHERE EmpresaId=@EmpresaId AND BodegaId=@Id;
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@EmpresaId,@UsuarioId,'BODEGA_ACTUALIZADA','inv.Bodega',CONVERT(nvarchar(100),@Id),
                (SELECT @UsaUbicaciones usaUbicaciones,@EsTransito esTransito FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'MAESTROS');
            SELECT @Id,@Punto;
            """, tx);
        cmd.Parameters.Add("@CodigoExterno", SqlDbType.NVarChar, 30).Value = warehouse.Codigo;
        cmd.Parameters.Add("@UsuarioId", SqlDbType.BigInt).Value = user;
        cmd.Parameters.Add("@UsaUbicaciones", SqlDbType.Bit).Value = input.UsaUbicaciones;
        cmd.Parameters.Add("@EsTransito", SqlDbType.Bit).Value = input.EsTransito;
        long id, point;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) throw new ArgumentException("No se pudo confirmar la bodega en Nexo.");
            id = reader.GetInt64(0);
            point = reader.GetInt64(1);
        }
        await tx.CommitAsync(ct);
        return new(warehouse.Codigo, warehouse.Nombre, id, point, input.UsaUbicaciones, input.EsTransito, warehouse.Activa);
    }

    internal static async Task SyncLocalAsync(SqlConnection connection, SqlTransaction? tx, long company, long user,
        string server, string database, IReadOnlyList<Warehouse> warehouses, bool complete, CancellationToken ct)
    {
        await using var command = TargetCommand(connection, company, server, database, "inv.usp_SincronizarPuntosBodega", tx);
        command.CommandType = CommandType.StoredProcedure;
        command.Parameters.Add("@UsuarioId", SqlDbType.BigInt).Value = user;
        command.Parameters.Add("@BodegasJson", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(warehouses);
        command.Parameters.Add("@Completo", SqlDbType.Bit).Value = complete;
        await command.ExecuteNonQueryAsync(ct);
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
