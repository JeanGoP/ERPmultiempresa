using System.Data;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Security;

namespace NexoERP.Api.Inventory;

public sealed record SalesProfitabilityValues(decimal Unidades,decimal VentaSinIva,decimal Iva,decimal VentaConIva,decimal Costo,
    decimal? BrutoConIva,decimal? DescuentoConIva,decimal DescuentoConocido,long LineasSinDescuento)
{
    public decimal Utilidad=>VentaSinIva-Costo;
    public decimal? Margen=>VentaSinIva==0?null:decimal.Round(Utilidad/VentaSinIva*100,4);
}
public sealed record SalesProfitabilityRow(long FacturaId,string Factura,DateOnly Fecha,long SucursalId,string SucursalCodigo,string Sucursal,
    string Nit,string Cliente,string Modalidad,string Productos,bool BajaUtilidad,SalesProfitabilityValues Valores);
public sealed record SalesProfitabilityResult(DateOnly Desde,DateOnly Hasta,string Moneda,string Vista,decimal MargenMinimo,
    SalesProfitabilityValues Resumen,long Facturas,long FacturasBase,long FacturasBajaUtilidad,long FacturasSinBase,long FacturasCostoCero,
    List<SalesProfitabilityRow> Filas,int Pagina,int TamanoPagina,int TotalPaginas,DateTime GeneradoEnUtc);

