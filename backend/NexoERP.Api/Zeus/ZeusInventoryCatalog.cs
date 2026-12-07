using System.Data;
using Microsoft.Data.SqlClient;

namespace NexoERP.Api.Zeus;

public sealed record ZeusInventoryArticle(string Codigo, string? Descripcion, string? CodigoBarras, string? Presentacion, bool? Activo, bool? ManejaSeries);
public sealed record ZeusInventoryArticlePage(IReadOnlyList<ZeusInventoryArticle> Items, int Pagina, int TamanoPagina, bool HayMas);

public sealed class ZeusInventoryCatalog(ZeusConnectionStore connections)
{
    internal const int PageSize = 50;
    private const string ArticlesSql = """
        WITH Catalogo AS (
            SELECT ISNULL(RTRIM(Codigo),'') AS Codigo,
                COALESCE(NULLIF(RTRIM(Nombre), ''), NULLIF(RTRIM(Descripcion), '')) AS Descripcion,
                NULLIF(RTRIM(CodigoBarra), '') AS CodigoBarras,
                NULLIF(RTRIM(Presentacion), '') AS Presentacion,
                CONVERT(bit, CASE DesHabilitado WHEN 0 THEN 1 WHEN 1 THEN 0 END) AS Activo,
                CONVERT(bit, ExigeSerie) AS ManejaSeries,
                ROW_NUMBER() OVER (ORDER BY Codigo, IdArticulo) AS Fila
            FROM dbo.Articulo
            WHERE @Q = N''
                OR CHARINDEX(@Q, Codigo COLLATE Latin1_General_100_CI_AI) > 0
                OR CHARINDEX(@Q, Nombre COLLATE Latin1_General_100_CI_AI) > 0
                OR CHARINDEX(@Q, Descripcion COLLATE Latin1_General_100_CI_AI) > 0
                OR CHARINDEX(@Q, CodigoBarra COLLATE Latin1_General_100_CI_AI) > 0
                OR CHARINDEX(@Q, Presentacion COLLATE Latin1_General_100_CI_AI) > 0
        )
        SELECT Codigo, Descripcion, CodigoBarras, Presentacion, Activo, ManejaSeries
        FROM Catalogo WHERE Fila > @Offset AND Fila <= @Hasta ORDER BY Fila;
        """;

    public async Task<ZeusInventoryArticlePage> ListAsync(long company, string? query, int page, CancellationToken ct)
    {
        var filter = query?.Trim() ?? "";
        if (filter.Length > 100 || filter.Any(char.IsControl))
            throw new ArgumentException("Escribe una búsqueda de hasta 100 caracteres.");
        if (page < 1) throw new ArgumentException("Selecciona una página válida.");

        var connectionString = await connections.ResolveInventoryAsync(company, ct);
        if (connectionString is null)
            throw new ArgumentException("Configura primero la base de datos de inventario de esta empresa en Empresas → Conexiones SQL.");

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        return await ReadPageAsync(connection, filter, page, ct);
    }

    internal static async Task<ZeusInventoryArticlePage> ReadPageAsync(SqlConnection connection, string filter, int page, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 20;
        command.CommandText = ArticlesSql;
        var offset = (page - 1L) * PageSize;
        command.Parameters.Add("@Q", SqlDbType.NVarChar, 100).Value = filter;
        command.Parameters.Add("@Offset", SqlDbType.BigInt).Value = offset;
        command.Parameters.Add("@Hasta", SqlDbType.BigInt).Value = offset + PageSize + 1;

        var articles = new List<ZeusInventoryArticle>(PageSize + 1);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            articles.Add(new(reader.GetString(0), ReadText(reader, 1), ReadText(reader, 2), ReadText(reader, 3),
                reader.IsDBNull(4) ? null : reader.GetBoolean(4),reader.IsDBNull(5) ? null : reader.GetBoolean(5)));
        }
        var hasMore = articles.Count > PageSize;
        if (hasMore) articles.RemoveAt(PageSize);
        return new(articles, page, PageSize, hasMore);
    }

    private static string? ReadText(SqlDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
}
