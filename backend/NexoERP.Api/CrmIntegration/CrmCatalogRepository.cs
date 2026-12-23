using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Inventory;

namespace NexoERP.Api.CrmIntegration;

public sealed record CrmCatalogRequest(long ErpCompanyId, string CompanyNit, string? Query = null,
    long? ArticleId = null, int? Limit = null, long[]? ArticleIds = null, long? SyncAfterId = null);
public sealed record CrmCatalogWarehouse(string Code, string Name, decimal Available);
public sealed record CrmCatalogArticle(long Id, string Code, string Name, string? Category, string? Brand,
    decimal? Price, IReadOnlyList<CrmCatalogWarehouse> Warehouses, string? SourceCode, string? Presentation);

public sealed class CrmCatalogRepository(TenantConnectionFactory connections)
{
    private const int DefaultLimit = 30;
    private const int MaxLimit = 100;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Both catalogue modes verify the linked company inside the same tenant-scoped query.
    private const string CompanyGuard = """
        IF NOT EXISTS (
            SELECT 1 FROM core.Empresa WHERE EmpresaId=@Company AND Activa=1
              AND CONCAT(REPLACE(REPLACE(REPLACE(Nit, '-', ''), '.', ''), ' ', ''),
                         COALESCE(DigitoVerificacion, ''))=@Nit
        )
        BEGIN
            SELECT CAST(0 AS bit);
            RETURN;
        END;
        SELECT CAST(1 AS bit);
        """;

    private const string StockFrom = """
        FROM inv.SaldoArticuloBodega s
        JOIN inv.Bodega b ON b.EmpresaId=s.EmpresaId AND b.BodegaId=s.BodegaId AND b.Activa=1
        """ + "\n" + InventoryAvailability.JoinSql + """

        WHERE s.EmpresaId=a.EmpresaId AND s.ArticuloId=a.ArticuloId AND s.Existencia>0 AND availability.Disponible>0
        """;

