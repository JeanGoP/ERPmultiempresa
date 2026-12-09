using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Inventory;
using NexoERP.Api.Zeus;

namespace NexoERP.Api.Sales;

public sealed record SalesCatalogPlacement(long ArticuloId,long BodegaId);

public sealed partial class SalesInvoiceRepository
{
    private const int CatalogSearchLimit=40;
    private const string InventoryWarehouseLink="""
        JOIN core.ZeusConexion destination ON destination.EmpresaId=b.EmpresaId
            AND destination.Servidor=b.ServidorInventarioExterno
            AND destination.BaseDatosInventario=b.BaseInventarioExterno
        """;
    private const string ActiveBranchWarehouse=InventoryWarehouseLink+"""

        JOIN core.Sucursal branch ON branch.EmpresaId=b.EmpresaId AND branch.SucursalId=b.SucursalId AND branch.Activa=1
        """;

    private sealed record CatalogArticle(long Id,string Codigo,string Descripcion,string Tipo,bool Inventario,bool Serial,
        decimal? Iva,long? BodegaId,string? BodegaCodigo,string? Bodega,long? SucursalId,decimal Existencia,
        decimal? CostoPromedio,decimal? PrecioListaConIva,string? Presentacion,string? Disponibilidad);
    private sealed record CatalogIdentifier(long Id,string Type,string Value);

    private const string InvoiceCustomerSource="""
        FROM ter.Tercero t
        JOIN ven.ClientePerfil p ON p.EmpresaId=t.EmpresaId AND p.TerceroId=t.TerceroId
        WHERE t.EmpresaId=@E AND t.Activo=1
        """;

