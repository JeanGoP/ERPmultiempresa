using System.Data;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Security;

namespace NexoERP.Api.Inventory;

public sealed record ConsolidatedInventoryTotals(long Referencias,long Bodegas,decimal Existencia,decimal Valor,long Filas);
public sealed record ConsolidatedInventoryQuality(long SinTipo,long SinMarca,long OrigenPorRevisar);
public sealed record ConsolidatedInventoryWarehouse(long BodegaId,string Codigo,string Nombre,decimal Existencia,decimal Valor,long Referencias);
public sealed record ConsolidatedInventoryRow(long BodegaId,string BodegaCodigo,string Bodega,long ArticuloId,string Referencia,
    string TipoInventario,string Marca,string Producto,long ProveedorId,string ProveedorNit,string Proveedor,string EstadoOrigen,decimal Existencia,decimal Valor);
public sealed record ConsolidatedInventoryResult(ConsolidatedInventoryTotals Resumen,ConsolidatedInventoryQuality Calidad,
    List<ConsolidatedInventoryWarehouse> Bodegas,List<ConsolidatedInventoryRow> Filas,int Pagina,int TamanoPagina,int TotalPaginas,DateTime GeneradoEnUtc);

// Saldos operativos de Nexo. No consulta ni contabiliza en Zeus.
public sealed class ConsolidatedInventoryReport(TenantConnectionFactory connections)
{
    public const string Permission="INVENTARIO.CONSOLIDADO.CONSULTAR";
    public const int PageSize=50,ExportLimit=50000;
    public static void Validate(long? warehouse,string type,long? brand,long? supplier,string search,int page)
    {
        if(warehouse is <=0||brand is 0 or <-1||supplier is 0 or <-2||page<1||search.Length>100||search.Any(char.IsControl)
            ||!new[]{"","MOTO_ELECTRO","SIN_CLASIFICAR","MOTO","ELECTRO","REPUESTO","OTRO"}.Contains(type))
            throw new ArgumentException("Selecciona filtros válidos del inventario de esta empresa.");
    }
    public async Task<ConsolidatedInventoryResult> GetAsync(long company,long? warehouse,string? type,long? brand,long? supplier,string? search,int page,bool export,CancellationToken ct)
    {
        type=(type??"").Trim();search=(search??"").Trim();Validate(warehouse,type,brand,supplier,search,page);
        await using var connection=await connections.OpenAsync(company,false,ct);
        await using var command=connection.CreateCommand();command.CommandTimeout=90;command.CommandText=QuerySql;
        command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;
        command.Parameters.Add("@Bodega",SqlDbType.BigInt).Value=(object?)warehouse??DBNull.Value;
        command.Parameters.Add("@Tipo",SqlDbType.VarChar,20).Value=type;
        command.Parameters.Add("@Marca",SqlDbType.BigInt).Value=(object?)brand??DBNull.Value;
        command.Parameters.Add("@Proveedor",SqlDbType.BigInt).Value=(object?)supplier??DBNull.Value;
        command.Parameters.Add("@Q",SqlDbType.NVarChar,400).Value=EscapeLike(search);
        command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;command.Parameters.Add("@Tamano",SqlDbType.Int).Value=PageSize;
        command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;command.Parameters.Add("@Limite",SqlDbType.Int).Value=ExportLimit;
        await using var reader=await command.ExecuteReaderAsync(ct);await reader.ReadAsync(ct);
        var totals=new ConsolidatedInventoryTotals(reader.GetInt64(0),reader.GetInt64(1),reader.GetDecimal(2),reader.GetDecimal(3),reader.GetInt64(4));
        var quality=new ConsolidatedInventoryQuality(reader.GetInt64(5),reader.GetInt64(6),reader.GetInt64(7));
        var actual=reader.GetInt32(8);var pages=reader.GetInt32(9);
        if(export&&totals.Filas>ExportLimit)throw new ArgumentException($"La consulta supera {ExportLimit:N0} filas. Filtra por bodega, tipo, marca o proveedor para exportarla completa.");
        var warehouses=new List<ConsolidatedInventoryWarehouse>();var rows=new List<ConsolidatedInventoryRow>();
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))warehouses.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),reader.GetDecimal(3),reader.GetDecimal(4),reader.GetInt64(5)));
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))rows.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),reader.GetInt64(3),reader.GetString(4),reader.GetString(5),
            reader.GetString(6),reader.GetString(7),reader.GetInt64(8),reader.GetString(9),reader.GetString(10),reader.GetString(11),reader.GetDecimal(12),reader.GetDecimal(13)));
        return new(totals,quality,warehouses,rows,actual,export?rows.Count:PageSize,pages,DateTime.UtcNow);
    }

    internal static string EscapeLike(string value)=>value.Replace("[","[[]",StringComparison.Ordinal).Replace("%","[%]",StringComparison.Ordinal).Replace("_","[_]",StringComparison.Ordinal);
    public async Task<object> LookupAsync(long company,string kind,string? query,CancellationToken ct)
    {
        query=(query??"").Trim();if(query.Length>100||query.Any(char.IsControl))throw new ArgumentException("La búsqueda admite hasta 100 caracteres.");
        var catalog=kind switch
        {
            "sucursal"=>"SELECT SucursalId Id,Codigo,Nombre FROM inv.vPuntoVentaBodega WHERE EmpresaId=@E AND Activa=1 UNION ALL SELECT CONVERT(bigint,-1),N'',N'Sin bodega'",
            "bodega"=>"SELECT BodegaId Id,Codigo,Nombre FROM inv.vPuntoVentaBodega WHERE EmpresaId=@E AND Activa=1",
            "marca"=>"SELECT MarcaId Id,CONVERT(nvarchar(30),'') Codigo,Nombre FROM inv.Marca WHERE EmpresaId=@E UNION ALL SELECT CONVERT(bigint,-1),N'',N'Sin marca'",
            "proveedor"=>"SELECT TerceroId Id,NumeroIdentificacion Codigo,RazonSocial Nombre FROM ter.Tercero t WHERE EmpresaId=@E AND (EsProveedor=1 OR EXISTS(SELECT 1 FROM inv.RecepcionMercancia r WHERE r.EmpresaId=@E AND r.TerceroId=t.TerceroId)) UNION ALL SELECT CONVERT(bigint,-1),N'',N'Proveedor no identificado' UNION ALL SELECT CONVERT(bigint,-2),N'',N'Origen por revisar'",
            _=>throw new ArgumentException("Catálogo de inventario no válido.")
        };
        await using var connection=await connections.OpenAsync(company,false,ct);await using var command=connection.CreateCommand();
        command.CommandText="WITH Catalogo AS ("+catalog+") SELECT TOP(12) Id,Codigo,Nombre FROM Catalogo c WHERE @Q<>'' AND NOT EXISTS(SELECT 1 FROM STRING_SPLIT(@Q,' ') s WHERE s.value<>'' AND CONCAT(c.Codigo,' ',c.Nombre) COLLATE Latin1_General_100_CI_AI NOT LIKE '%'+s.value+'%' COLLATE Latin1_General_100_CI_AI) ORDER BY CASE WHEN Codigo=@Q THEN 0 ELSE 1 END,Nombre,Id;";
        command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;command.Parameters.Add("@Q",SqlDbType.NVarChar,400).Value=EscapeLike(query);
        var items=new List<object>();await using var reader=await command.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))items.Add(new{valor=reader.GetInt64(0).ToString(System.Globalization.CultureInfo.InvariantCulture),codigo=reader.GetString(1),nombre=reader.GetString(2)});
        return new{items};
    }

    internal const string QuerySql="""
        SET NOCOUNT ON;
        SELECT s.BodegaId,COALESCE(p.Codigo,b.Codigo) BodegaCodigo,COALESCE(p.Nombre,b.Nombre) Bodega,s.ArticuloId,a.Codigo Referencia,a.Descripcion Producto,a.TipoInventario,
          COALESCE(m.MarcaId,reconocida.MarcaId,CONVERT(bigint,-1)) MarcaId,COALESCE(m.Nombre,reconocida.Nombre,N'Sin marca') Marca,
          s.Existencia,CONVERT(decimal(28,4),s.ValorTotal) Valor
        INTO #NexoBase FROM inv.SaldoArticuloBodega s
        JOIN inv.Bodega b ON b.EmpresaId=@E AND b.BodegaId=s.BodegaId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.BodegaId=s.BodegaId
        JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=s.ArticuloId
        LEFT JOIN inv.Marca m ON m.EmpresaId=@E AND m.MarcaId=a.MarcaId
        OUTER APPLY inv.fn_MarcaPorReferenciaDescripcion(@E,a.Codigo,a.Descripcion) catalogo
        LEFT JOIN inv.Marca reconocida ON reconocida.EmpresaId=@E AND reconocida.Nombre=catalogo.Marca
        WHERE s.EmpresaId=@E AND (s.Existencia<>0 OR s.ValorTotal<>0) AND (@Bodega IS NULL OR s.BodegaId=@Bodega);

        SELECT s.BodegaId,s.ArticuloId,COALESCE(t.TerceroId,CONVERT(bigint,-1)) ProveedorId,
          COALESCE(t.NumeroIdentificacion,N'') ProveedorNit,COALESCE(t.RazonSocial,N'Proveedor no identificado') Proveedor,SUM(s.CantidadDisponible) Existencia
        INTO #NexoOrigen FROM inv.SaldoOrigenBodega s
        JOIN #NexoBase b ON b.BodegaId=s.BodegaId AND b.ArticuloId=s.ArticuloId
        JOIN inv.OrigenInventario o ON o.EmpresaId=@E AND o.OrigenInventarioId=s.OrigenInventarioId AND o.ArticuloId=s.ArticuloId
        LEFT JOIN inv.RecepcionMercanciaLinea l ON l.EmpresaId=@E AND l.RecepcionMercanciaLineaId=o.RecepcionMercanciaLineaId AND l.ArticuloId=s.ArticuloId
        LEFT JOIN inv.RecepcionMercancia r ON r.EmpresaId=@E AND r.RecepcionMercanciaId=l.RecepcionMercanciaId
        LEFT JOIN ter.Tercero t ON t.EmpresaId=@E AND t.TerceroId=r.TerceroId
        WHERE s.EmpresaId=@E AND s.CantidadDisponible>0
        GROUP BY s.BodegaId,s.ArticuloId,t.TerceroId,t.NumeroIdentificacion,t.RazonSocial;
        SELECT BodegaId,ArticuloId,SUM(Existencia) Existencia INTO #NexoOrigenTotal FROM #NexoOrigen GROUP BY BodegaId,ArticuloId;

        -- Sólo se desglosa proveedor cuando las capas actuales reconcilian con el saldo físico.
        -- Multiplicar primero conserva precisión; truncar evita sobreasignar antes de sumar el residuo.
        WITH Reparto AS (
          SELECT b.*,o.ProveedorId,o.ProveedorNit,o.Proveedor,o.Existencia Cantidad,N'IDENTIFICADO' EstadoOrigen,
            CONVERT(decimal(28,4),ROUND((b.Valor*o.Existencia)/NULLIF(b.Existencia,0),4,1)) ValorProveedor
          FROM #NexoBase b JOIN #NexoOrigenTotal t ON t.BodegaId=b.BodegaId AND t.ArticuloId=b.ArticuloId AND t.Existencia=b.Existencia AND b.Existencia>0
          JOIN #NexoOrigen o ON o.BodegaId=b.BodegaId AND o.ArticuloId=b.ArticuloId
          UNION ALL
          SELECT b.*,CONVERT(bigint,-2),N'',N'Origen por revisar',b.Existencia,N'POR_REVISAR',b.Valor
          FROM #NexoBase b LEFT JOIN #NexoOrigenTotal t ON t.BodegaId=b.BodegaId AND t.ArticuloId=b.ArticuloId
          WHERE b.Existencia<=0 OR t.Existencia IS NULL OR t.Existencia<>b.Existencia
        ),Redondeo AS (
          SELECT *,ROW_NUMBER() OVER(PARTITION BY BodegaId,ArticuloId ORDER BY ProveedorId) FilaProveedor,
            SUM(ValorProveedor) OVER(PARTITION BY BodegaId,ArticuloId) ValorAsignado FROM Reparto
        )
        SELECT BodegaId,BodegaCodigo,Bodega,ArticuloId,Referencia,Producto,TipoInventario,MarcaId,Marca,ProveedorId,ProveedorNit,Proveedor,
          CASE WHEN ProveedorId=-1 THEN N'NO_IDENTIFICADO' ELSE EstadoOrigen END EstadoOrigen,Cantidad Existencia,
          CONVERT(decimal(28,4),ValorProveedor+CASE WHEN FilaProveedor=1 THEN Valor-ValorAsignado ELSE 0 END) Valor
        INTO #NexoDetalle FROM Redondeo;

        SELECT * INTO #NexoFiltrado FROM #NexoDetalle d
        WHERE (@Tipo='' OR d.TipoInventario=@Tipo OR (@Tipo='MOTO_ELECTRO' AND d.TipoInventario IN('MOTO','ELECTRO')))
          AND (@Marca IS NULL OR d.MarcaId=@Marca) AND (@Proveedor IS NULL OR d.ProveedorId=@Proveedor)
          AND NOT EXISTS(SELECT 1 FROM STRING_SPLIT(@Q,' ') s WHERE s.value<>'' AND CONCAT(d.Referencia,' ',d.Producto,' ',d.Marca,' ',d.ProveedorNit,' ',d.Proveedor) COLLATE Latin1_General_100_CI_AI NOT LIKE '%'+s.value+'%' COLLATE Latin1_General_100_CI_AI);
        DECLARE @Cantidad bigint=(SELECT COUNT_BIG(*) FROM #NexoFiltrado);
        DECLARE @Paginas int=CASE WHEN @Cantidad=0 THEN 1 ELSE CONVERT(int,CEILING(CONVERT(decimal(20,2),@Cantidad)/@Tamano)) END;
        DECLARE @Actual int=CASE WHEN @Pagina>@Paginas THEN @Paginas ELSE @Pagina END;
        SELECT COUNT_BIG(DISTINCT ArticuloId),COUNT_BIG(DISTINCT BodegaId),COALESCE(SUM(Existencia),0),COALESCE(SUM(Valor),0),@Cantidad,
          (SELECT COUNT_BIG(DISTINCT ArticuloId) FROM #NexoBase WHERE TipoInventario='SIN_CLASIFICAR'),
          (SELECT COUNT_BIG(DISTINCT ArticuloId) FROM #NexoBase WHERE MarcaId=-1),
          (SELECT COUNT_BIG(*) FROM #NexoFiltrado WHERE EstadoOrigen='POR_REVISAR'),@Actual,@Paginas FROM #NexoFiltrado;
        SELECT BodegaId,BodegaCodigo,Bodega,SUM(Existencia),SUM(Valor),COUNT_BIG(DISTINCT ArticuloId)
          FROM #NexoFiltrado GROUP BY BodegaId,BodegaCodigo,Bodega ORDER BY BodegaCodigo,BodegaId;
        WITH Ordenado AS (
          SELECT *,ROW_NUMBER() OVER(ORDER BY BodegaCodigo,BodegaId,Producto,ArticuloId,ProveedorId) Fila FROM #NexoFiltrado
        )
        SELECT BodegaId,BodegaCodigo,Bodega,ArticuloId,Referencia,TipoInventario,Marca,Producto,ProveedorId,ProveedorNit,Proveedor,EstadoOrigen,Existencia,Valor
          FROM Ordenado WHERE (@Exportar=1 AND @Cantidad<=@Limite) OR (@Exportar=0 AND Fila>CONVERT(bigint,(@Actual-1))*@Tamano AND Fila<=CONVERT(bigint,@Actual)*@Tamano) ORDER BY Fila;
        DROP TABLE #NexoFiltrado,#NexoDetalle,#NexoOrigenTotal,#NexoOrigen,#NexoBase;
        """;
}

public static class ConsolidatedInventoryModule
{
    public static void MapConsolidatedInventory(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{empresaId:long}/inventory/consolidated",async(long empresaId,long? bodega,string? tipo,long? marca,long? proveedor,string? q,int? pagina,bool? exportar,ConsolidatedInventoryReport reports,CancellationToken ct)=>
        {
            try{return Results.Ok(await reports.GetAsync(empresaId,bodega,tipo,marca,proveedor,q,pagina??1,exportar??false,ct));}
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo consultar el inventario consolidado en Nexo. Vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(ConsolidatedInventoryReport.Permission);
        app.MapGet("/api/v1/companies/{empresaId:long}/inventory/consolidated/lookups/{tipo}",async(long empresaId,string tipo,string? q,ConsolidatedInventoryReport reports,CancellationToken ct)=>
        {
            try{return Results.Ok(await reports.LookupAsync(empresaId,tipo,q,ct));}
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo buscar en los maestros de Nexo. Vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(ConsolidatedInventoryReport.Permission);
    }
}