    public async Task<IReadOnlyList<CrmCatalogArticle>?> SearchAsync(CrmCatalogRequest request, CancellationToken ct)
    {
        var nit = CrmApprovedCreditRepository.Digits(request.CompanyNit ?? "");
        if (request.ErpCompanyId < 1 || nit.Length is < 6 or > 20)
            throw new ArgumentException("La empresa del ERP y su NIT son obligatorios.");

        var term = (request.Query ?? "").Trim();
        if (term.Length > 150) throw new ArgumentException("Busca con un máximo de 150 caracteres.");
        if (request.ArticleId is <= 0 || request.ArticleIds is { Length: < 1 or > 4 })
            throw new ArgumentException("Indica entre uno y cuatro identificadores de artículo válidos.");
        long[] ids = request.ArticleId is long id ? [id] : request.ArticleIds ?? [];
        if (ids.Any(value => value <= 0) || ids.Distinct().Count() != ids.Length
            || (request.ArticleId.HasValue && request.ArticleIds is not null) || (ids.Length > 0 && term.Length > 0))
            throw new ArgumentException("La búsqueda por texto y los identificadores de artículo son opciones excluyentes.");
        if (request.SyncAfterId is < 0)
            throw new ArgumentException("El cursor de sincronización debe ser cero o un identificador positivo.");
        if (request.SyncAfterId.HasValue && (term.Length > 0 || ids.Length > 0))
            throw new ArgumentException("La sincronización no se combina con búsquedas ni con identificadores de artículo.");
        if (request.Limit is < 1 or > MaxLimit)
            throw new ArgumentException($"El límite debe estar entre 1 y {MaxLimit}.");

        await using var connection = await connections.OpenAsync(request.ErpCompanyId, false, ct);
        await using var command = connection.CreateCommand();
        // Keyset pagination includes articles without current stock and intentionally skips all warehouse queries.
        command.CommandText = CompanyGuard + "\n" + (request.SyncAfterId.HasValue ? """
            WITH Candidates AS (
                SELECT TOP (@Limit) a.ArticuloId
                FROM inv.Articulo a
                WHERE a.EmpresaId=@Company AND a.Activo=1 AND a.ArticuloId>@SyncAfterId
                ORDER BY a.ArticuloId
            )
            SELECT a.ArticuloId,a.Codigo,a.Descripcion,NULLIF(a.TipoInventario,'SIN_CLASIFICAR'),COALESCE(manual.Nombre,m.Marca),
                   CASE WHEN a.PrecioListaConIva>0 THEN a.PrecioListaConIva END,
                   CAST(NULL AS nvarchar(max)), x.Codigo, x.Presentacion
            FROM Candidates candidates
            JOIN inv.Articulo a ON a.EmpresaId=@Company AND a.ArticuloId=candidates.ArticuloId
            LEFT JOIN inv.ArticuloInventarioExterno x ON x.EmpresaId=a.EmpresaId AND x.ArticuloId=a.ArticuloId
            OUTER APPLY inv.fn_MarcaPorReferenciaDescripcion(a.EmpresaId,a.Codigo,a.Descripcion) m
            LEFT JOIN inv.Marca manual ON manual.EmpresaId=a.EmpresaId AND manual.MarcaId=a.MarcaId
            ORDER BY a.ArticuloId;
            """ : $"""
            WITH Candidates AS (
                SELECT TOP (@Limit) a.ArticuloId
                FROM inv.Articulo a
                LEFT JOIN inv.ArticuloInventarioExterno x ON x.EmpresaId=a.EmpresaId AND x.ArticuloId=a.ArticuloId
                WHERE a.EmpresaId=@Company AND a.Activo=1
                  AND (
                    (@Exact=1 AND a.ArticuloId IN (SELECT TRY_CONVERT(bigint,[value]) FROM OPENJSON(@Ids)))
                    OR (@Exact=0 AND (@Term=N'' OR
                        CHARINDEX(@Term,CONCAT(a.Codigo COLLATE DATABASE_DEFAULT,N' ',a.Descripcion COLLATE DATABASE_DEFAULT,N' ',
                            x.Codigo COLLATE DATABASE_DEFAULT,N' ',x.Descripcion COLLATE DATABASE_DEFAULT,N' ',
                            x.Presentacion COLLATE DATABASE_DEFAULT,N' ',x.CodigoBarras COLLATE DATABASE_DEFAULT) COLLATE Latin1_General_100_CI_AI)>0)
                        AND EXISTS (SELECT 1 {StockFrom}))
                  )
                ORDER BY CASE WHEN @Term<>N'' AND @Term COLLATE Latin1_General_100_CI_AI IN
                                  (a.Codigo COLLATE Latin1_General_100_CI_AI,x.Codigo COLLATE Latin1_General_100_CI_AI,
                                   x.CodigoBarras COLLATE Latin1_General_100_CI_AI) THEN 0
                              WHEN @Term<>N'' AND CHARINDEX(@Term,a.Codigo COLLATE Latin1_General_100_CI_AI)=1 THEN 1
                              ELSE 2 END,a.Codigo,a.ArticuloId
            )
            SELECT a.ArticuloId,a.Codigo,a.Descripcion,NULLIF(a.TipoInventario,'SIN_CLASIFICAR'),COALESCE(manual.Nombre,m.Marca),
                   CASE WHEN a.PrecioListaConIva>0 THEN a.PrecioListaConIva END,
                   (
                       SELECT COALESCE(NULLIF(b.CodigoInventarioExterno COLLATE DATABASE_DEFAULT,N''),b.Codigo COLLATE DATABASE_DEFAULT) AS code,b.Nombre AS name,
                              availability.Disponible AS available
                       {StockFrom}
                       ORDER BY COALESCE(NULLIF(b.CodigoInventarioExterno COLLATE DATABASE_DEFAULT,N''),b.Codigo COLLATE DATABASE_DEFAULT),b.BodegaId
                       FOR JSON PATH
                   ),
                   x.Codigo, x.Presentacion
            FROM Candidates candidates
            JOIN inv.Articulo a ON a.EmpresaId=@Company AND a.ArticuloId=candidates.ArticuloId
            LEFT JOIN inv.ArticuloInventarioExterno x ON x.EmpresaId=a.EmpresaId AND x.ArticuloId=a.ArticuloId
            OUTER APPLY inv.fn_MarcaPorReferenciaDescripcion(a.EmpresaId,a.Codigo,a.Descripcion) m
            LEFT JOIN inv.Marca manual ON manual.EmpresaId=a.EmpresaId AND manual.MarcaId=a.MarcaId
            ORDER BY CASE WHEN @Term<>N'' AND @Term COLLATE Latin1_General_100_CI_AI IN
                              (a.Codigo COLLATE Latin1_General_100_CI_AI,x.Codigo COLLATE Latin1_General_100_CI_AI,
                               x.CodigoBarras COLLATE Latin1_General_100_CI_AI) THEN 0
                          WHEN @Term<>N'' AND CHARINDEX(@Term,a.Codigo COLLATE Latin1_General_100_CI_AI)=1 THEN 1
                          ELSE 2 END,a.Codigo,a.ArticuloId;
            """);
        command.Parameters.Add("@Company", SqlDbType.BigInt).Value = request.ErpCompanyId;
        command.Parameters.Add("@Nit", SqlDbType.NVarChar, 20).Value = nit;
        if (request.SyncAfterId is long cursor)
        {
            command.Parameters.Add("@SyncAfterId", SqlDbType.BigInt).Value = cursor;
        }
        else
        {
            command.Parameters.Add("@Term", SqlDbType.NVarChar, 150).Value = term;
            command.Parameters.Add("@Exact", SqlDbType.Bit).Value = ids.Length > 0;
            command.Parameters.Add("@Ids", SqlDbType.NVarChar, 100).Value = JsonSerializer.Serialize(ids);
        }
        command.Parameters.Add("@Limit", SqlDbType.Int).Value = ids.Length > 0 ? ids.Length : request.Limit ?? DefaultLimit;
        var results = new List<CrmCatalogArticle>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || !reader.GetBoolean(0)) return null;
        await reader.NextResultAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var warehouses = reader.IsDBNull(6) ? [] : JsonSerializer.Deserialize<CrmCatalogWarehouse[]>(reader.GetString(6), JsonOptions) ?? [];
            results.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetDecimal(5), warehouses,
                reader.IsDBNull(7) ? null : reader.GetString(7), reader.IsDBNull(8) ? null : reader.GetString(8)));
        }
        return results;
    }
}