    public async Task<object> SearchInvoiceCustomersAsync(long company,string? query,CancellationToken ct)
    {
        var term=(query??"").Trim();
        if(term.Length>100)throw new ArgumentException("Busca con un máximo de 100 caracteres.");
        var items=new List<object>();
        if(term.Length<2)return new{items};
        var words=term.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,$"""
            SELECT TOP (8) t.TerceroId,t.NumeroIdentificacion,t.RazonSocial,p.ZeusEstado
            {InvoiceCustomerSource}
              AND NOT EXISTS (
                SELECT 1 FROM OPENJSON(@Words) word
                WHERE CHARINDEX(word.[value],CONCAT(t.RazonSocial,N' ',t.NumeroIdentificacion) COLLATE Latin1_General_100_CI_AI)=0
              )
            ORDER BY CASE
                WHEN t.NumeroIdentificacion COLLATE Latin1_General_100_CI_AI=@Term THEN 0
                WHEN CHARINDEX(@Term,t.NumeroIdentificacion COLLATE Latin1_General_100_CI_AI)=1 THEN 1
                WHEN CHARINDEX(@Term,t.RazonSocial COLLATE Latin1_General_100_CI_AI)=1 THEN 2
                WHEN CHARINDEX(N' '+@Term,(N' '+t.RazonSocial) COLLATE Latin1_General_100_CI_AI)>0 THEN 3
                ELSE 4 END,
                t.RazonSocial COLLATE Latin1_General_100_CI_AI,t.TerceroId;
            """,company);
        q.Parameters.Add("@Term",SqlDbType.NVarChar,100).Value=string.Join(' ',words);
        q.Parameters.Add("@Words",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(words);
        await using var reader=await q.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))items.Add(ReadInvoiceCustomer(reader));
        return new{items};
    }

    private static object ReadInvoiceCustomer(SqlDataReader r)=>new
    {
        id=r.GetInt64(0),identificacion=r.GetString(1),nombre=r.GetString(2),zeusEstado=r.GetString(3)
    };

    public async Task<object> SearchArticlesAsync(long company,long branch,string? query,CancellationToken ct)
    {
        var term=(query??"").Trim();
        if(branch<=0)throw new ArgumentException("Selecciona la sucursal de la factura.");
        if(term.Length>200)throw new ArgumentException("Busca con un máximo de 200 caracteres.");
        if(term.Length==0)return new{items=Array.Empty<object>(),hasMore=false};
        var words=term.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,$"""
            SELECT u.ArticuloId,u.BodegaActualId AS BodegaId,u.UnidadSerializadaId AS Id,i.Tipo AS [Type],i.Valor AS [Value],
                CAST(CASE WHEN i.Valor COLLATE Latin1_General_100_CI_AI=@Term THEN 1 ELSE 0 END AS bit) AS Exacto
            INTO #Identifiers
            FROM inv.UnidadSerializada u
            JOIN inv.UnidadIdentificador i ON i.EmpresaId=u.EmpresaId AND i.UnidadSerializadaId=u.UnidadSerializadaId
            WHERE u.EmpresaId=@E AND u.Estado='DISPONIBLE' AND u.BodegaActualId IS NOT NULL
                AND CHARINDEX(@Term,i.Valor COLLATE Latin1_General_100_CI_AI)>0;

            SELECT a.ArticuloId,COALESCE(x.Codigo,a.Codigo) AS Codigo,a.Descripcion,x.Presentacion,
                CAST(CASE WHEN EXISTS(
                    SELECT 1 FROM OPENJSON(@Words) word
                    WHERE CHARINDEX(word.[value],CONCAT(a.Codigo,N' ',x.Codigo,N' ',a.Descripcion,N' ',
                        x.Descripcion,N' ',x.Presentacion,N' ',x.CodigoBarras) COLLATE Latin1_General_100_CI_AI)=0
                ) THEN 0 ELSE 1 END AS bit) AS TextoCoincide,
                CASE
                    WHEN @Term COLLATE Latin1_General_100_CI_AI IN (a.Codigo,x.Codigo,x.CodigoBarras) THEN 1
                    WHEN CHARINDEX(@Term,COALESCE(x.Codigo,a.Codigo) COLLATE Latin1_General_100_CI_AI)=1 THEN 2
                    WHEN CHARINDEX(@Term,a.Descripcion COLLATE Latin1_General_100_CI_AI)=1 THEN 3
                    ELSE 5
                END AS Relevancia
            INTO #Catalog
            FROM inv.Articulo a
            LEFT JOIN inv.ArticuloInventarioExterno x ON x.EmpresaId=a.EmpresaId AND x.ArticuloId=a.ArticuloId
            WHERE a.EmpresaId=@E AND a.Activo=1;

            SELECT TOP (@Limit) a.ArticuloId, catalog.Codigo,catalog.Descripcion,a.Tipo,a.ManejaInventario,a.ManejaSerial,a.PorcentajeIvaVenta,
                offer.BodegaId,offer.CodigoBodega,offer.NombreBodega,offer.SucursalId,offer.Disponible,offer.CostoPromedio,
                a.PrecioListaConIva,catalog.Presentacion,ranked.Relevancia
            INTO #Results
            FROM #Catalog catalog
            JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=catalog.ArticuloId
            OUTER APPLY (
                SELECT b.BodegaId,b.CodigoInventarioExterno AS CodigoBodega,b.Nombre AS NombreBodega,b.SucursalId,
                    availability.Disponible,s.CostoPromedio
                FROM inv.Bodega b
                {ActiveBranchWarehouse}
                LEFT JOIN inv.SaldoArticuloBodega s ON s.EmpresaId=a.EmpresaId AND s.ArticuloId=a.ArticuloId AND s.BodegaId=b.BodegaId
                {InventoryAvailability.JoinSql}
                WHERE b.EmpresaId=a.EmpresaId AND b.SucursalId=@Branch AND b.Activa=1
                    AND (a.ManejaInventario=0 OR availability.Disponible>0)
                    AND (catalog.TextoCoincide=1 OR EXISTS(
                        SELECT 1 FROM #Identifiers i WHERE i.ArticuloId=a.ArticuloId AND i.BodegaId=b.BodegaId
                    ))
            ) offer
            CROSS APPLY (
                SELECT COALESCE(MIN(CASE WHEN i.Exacto=1 THEN 0 ELSE 4 END),5) AS Relevancia
                FROM #Identifiers i
                WHERE i.ArticuloId=a.ArticuloId AND (offer.BodegaId IS NULL OR offer.BodegaId=i.BodegaId)
            ) identification
            CROSS APPLY (SELECT CASE WHEN identification.Relevancia<catalog.Relevancia THEN identification.Relevancia ELSE catalog.Relevancia END AS Relevancia) ranked
            WHERE catalog.TextoCoincide=1 OR identification.Relevancia<5
            ORDER BY ranked.Relevancia,CASE WHEN offer.BodegaId IS NULL THEN 1 ELSE 0 END,catalog.Codigo,catalog.Presentacion,a.ArticuloId,offer.CodigoBodega;

            SELECT r.ArticuloId,r.Codigo,r.Descripcion,r.Tipo,r.ManejaInventario,r.ManejaSerial,r.PorcentajeIvaVenta,
                COALESCE(r.BodegaId,other.BodegaId),COALESCE(r.CodigoBodega,other.CodigoInventarioExterno),COALESCE(r.NombreBodega,other.Nombre),
                COALESCE(r.SucursalId,other.SucursalId),COALESCE(r.Disponible,other.Disponible,0),r.CostoPromedio,r.PrecioListaConIva,r.Presentacion,
                CASE WHEN r.BodegaId IS NOT NULL THEN NULL
                    WHEN other.BodegaId IS NOT NULL AND other.SucursalId IS NULL THEN 'BODEGA_SIN_SUCURSAL'
                    WHEN other.BodegaId IS NOT NULL THEN 'OTRA_SUCURSAL'
                    WHEN r.ManejaInventario=0 THEN 'SIN_BODEGA'
                    ELSE 'SIN_EXISTENCIAS' END,
                (SELECT TOP (3) i.Id,i.[Type],i.[Value] FROM #Identifiers i
                    WHERE i.ArticuloId=r.ArticuloId AND i.BodegaId=COALESCE(r.BodegaId,other.BodegaId)
                    ORDER BY i.Exacto DESC,i.[Type],i.[Value] FOR JSON PATH),
                (SELECT CASE WHEN COUNT(DISTINCT i.Id)=1 THEN MAX(i.Id) END FROM #Identifiers i
                    WHERE i.ArticuloId=r.ArticuloId AND i.BodegaId=r.BodegaId AND i.Exacto=1)
            FROM #Results r
            OUTER APPLY (
                SELECT TOP (1) b.BodegaId,b.CodigoInventarioExterno,b.Nombre,branch.SucursalId,availability.Disponible
                FROM inv.Articulo a
                JOIN inv.SaldoArticuloBodega s ON s.EmpresaId=a.EmpresaId AND s.ArticuloId=a.ArticuloId AND s.Existencia>0
                JOIN inv.Bodega b ON b.EmpresaId=s.EmpresaId AND b.BodegaId=s.BodegaId AND b.Activa=1
                {InventoryWarehouseLink}
                LEFT JOIN core.Sucursal branch ON branch.EmpresaId=b.EmpresaId AND branch.SucursalId=b.SucursalId AND branch.Activa=1
                {InventoryAvailability.JoinSql}
                WHERE r.BodegaId IS NULL AND a.EmpresaId=@E AND a.ArticuloId=r.ArticuloId
                    AND (branch.SucursalId IS NULL OR branch.SucursalId<>@Branch) AND availability.Disponible>0
                ORDER BY CASE WHEN EXISTS(
                    SELECT 1 FROM #Identifiers i WHERE i.ArticuloId=a.ArticuloId AND i.BodegaId=b.BodegaId
                ) THEN 0 ELSE 1 END,b.CodigoInventarioExterno
            ) other
            ORDER BY r.Relevancia,CASE WHEN r.BodegaId IS NULL THEN 1 ELSE 0 END,r.Codigo,r.Presentacion,r.ArticuloId,r.CodigoBodega;
            """,company);
        q.Parameters.Add("@Branch",SqlDbType.BigInt).Value=branch;
        q.Parameters.Add("@Term",SqlDbType.NVarChar,200).Value=term;
        q.Parameters.Add("@Words",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(words);
        q.Parameters.Add("@Limit",SqlDbType.Int).Value=CatalogSearchLimit+1;
        var items=new List<object>();
        await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))
        {
            if(items.Count==CatalogSearchLimit)return new{items,hasMore=true};
            var article=ReadCatalogArticle(r);
            var matches=r.IsDBNull(16)?[]:JsonSerializer.Deserialize<CatalogIdentifier[]>(r.GetString(16))??[];
            items.Add(new{article,matches,exactSerialId=ReadNullableLong(r,17)});
        }
        return new{items,hasMore=false};
    }

    public async Task<object> ArticleDetailsAsync(long company,long branch,SalesCatalogPlacement[] requested,CancellationToken ct)
    {
        if(branch<=0)throw new ArgumentException("Selecciona la sucursal de la factura.");
        var articles=new List<CatalogArticle>();
        var serials=new List<object>();
        if(requested.Length==0)return new{articulos=articles,seriales=serials};
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,$"""
            SELECT DISTINCT ArticuloId,BodegaId INTO #Requested
            FROM OPENJSON(@Placements) WITH(ArticuloId bigint,BodegaId bigint);

            SELECT a.ArticuloId,COALESCE(x.Codigo,a.Codigo),a.Descripcion,a.Tipo,a.ManejaInventario,a.ManejaSerial,a.PorcentajeIvaVenta,
                b.BodegaId,b.CodigoInventarioExterno,b.Nombre,b.SucursalId,availability.Disponible,s.CostoPromedio,
                a.PrecioListaConIva,x.Presentacion,CAST(NULL AS varchar(25))
            FROM #Requested pick
            JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=pick.ArticuloId AND a.Activo=1
            JOIN inv.Bodega b ON b.EmpresaId=@E AND b.BodegaId=pick.BodegaId AND b.SucursalId=@Branch AND b.Activa=1
            {ActiveBranchWarehouse}
            LEFT JOIN inv.ArticuloInventarioExterno x ON x.EmpresaId=a.EmpresaId AND x.ArticuloId=a.ArticuloId
            LEFT JOIN inv.SaldoArticuloBodega s ON s.EmpresaId=a.EmpresaId AND s.ArticuloId=a.ArticuloId AND s.BodegaId=b.BodegaId
            {InventoryAvailability.JoinSql};

            SELECT u.UnidadSerializadaId,u.ArticuloId,u.BodegaActualId,u.Estado,ui.Tipo,ui.Valor
            FROM #Requested pick
            JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=pick.ArticuloId AND a.Activo=1 AND a.ManejaSerial=1
            JOIN inv.Bodega b ON b.EmpresaId=@E AND b.BodegaId=pick.BodegaId AND b.SucursalId=@Branch AND b.Activa=1
            {ActiveBranchWarehouse}
            JOIN inv.UnidadSerializada u ON u.EmpresaId=@E AND u.ArticuloId=pick.ArticuloId AND u.BodegaActualId=pick.BodegaId AND u.Estado='DISPONIBLE'
            LEFT JOIN inv.UnidadIdentificador ui ON ui.EmpresaId=u.EmpresaId AND ui.UnidadSerializadaId=u.UnidadSerializadaId;
            """,company);
        q.Parameters.Add("@Branch",SqlDbType.BigInt).Value=branch;
        q.Parameters.Add("@Placements",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(requested);
        await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))articles.Add(ReadCatalogArticle(r));
        await r.NextResultAsync(ct);
        while(await r.ReadAsync(ct))serials.Add(ReadCatalogSerial(r));
        return new{articulos=articles,seriales=serials};
    }

    private static CatalogArticle ReadCatalogArticle(SqlDataReader r)=>new(
        r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetBoolean(4),r.GetBoolean(5),
        ReadNullableDecimal(r,6),ReadNullableLong(r,7),ReadNullableString(r,8),ReadNullableString(r,9),ReadNullableLong(r,10),
        r.GetDecimal(11),ReadNullableDecimal(r,12),ReadNullableDecimal(r,13),ReadNullableString(r,14),ReadNullableString(r,15));
    private static long? ReadNullableLong(SqlDataReader r,int i)=>r.IsDBNull(i)?null:r.GetInt64(i);
    private static string? ReadNullableString(SqlDataReader r,int i)=>r.IsDBNull(i)?null:r.GetString(i);
    private static decimal? ReadNullableDecimal(SqlDataReader r,int i)=>r.IsDBNull(i)?null:r.GetDecimal(i);
    private static object ReadCatalogSerial(SqlDataReader r)=>new
    {
        id=r.GetInt64(0),articuloId=r.GetInt64(1),bodegaId=r.GetInt64(2),estado=r.GetString(3),
        tipo=ReadNullableString(r,4),valor=ReadNullableString(r,5)
    };
}
