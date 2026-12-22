using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Zeus;

public sealed record ZeusInventoryOpeningRequest(DateOnly FechaContable);
public sealed record ZeusInventoryOpeningResult(int Movimientos, decimal Unidades, int Series, decimal Valor, bool YaAplicado);

public sealed class ZeusInventoryOpeningBalance(ZeusConnectionStore connections, TenantConnectionFactory nexo)
{
    internal sealed record Warehouse(string Codigo, string Nombre, bool Activa);
    internal sealed record Balance(long IdArticulo, string CodigoBodega, decimal Cantidad, decimal Valor);
    internal sealed record Unit(long IdArticulo, string CodigoBodega, string Serial, string? Motor, string? Vin, string? Chasis);
    internal sealed record Snapshot(IReadOnlyList<Warehouse> Bodegas, IReadOnlyList<Balance> Saldos, IReadOnlyList<Unit> Series);

    public async Task<ZeusInventoryOpeningResult> ImportAsync(long company, long user, DateOnly date, CancellationToken ct,
        string expectedServer, string expectedDatabase)
    {
        if (date == default) throw new ArgumentException("Selecciona la fecha contable del saldo inicial.");
        var destination = await connections.ResolveInventoryAsync(company, ct)
            ?? throw new ArgumentException("Configura primero la base de datos de inventario en Empresas → Conexiones SQL.");
        var source = new SqlConnectionStringBuilder(destination);
        if (!source.DataSource.Equals(expectedServer, StringComparison.OrdinalIgnoreCase) ||
            !source.InitialCatalog.Equals(expectedDatabase, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("La conexión de inventario cambió después de solicitar la apertura. Vuelve a consultar el catálogo.");
        Snapshot snapshot;
        IReadOnlyList<ZeusInventoryArticleImport.SourceArticle> articles;
        await using (var inventory = new SqlConnection(destination))
        {
            await inventory.OpenAsync(ct);
            await using var read = (SqlTransaction)await inventory.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            snapshot = await ReadSnapshotAsync(inventory, read, ct);
            articles = await ZeusInventoryArticleImport.ReadAllAsync(inventory, ct, read);
            await read.CommitAsync(ct);
        }

        await using var connection = await nexo.OpenAsync(company, false, ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await ZeusInventoryArticleImport.SaveAsync(company, user, source.DataSource, source.InitialCatalog, articles, connection, transaction, ct);
        // El saldo solo contiene las bodegas con existencias, nunca desactivar las demás.
        await ZeusInventoryWarehouseCatalog.SyncLocalAsync(connection, transaction, company, user, source.DataSource,
            source.InitialCatalog, snapshot.Bodegas.Select(w => new ZeusInventoryWarehouseCatalog.Warehouse(w.Codigo, w.Nombre, w.Activa)).ToArray(), false, ct);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "inv.usp_CargarSaldoInicialInventarioExterno";
        command.CommandTimeout = 240;
        command.Parameters.Add("@EmpresaId", SqlDbType.BigInt).Value = company;
        command.Parameters.Add("@Servidor", SqlDbType.NVarChar, 150).Value = source.DataSource;
        command.Parameters.Add("@Base", SqlDbType.NVarChar, 128).Value = source.InitialCatalog;
        command.Parameters.Add("@UsuarioId", SqlDbType.BigInt).Value = user;
        command.Parameters.Add("@FechaContable", SqlDbType.Date).Value = date.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@BodegasJson", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(snapshot.Bodegas);
        command.Parameters.Add("@SaldosJson", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(snapshot.Saldos);
        command.Parameters.Add("@SeriesJson", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(snapshot.Series);
        ZeusInventoryOpeningResult result;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) throw new InvalidOperationException("Nexo no confirmó el saldo inicial.");
            result = new(reader.GetInt32(0), reader.GetDecimal(1), reader.GetInt32(2), reader.GetDecimal(3), reader.GetBoolean(4));
        }
        await transaction.CommitAsync(CancellationToken.None);
        return result;
    }

    internal static async Task<Snapshot> ReadSnapshotAsync(SqlConnection inventory, SqlTransaction transaction, CancellationToken ct)
    {
        await using var command = inventory.CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = 90;
        command.CommandText = """
            SET NOCOUNT ON;
            IF EXISTS(SELECT 1 FROM dbo.Existencia WHERE Existencias<0 OR Valor<0 OR (Existencias=0 AND Valor<>0))
                THROW 52190,'El inventario de origen contiene cantidades o valores que requieren conciliación antes de la apertura.',1;
            IF EXISTS(SELECT 1 FROM dbo.Existencia WHERE Existencias>0 AND Disponibles<>Existencias)
                THROW 52191,'El inventario de origen tiene unidades reservadas. Concilia las reservas antes de cargar el saldo inicial.',1;
            IF EXISTS(SELECT 1 FROM dbo.Existencia WHERE Existencias>0 AND
                (ISNULL(RTRIM(Lote),'') NOT IN ('','0') OR ISNULL(RTRIM(Ubicacion),'')<>'' OR ISNULL(Clasificacion,0)<>0))
                THROW 52192,'Hay existencias con lote, ubicación o clasificación. Hace falta vincular esas dimensiones antes de cargar el saldo inicial.',1;

            SELECT RTRIM(b.Codigo),RTRIM(b.Nombre),CONVERT(bit,CASE WHEN b.Excluir=0 THEN 1 ELSE 0 END)
            FROM dbo.Bodega b WHERE EXISTS(SELECT 1 FROM dbo.Existencia e WHERE e.Bodega=b.Codigo AND e.Existencias>0)
            ORDER BY b.Codigo;

            SELECT CONVERT(bigint,Articulo),RTRIM(Bodega),CONVERT(decimal(20,6),SUM(Existencias)),CONVERT(decimal(20,4),SUM(Valor))
            FROM dbo.Existencia WHERE Existencias>0 GROUP BY Articulo,Bodega ORDER BY Articulo,Bodega;

            SELECT CONVERT(bigint,Articulo),RTRIM(Bodega),LTRIM(RTRIM(NumerodeSerie)),Existencias
            FROM dbo.ExistenciaSeries WHERE Existencias<>0 ORDER BY Articulo,Bodega,NumerodeSerie;
            """;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var warehouses = new List<Warehouse>();
        var balances = new List<Balance>();
        var units = new List<Unit>();
        while (await reader.ReadAsync(ct)) warehouses.Add(new(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2)));
        await reader.NextResultAsync(ct);
        while (await reader.ReadAsync(ct)) balances.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetDecimal(2), reader.GetDecimal(3)));
        await reader.NextResultAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (reader.GetInt32(3) != 1 || reader.IsDBNull(2) || string.IsNullOrWhiteSpace(reader.GetString(2)))
                throw new ArgumentException("Hay un número de serie sin identificar o con una cantidad distinta de una unidad en inventario.");
            units.Add(ParseUnit(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)));
        }
        return new(warehouses, balances, units);
    }

    internal static Unit ParseUnit(long article, string warehouse, string serial)
    {
        var parts = serial.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts is [var vin, var engine] && vin.Length == 17 && vin.All(char.IsAsciiLetterOrDigit)
            && engine.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && engine.Any(char.IsAsciiLetterOrDigit))
            return new(article, warehouse, serial, engine, vin, vin);
        return new(article, warehouse, serial, null, null, null);
    }
}