public sealed class SalesProfitabilityReport(TenantConnectionFactory connections)
{
    public const string Permission="INFORMES.VENTAS.CONSULTAR";
    public const int PageSize=50,ExportLimit=50000;
    public static void Validate(DateOnly from,DateOnly to,long? point,string payment,string search,string view,decimal minimum,int page)
    {
        CommercialStatisticsReport.Validate(from,to,point,"",null,payment,search,page);
        if(view is not("TODAS" or "BAJA")||minimum is <0 or >100||decimal.Round(minimum,2)!=minimum)
            throw new ArgumentException("Selecciona todas las ventas o baja utilidad y un margen mínimo entre 0 y 100 %, con hasta dos decimales.");
    }
    private static SalesProfitabilityValues Values(SqlDataReader r,int at)=>new(r.GetDecimal(at),r.GetDecimal(at+1),r.GetDecimal(at+2),r.GetDecimal(at+3),r.GetDecimal(at+4),r.IsDBNull(at+5)?null:r.GetDecimal(at+5),r.IsDBNull(at+6)?null:r.GetDecimal(at+6),r.GetDecimal(at+7),r.GetInt64(at+8));
    public async Task<SalesProfitabilityResult> GetAsync(long company,DateOnly from,DateOnly to,long? point,string? payment,string? search,string? view,decimal minimum,int page,bool export,CancellationToken ct)
    {
        payment=(payment??"").Trim();search=(search??"").Trim();view=(view??"TODAS").Trim();Validate(from,to,point,payment,search,view,minimum,page);
        await using var connection=await connections.OpenAsync(company,false,ct);await using var command=connection.CreateCommand();command.CommandText=QuerySql;command.CommandTimeout=90;
        command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;command.Parameters.Add("@Desde",SqlDbType.Date).Value=from.ToDateTime(TimeOnly.MinValue);command.Parameters.Add("@Hasta",SqlDbType.Date).Value=to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Sucursal",SqlDbType.BigInt).Value=(object?)point??DBNull.Value;command.Parameters.Add("@Modalidad",SqlDbType.VarChar,12).Value=payment;command.Parameters.Add("@Q",SqlDbType.NVarChar,400).Value=ConsolidatedInventoryReport.EscapeLike(search);
        command.Parameters.Add("@Vista",SqlDbType.VarChar,10).Value=view;var threshold=command.Parameters.Add("@Margen",SqlDbType.Decimal);threshold.Precision=9;threshold.Scale=4;threshold.Value=minimum;
        command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;command.Parameters.Add("@Tamano",SqlDbType.Int).Value=PageSize;command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;command.Parameters.Add("@Limite",SqlDbType.Int).Value=ExportLimit;
        await using var reader=await command.ExecuteReaderAsync(ct);await reader.ReadAsync(ct);var totals=Values(reader,0);var count=reader.GetInt64(9);var baseCount=reader.GetInt64(10);var lowCount=reader.GetInt64(11);var zeroBase=reader.GetInt64(12);var zeroCost=reader.GetInt64(13);var actual=reader.GetInt32(14);var pages=reader.GetInt32(15);var currency=reader.GetString(16).Trim();
        if(export&&count>ExportLimit)throw new ArgumentException($"La consulta supera {ExportLimit:N0} facturas. Reduce el período o filtra por bodega para exportarla completa.");
        var rows=new List<SalesProfitabilityRow>();await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))rows.Add(new(reader.GetInt64(0),reader.GetString(1),DateOnly.FromDateTime(reader.GetDateTime(2)),reader.GetInt64(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetString(7),reader.GetString(8),reader.GetString(9),reader.GetBoolean(19),Values(reader,10)));
        return new(from,to,currency,view,minimum,totals,count,baseCount,lowCount,zeroBase,zeroCost,rows,actual,export?rows.Count:PageSize,pages,DateTime.UtcNow);
    }

    internal const string QuerySql="""
        SET NOCOUNT ON;
        DECLARE @Moneda char(3)=(SELECT MonedaFuncional FROM core.Empresa WHERE EmpresaId=@E);
        -- El orden y conteo incluyen servicios: Contenido.Lineas conserva todas las líneas originales.
        WITH Lineas AS (
          SELECT f.Numero,f.FechaContable,f.SucursalId,f.ClienteId,f.Total,f.AnticipoAplicado,f.Contenido,l.*,
            ROW_NUMBER() OVER(PARTITION BY l.FacturaVentaId ORDER BY l.FacturaVentaLineaId)-1 Posicion,
            COUNT_BIG(*) OVER(PARTITION BY l.FacturaVentaId) TotalLineas
          FROM ven.FacturaVenta f JOIN ven.FacturaVentaLinea l ON l.EmpresaId=@E AND l.FacturaVentaId=f.FacturaVentaId
          WHERE f.EmpresaId=@E AND f.FechaContable BETWEEN @Desde AND @Hasta
        )
        SELECT l.FacturaVentaId,l.Numero,l.FechaContable,COALESCE(p.SucursalId,l.SucursalId) SucursalId,
          COALESCE(p.Codigo,s.Codigo) SucursalCodigo,COALESCE(p.Nombre,s.Nombre) Sucursal,t.NumeroIdentificacion Nit,t.RazonSocial Cliente,
          CASE WHEN l.Total>l.AnticipoAplicado THEN 'CREDITO' ELSE 'CONTADO' END Modalidad,a.Codigo Referencia,a.Descripcion Producto,
          l.Cantidad,l.Base,l.Iva,l.Costo,CONVERT(decimal(28,2),l.Base+l.Iva) VentaConIva,
          CASE WHEN validacion.Ok=1 THEN CONVERT(decimal(28,2),COALESCE(ROUND(l.Cantidad*datos.PrecioBase,2),l.Base+l.Iva)) ELSE NULL END BrutoConIva
        INTO #NexoVentaLineas FROM Lineas l JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=l.ArticuloId AND a.ManejaInventario=1
        JOIN core.Sucursal s ON s.EmpresaId=@E AND s.SucursalId=l.SucursalId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.BodegaId=l.BodegaId
        JOIN ter.Tercero t ON t.EmpresaId=@E AND t.TerceroId=l.ClienteId
        OUTER APPLY (
          SELECT COUNT_BIG(*) Coincidencias,MIN(j.[type]) TipoJson,
            MAX(JSON_VALUE(CASE WHEN j.[type]=5 THEN j.[value] ELSE N'{}' END,'$.ArticuloId')) Articulo,
            MAX(JSON_VALUE(CASE WHEN j.[type]=5 THEN j.[value] ELSE N'{}' END,'$.BodegaId')) Bodega,
            MAX(JSON_VALUE(CASE WHEN j.[type]=5 THEN j.[value] ELSE N'{}' END,'$.Cantidad')) Cantidad,
            MAX(JSON_VALUE(CASE WHEN j.[type]=5 THEN j.[value] ELSE N'{}' END,'$.PrecioUnitarioConIva')) PrecioFinal,
            MAX(JSON_VALUE(CASE WHEN j.[type]=5 THEN j.[value] ELSE N'{}' END,'$.PrecioBaseConIva')) PrecioBase,
            MAX(JSON_VALUE(CASE WHEN j.[type]=5 THEN j.[value] ELSE N'{}' END,'$.DescuentoPorcentaje')) Porcentaje
          FROM OPENJSON(l.Contenido,'$.Lineas') j WHERE TRY_CONVERT(bigint,j.[key])=l.Posicion
        ) original
        OUTER APPLY(SELECT COUNT_BIG(*) Total FROM OPENJSON(l.Contenido,'$.Lineas')) conteo
        CROSS APPLY(SELECT TRY_CONVERT(bigint,original.Articulo) ArticuloId,TRY_CONVERT(bigint,original.Bodega) BodegaId,
          TRY_CONVERT(decimal(28,8),original.Cantidad) Cantidad,TRY_CONVERT(decimal(28,8),original.PrecioFinal) PrecioFinal,
          TRY_CONVERT(decimal(28,8),original.PrecioBase) PrecioBase,TRY_CONVERT(decimal(28,8),original.Porcentaje) Porcentaje) datos
        CROSS APPLY(SELECT CASE WHEN original.Coincidencias=1 AND original.TipoJson=5 AND conteo.Total=l.TotalLineas
          AND LEFT(LTRIM(JSON_QUERY(l.Contenido,'$.Lineas')),1)='[' AND datos.ArticuloId=l.ArticuloId AND datos.BodegaId=l.BodegaId
          AND datos.Cantidad=l.Cantidad AND datos.PrecioFinal=l.PrecioConIva AND datos.Porcentaje>=0 AND datos.Porcentaje<100
          AND ROUND(datos.Porcentaje,2)=datos.Porcentaje AND ROUND(datos.PrecioFinal,2)=datos.PrecioFinal
          AND ((original.PrecioBase IS NULL AND datos.Porcentaje=0) OR (TRY_CONVERT(decimal(18,2),original.PrecioBase) IS NOT NULL AND ROUND(datos.PrecioBase,2)=datos.PrecioBase AND datos.PrecioBase>=datos.PrecioFinal AND ROUND(datos.PrecioBase*(1-datos.Porcentaje/100),2)=l.PrecioConIva))
          AND (datos.PrecioBase IS NULL OR ROUND(datos.PrecioBase*l.Cantidad,2)>=l.Base+l.Iva) THEN 1 ELSE 0 END Ok) validacion
        -- Filtrar después de calcular el ordinal evita alterar el vínculo con las líneas de Contenido.
        WHERE @Sucursal IS NULL OR COALESCE(p.SucursalId,l.SucursalId)=@Sucursal;

        -- Las facturas históricas de varias bodegas conservan una sola fila y un solo margen en el consolidado.
        SELECT FacturaVentaId,Numero,FechaContable,
          CASE WHEN MIN(SucursalId)=MAX(SucursalId) THEN MIN(SucursalId) ELSE CONVERT(bigint,0) END SucursalId,
          CASE WHEN MIN(SucursalId)=MAX(SucursalId) THEN MIN(SucursalCodigo) ELSE N'—' END SucursalCodigo,
          CASE WHEN MIN(SucursalId)=MAX(SucursalId) THEN MIN(Sucursal) ELSE N'Varias bodegas' END Sucursal,Nit,Cliente,Modalidad,
          STRING_AGG(CONVERT(nvarchar(max),Referencia+N' · '+Producto),N', ') Productos,
          SUM(Cantidad) Unidades,CONVERT(decimal(28,2),SUM(Base)) VentaSinIva,CONVERT(decimal(28,2),SUM(Iva)) Iva,CONVERT(decimal(28,2),SUM(VentaConIva)) VentaConIva,CONVERT(decimal(28,2),SUM(Costo)) Costo,
          CASE WHEN COUNT_BIG(BrutoConIva)=COUNT_BIG(*) THEN SUM(BrutoConIva) ELSE NULL END BrutoConIva,
          CASE WHEN COUNT_BIG(BrutoConIva)=COUNT_BIG(*) THEN SUM(BrutoConIva-VentaConIva) ELSE NULL END DescuentoConIva,
          COALESCE(SUM(BrutoConIva-VentaConIva),0) DescuentoConocido,COUNT_BIG(*)-COUNT_BIG(BrutoConIva) LineasSinDescuento
        INTO #NexoVentaFacturas FROM #NexoVentaLineas
        GROUP BY FacturaVentaId,Numero,FechaContable,Nit,Cliente,Modalidad;
        -- Buscar un artículo selecciona la factura completa. El umbral se aplica al margen de la factura, sin redondear.
        SELECT * INTO #NexoVentaFiltro FROM #NexoVentaFacturas f
        WHERE (@Modalidad='' OR Modalidad=@Modalidad) AND NOT EXISTS(SELECT 1 FROM STRING_SPLIT(@Q,' ') token
          WHERE token.value<>'' AND CONCAT(Numero,' ',Nit,' ',Cliente,' ',Productos) COLLATE Latin1_General_100_CI_AI NOT LIKE '%'+token.value+'%' COLLATE Latin1_General_100_CI_AI);
        DECLARE @BaseCount bigint=(SELECT COUNT_BIG(*) FROM #NexoVentaFiltro);
        DECLARE @Bajas bigint=(SELECT COUNT_BIG(*) FROM #NexoVentaFiltro WHERE VentaSinIva>0 AND (VentaSinIva-Costo)*100<@Margen*VentaSinIva);
        SELECT * INTO #NexoVentaSeleccion FROM #NexoVentaFiltro WHERE @Vista='TODAS' OR VentaSinIva>0 AND (VentaSinIva-Costo)*100<@Margen*VentaSinIva;
        DECLARE @Cantidad bigint=(SELECT COUNT_BIG(*) FROM #NexoVentaSeleccion);
        DECLARE @Paginas int=CASE WHEN @Cantidad=0 THEN 1 ELSE CONVERT(int,CEILING(CONVERT(decimal(20,2),@Cantidad)/@Tamano)) END;
        DECLARE @Actual int=CASE WHEN @Pagina>@Paginas THEN @Paginas ELSE @Pagina END;
        SELECT COALESCE(SUM(Unidades),0),COALESCE(SUM(VentaSinIva),0),COALESCE(SUM(Iva),0),COALESCE(SUM(VentaConIva),0),COALESCE(SUM(Costo),0),
          CASE WHEN COALESCE(SUM(LineasSinDescuento),0)=0 THEN COALESCE(SUM(BrutoConIva),0) ELSE NULL END,
          CASE WHEN COALESCE(SUM(LineasSinDescuento),0)=0 THEN COALESCE(SUM(DescuentoConIva),0) ELSE NULL END,
          COALESCE(SUM(DescuentoConocido),0),COALESCE(SUM(LineasSinDescuento),0),@Cantidad,@BaseCount,@Bajas,
          COUNT_BIG(CASE WHEN VentaSinIva=0 THEN 1 END),COUNT_BIG(CASE WHEN Costo=0 THEN 1 END),@Actual,@Paginas,@Moneda FROM #NexoVentaSeleccion;
        WITH Ordenado AS(SELECT *,ROW_NUMBER() OVER(ORDER BY FechaContable DESC,Numero,FacturaVentaId) Fila FROM #NexoVentaSeleccion)
        SELECT FacturaVentaId,Numero,FechaContable,SucursalId,SucursalCodigo,Sucursal,Nit,Cliente,Modalidad,Productos,Unidades,VentaSinIva,Iva,VentaConIva,Costo,BrutoConIva,DescuentoConIva,DescuentoConocido,LineasSinDescuento,
          CONVERT(bit,CASE WHEN VentaSinIva>0 AND (VentaSinIva-Costo)*100<@Margen*VentaSinIva THEN 1 ELSE 0 END) BajaUtilidad
        FROM Ordenado WHERE (@Exportar=1 AND @Cantidad<=@Limite) OR (@Exportar=0 AND Fila>CONVERT(bigint,(@Actual-1))*@Tamano AND Fila<=CONVERT(bigint,@Actual)*@Tamano) ORDER BY Fila;
        DROP TABLE #NexoVentaSeleccion,#NexoVentaFiltro,#NexoVentaFacturas,#NexoVentaLineas;
        """;
}

public static class SalesProfitabilityModule
{
    public static void MapSalesProfitability(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{empresaId:long}/sales-profitability",async(long empresaId,DateOnly? desde,DateOnly? hasta,long? sucursal,string? modalidad,string? q,string? vista,decimal? margenMinimo,int? pagina,bool? exportar,SalesProfitabilityReport reports,CancellationToken ct)=>
        {
            try{var end=hasta??DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SA Pacific Standard Time"));return Results.Ok(await reports.GetAsync(empresaId,desde??new DateOnly(end.Year,end.Month,1),end,sucursal,modalidad,q,vista,margenMinimo??10,pagina??1,exportar??false,ct));}
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo consultar el informe de ventas y utilidad en Nexo. Vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(SalesProfitabilityReport.Permission);
        app.MapGet("/api/v1/companies/{empresaId:long}/sales-profitability/lookups/{tipo}",async(long empresaId,string tipo,string? q,ConsolidatedInventoryReport catalogs,CancellationToken ct)=>
        {
            try{if(tipo!="sucursal")throw new ArgumentException("Catálogo no válido para ventas.");return Results.Ok(await catalogs.LookupAsync(empresaId,tipo,q,ct));}
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo buscar la bodega. Vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(SalesProfitabilityReport.Permission);
    }
}
