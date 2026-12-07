using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Zeus;

public sealed record ZeusInventoryArticleImportResult(int Total, int Creados, int Actualizados, int Vinculados);

public sealed class ZeusInventoryArticleImport(ZeusConnectionStore connections, TenantConnectionFactory nexo)
{
    internal sealed record SourceArticle(long Id, string Codigo, string? Descripcion, string? Presentacion,
        string? CodigoBarras, bool Activo, bool ManejaSerial, bool ManejaLote, bool RequiereVencimiento,
        decimal? PorcentajeIva, string? Tipo);

    public async Task<ZeusInventoryArticleImportResult> ImportAsync(long company, long user, CancellationToken ct)
    {
        var destination = await connections.ResolveInventoryAsync(company, ct)
            ?? throw new ArgumentException("Configura primero la base de datos de inventario en Empresas → Conexiones SQL.");
        var source = new SqlConnectionStringBuilder(destination);
        IReadOnlyList<SourceArticle> articles;
        await using (var inventory = new SqlConnection(destination))
        {
            await inventory.OpenAsync(ct);
            articles = await ReadAllAsync(inventory, ct);
        }
        await using var local = await nexo.OpenAsync(company, false, ct);
        return await SaveAsync(company, user, source.DataSource, source.InitialCatalog, articles, local, null, ct);
    }

    internal static async Task<IReadOnlyList<SourceArticle>> ReadAllAsync(SqlConnection inventory, CancellationToken ct,
        SqlTransaction? transaction = null)
    {
        await using var command = inventory.CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = 90;
        command.CommandText = """
            SELECT CONVERT(bigint,IdArticulo),ISNULL(LTRIM(RTRIM(Codigo)),''),
                COALESCE(NULLIF(RTRIM(Nombre),''),NULLIF(RTRIM(Descripcion),'')),
                NULLIF(RTRIM(Presentacion),''),NULLIF(RTRIM(CodigoBarra),''),
                CONVERT(bit,CASE WHEN DesHabilitado=1 THEN 0 ELSE 1 END),
                CONVERT(bit,ISNULL(ExigeSerie,0)),CONVERT(bit,ISNULL(Lote,0)),CONVERT(bit,ISNULL(Perecedero,0)),
                CONVERT(decimal(18,4),CASE WHEN PorcentajeIva BETWEEN 0 AND 100 THEN PorcentajeIva END),NULLIF(RTRIM(Tipo),'')
            FROM dbo.Articulo ORDER BY IdArticulo;
            """;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var articles = new List<SourceArticle>();
        while (await reader.ReadAsync(ct))
        {
            articles.Add(new SourceArticle(reader.GetInt64(0), reader.GetString(1), Text(2), Text(3), Text(4),
                reader.GetBoolean(5), reader.GetBoolean(6), reader.GetBoolean(7), reader.GetBoolean(8),
                reader.IsDBNull(9) ? null : reader.GetDecimal(9), Text(10)));
        }
        return articles;

        string? Text(int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
    }

    internal static async Task<ZeusInventoryArticleImportResult> SaveAsync(long company, long user, string server, string database,
        IReadOnlyList<SourceArticle> articles, SqlConnection connection, SqlTransaction? transaction, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "inv.usp_ImportarCatalogoInventarioExterno";
        command.CommandTimeout = 120;
        command.Parameters.Add("@EmpresaId", SqlDbType.BigInt).Value = company;
        command.Parameters.Add("@Servidor", SqlDbType.NVarChar, 150).Value = server;
        command.Parameters.Add("@Base", SqlDbType.NVarChar, 128).Value = database;
        command.Parameters.Add("@UsuarioId", SqlDbType.BigInt).Value = user;
        command.Parameters.Add("@ArticulosJson", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(articles);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new InvalidOperationException("Nexo no confirmó el resultado de la importación.");
        return new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3));
    }
}
