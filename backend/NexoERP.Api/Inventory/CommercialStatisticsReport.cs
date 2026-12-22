using System.Data;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Security;

namespace NexoERP.Api.Inventory;

public sealed record CommercialMeasures(decimal UnidadesCompra,decimal Compras,decimal UnidadesVenta,decimal Ventas,decimal CostoVentas,decimal UnidadesDevolucion)
{
    public decimal Utilidad=>Ventas-CostoVentas;
    public decimal? PrecioCompraSinIva=>UnidadesCompra==0?null:decimal.Round(Compras/UnidadesCompra,4);
    public decimal? PrecioVentaSinIva=>UnidadesVenta==0?null:decimal.Round(Ventas/UnidadesVenta,4);
    public decimal? Margen=>Ventas==0?null:decimal.Round(Utilidad/Ventas*100,4);
    public decimal? Rentabilidad=>CostoVentas==0?null:decimal.Round(Utilidad/CostoVentas*100,4);
}
public sealed record CommercialStatisticsQuality(long VentasCostoCero,long ComprasNoIncluidas,long DevolucionesSinFactura,long SinPuntoVenta);
public sealed record CommercialPoint(long SucursalId,string Codigo,string Nombre,CommercialMeasures Valores,decimal VentasContado,decimal VentasCredito);
public sealed record CommercialPayment(string Modalidad,CommercialMeasures Valores);
public sealed record CommercialStatisticsRow(long SucursalId,string SucursalCodigo,string Sucursal,long ArticuloId,string Referencia,string Producto,string Marca,string TipoInventario,string Unidad,string Modalidad,CommercialMeasures Valores);
public sealed record CommercialStatisticsResult(DateOnly Desde,DateOnly Hasta,string Moneda,CommercialMeasures Resumen,CommercialStatisticsQuality Calidad,
    List<CommercialPoint> PuntosVenta,List<CommercialPayment> Modalidades,List<CommercialStatisticsRow> Filas,long TotalFilas,int Pagina,int TamanoPagina,int TotalPaginas,DateTime GeneradoEnUtc);

public sealed class CommercialStatisticsReport(TenantConnectionFactory connections)
{
    public const string Permission="INFORMES.COMPRAS_VENTAS.CONSULTAR";
    public const int PageSize=50,ExportLimit=50000;
    public static void Validate(DateOnly from,DateOnly to,long? point,string type,long? brand,string payment,string search,int page)
    {
        if(from>to||from.Year<2000||to.Year>2100||to.DayNumber-from.DayNumber>366||page<1||point is 0 or <-1||brand is 0 or <-1
            ||search.Length>100||search.Any(char.IsControl)||!new[]{"","CONTADO","CREDITO","SIN_DEFINIR"}.Contains(payment)
            ||!new[]{"","MOTO_ELECTRO","MOTO","ELECTRO","REPUESTO","OTRO","SIN_CLASIFICAR"}.Contains(type))
            throw new ArgumentException("Selecciona filtros válidos y un período máximo de un año.");
    }
    private static CommercialMeasures Measures(SqlDataReader reader,int offset)=>new(reader.GetDecimal(offset),reader.GetDecimal(offset+1),reader.GetDecimal(offset+2),reader.GetDecimal(offset+3),reader.GetDecimal(offset+4),reader.GetDecimal(offset+5));
    public async Task<CommercialStatisticsResult> GetAsync(long company,DateOnly from,DateOnly to,long? point,string? type,long? brand,string? payment,string? search,int page,bool export,CancellationToken ct)
    {
        type=(type??"").Trim();payment=(payment??"").Trim();search=(search??"").Trim();Validate(from,to,point,type,brand,payment,search,page);
        await using var connection=await connections.OpenAsync(company,false,ct);await using var command=connection.CreateCommand();command.CommandTimeout=90;command.CommandText=QuerySql;
        command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;command.Parameters.Add("@Desde",SqlDbType.Date).Value=from.ToDateTime(TimeOnly.MinValue);command.Parameters.Add("@Hasta",SqlDbType.Date).Value=to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Sucursal",SqlDbType.BigInt).Value=(object?)point??DBNull.Value;command.Parameters.Add("@Marca",SqlDbType.BigInt).Value=(object?)brand??DBNull.Value;
        command.Parameters.Add("@Tipo",SqlDbType.VarChar,20).Value=type;command.Parameters.Add("@Modalidad",SqlDbType.VarChar,12).Value=payment;
        command.Parameters.Add("@Q",SqlDbType.NVarChar,400).Value=ConsolidatedInventoryReport.EscapeLike(search);command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;
        command.Parameters.Add("@Tamano",SqlDbType.Int).Value=PageSize;command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;command.Parameters.Add("@Limite",SqlDbType.Int).Value=ExportLimit;
        await using var reader=await command.ExecuteReaderAsync(ct);await reader.ReadAsync(ct);var totals=Measures(reader,0);
        var quality=new CommercialStatisticsQuality(reader.GetInt64(6),reader.GetInt64(7),reader.GetInt64(8),reader.GetInt64(9));var count=reader.GetInt64(10);var actual=reader.GetInt32(11);var pages=reader.GetInt32(12);var currency=reader.GetString(13).Trim();
        if(export&&count>ExportLimit)throw new ArgumentException($"La consulta supera {ExportLimit:N0} registros. Reduce el período o selecciona una bodega para exportarla completa.");
        var points=new List<CommercialPoint>();var payments=new List<CommercialPayment>();var rows=new List<CommercialStatisticsRow>();
        await reader.NextResultAsync(ct);while(await reader.ReadAsync(ct))points.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),Measures(reader,3),reader.GetDecimal(9),reader.GetDecimal(10)));
        await reader.NextResultAsync(ct);while(await reader.ReadAsync(ct))payments.Add(new(reader.GetString(0),Measures(reader,1)));
        await reader.NextResultAsync(ct);while(await reader.ReadAsync(ct))rows.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),reader.GetInt64(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetString(7),reader.GetString(8),reader.GetString(9),Measures(reader,10)));
        return new(from,to,currency,totals,quality,points,payments,rows,count,actual,export?rows.Count:PageSize,pages,DateTime.UtcNow);
    }

    internal const string QuerySql="""
        SET NOCOUNT ON;
        DECLARE @Moneda char(3)=(SELECT MonedaFuncional FROM core.Empresa WHERE EmpresaId=@E);
        CREATE TABLE #NexoComercial(SucursalId bigint NOT NULL,ArticuloId bigint NOT NULL,Modalidad varchar(12) NOT NULL,
          UnidadesCompra decimal(20,6) NOT NULL,Compras decimal(28,4) NOT NULL,UnidadesVenta decimal(20,6) NOT NULL,Ventas decimal(28,4) NOT NULL,
          CostoVentas decimal(28,4) NOT NULL,UnidadesDevolucion decimal(20,6) NOT NULL,VentaCostoCero bigint NOT NULL,CompraNoIncluida bigint NOT NULL,DevolucionSinFactura bigint NOT NULL);

        -- El neto de la línea es la base persistida sin IVA, descuentos/cargos ya incorporados.
        -- La unidad base permite comparar compras en cajas con ventas por unidad.
        WITH Compras AS (
          -- Una misma entrada puede surtir varias bodegas con una sola fuente contable.
          SELECT COALESCE(p.SucursalId,r.SucursalId,b.SucursalId,CONVERT(bigint,-1)) SucursalId,l.ArticuloId,COALESCE(d.CondicionPago,'SIN_DEFINIR') Modalidad,
            l.RecepcionMercanciaLineaId,l.CantidadBase,l.CantidadDocumento,dl.DocumentoProveedorLineaId,dl.Cantidad CantidadFactura,dl.TotalNeto,
            CASE WHEN d.Estado='CONTABILIZADO' AND d.TipoDocumento IN('FACTURA','DOCUMENTO_SOPORTE') AND d.Moneda=@Moneda AND dl.Clasificacion='INVENTARIO' AND dl.Cantidad>0 THEN 1 ELSE 0 END Ok
          FROM inv.RecepcionMercancia r JOIN inv.RecepcionMercanciaLinea l ON l.EmpresaId=@E AND l.RecepcionMercanciaId=r.RecepcionMercanciaId
          JOIN inv.Bodega b ON b.EmpresaId=@E AND b.BodegaId=COALESCE(l.BodegaId,r.BodegaId)
          LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.BodegaId=b.BodegaId
          LEFT JOIN comp.DocumentoProveedor d ON d.EmpresaId=@E AND d.DocumentoProveedorId=r.DocumentoProveedorId
          LEFT JOIN comp.DocumentoProveedorLinea dl ON dl.EmpresaId=@E AND dl.DocumentoProveedorId=d.DocumentoProveedorId AND dl.DocumentoProveedorLineaId=l.DocumentoProveedorLineaId AND dl.ArticuloId=l.ArticuloId
          WHERE r.EmpresaId=@E AND r.Estado='CONTABILIZADA' AND r.FechaContable BETWEEN @Desde AND @Hasta
        ),Importes AS (
          SELECT *,CONVERT(decimal(28,4),ROUND((TotalNeto*CantidadDocumento)/NULLIF(CantidadFactura,0),4,1)) BaseLinea,
            SUM(CantidadDocumento) OVER(PARTITION BY DocumentoProveedorLineaId) CantidadRecibida,
            ROW_NUMBER() OVER(PARTITION BY DocumentoProveedorLineaId ORDER BY RecepcionMercanciaLineaId) Orden FROM Compras
        ),Reparto AS (
          SELECT *,SUM(BaseLinea) OVER(PARTITION BY DocumentoProveedorLineaId) BaseAsignada FROM Importes
        )
        INSERT #NexoComercial
        SELECT SucursalId,ArticuloId,Modalidad,CASE WHEN Ok=1 THEN CantidadBase ELSE 0 END,
          CASE WHEN Ok=1 THEN CONVERT(decimal(28,4),BaseLinea+CASE WHEN Orden=1 THEN ROUND((TotalNeto*CantidadRecibida)/NULLIF(CantidadFactura,0),4)-BaseAsignada ELSE 0 END) ELSE 0 END,
          0,0,0,0,0,CASE WHEN Ok=1 THEN 0 ELSE 1 END,0 FROM Reparto;

        -- Una factura guardada ya tiene su salida y costo en Nexo, aunque el envío a Zeus esté pendiente.
        -- Total y anticipo originales son estables al recaudar/refinanciar; no se usa el saldo actual.
        INSERT #NexoComercial
        SELECT COALESCE(p.SucursalId,f.SucursalId),l.ArticuloId,CASE WHEN f.Total>f.AnticipoAplicado THEN 'CREDITO' ELSE 'CONTADO' END,
          0,0,l.Cantidad,l.Base,l.Costo,0,CASE WHEN l.Costo=0 THEN 1 ELSE 0 END,0,0
        FROM ven.FacturaVenta f JOIN ven.FacturaVentaLinea l ON l.EmpresaId=@E AND l.FacturaVentaId=f.FacturaVentaId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.BodegaId=l.BodegaId
        WHERE f.EmpresaId=@E AND f.FechaContable BETWEEN @Desde AND @Hasta;

        -- Devoluciones por su propia fecha, incluso de ventas anteriores al período. Nunca restan venta ni costo.
        INSERT #NexoComercial
        SELECT COALESCE(p.SucursalId,f.SucursalId,b.SucursalId,CONVERT(bigint,-1)),dl.ArticuloId,
          CASE WHEN f.FacturaVentaId IS NULL THEN 'SIN_DEFINIR' WHEN f.Total>f.AnticipoAplicado THEN 'CREDITO' ELSE 'CONTADO' END,
          0,0,0,0,0,dl.CantidadBase,0,0,CASE WHEN f.FacturaVentaId IS NULL THEN 1 ELSE 0 END
        FROM inv.DevolucionVenta d JOIN inv.DevolucionVentaLinea dl ON dl.EmpresaId=@E AND dl.DevolucionVentaId=d.DevolucionVentaId
        JOIN inv.MovimientoInventario original ON original.EmpresaId=@E AND original.MovimientoInventarioId=dl.MovimientoSalidaOriginalId
        LEFT JOIN ven.FacturaVentaLinea fl ON fl.EmpresaId=@E AND original.TipoDocumentoOrigen='FACTURA_VENTA' AND fl.FacturaVentaLineaId=original.DocumentoLineaOrigenId AND fl.FacturaVentaId=original.DocumentoOrigenId AND fl.ArticuloId=dl.ArticuloId
        LEFT JOIN ven.FacturaVenta f ON f.EmpresaId=@E AND f.FacturaVentaId=fl.FacturaVentaId
        LEFT JOIN inv.Bodega b ON b.EmpresaId=@E AND b.BodegaId=original.BodegaId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.BodegaId=original.BodegaId
        WHERE d.EmpresaId=@E AND d.Estado='CONTABILIZADA' AND d.FechaContable BETWEEN @Desde AND @Hasta;

        SELECT n.*,COALESCE(p.Codigo,s.Codigo,N'—') SucursalCodigo,COALESCE(p.Nombre,s.Nombre,N'Sin bodega') Sucursal,
          a.Codigo Referencia,a.Descripcion Producto,a.TipoInventario,COALESCE(m.Nombre,reconocida.Nombre,N'Sin marca') Marca,u.Codigo Unidad
        INTO #NexoEstadistico FROM #NexoComercial n JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=n.ArticuloId AND a.ManejaInventario=1
        JOIN inv.UnidadMedida u ON u.EmpresaId=@E AND u.UnidadMedidaId=a.UnidadBaseId
        LEFT JOIN core.Sucursal s ON s.EmpresaId=@E AND s.SucursalId=n.SucursalId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.SucursalId=n.SucursalId
        LEFT JOIN inv.Marca m ON m.EmpresaId=@E AND m.MarcaId=a.MarcaId
        OUTER APPLY inv.fn_MarcaPorReferenciaDescripcion(@E,a.Codigo,a.Descripcion) catalogo
        LEFT JOIN inv.Marca reconocida ON reconocida.EmpresaId=@E AND reconocida.Nombre=catalogo.Marca
        WHERE (@Sucursal IS NULL OR n.SucursalId=@Sucursal) AND (@Modalidad='' OR n.Modalidad=@Modalidad)
          AND (@Tipo='' OR a.TipoInventario=@Tipo OR @Tipo='MOTO_ELECTRO' AND a.TipoInventario IN('MOTO','ELECTRO'))
          AND (@Marca IS NULL OR COALESCE(m.MarcaId,reconocida.MarcaId,CONVERT(bigint,-1))=@Marca)
          AND NOT EXISTS(SELECT 1 FROM STRING_SPLIT(@Q,' ') token WHERE token.value<>'' AND CONCAT(a.Codigo,' ',a.Descripcion,' ',COALESCE(m.Nombre,reconocida.Nombre,N'Sin marca')) COLLATE Latin1_General_100_CI_AI NOT LIKE '%'+token.value+'%' COLLATE Latin1_General_100_CI_AI);
        SELECT SucursalId,SucursalCodigo,Sucursal,ArticuloId,Referencia,Producto,Marca,TipoInventario,Unidad,Modalidad,
          SUM(UnidadesCompra) UnidadesCompra,SUM(Compras) Compras,SUM(UnidadesVenta) UnidadesVenta,SUM(Ventas) Ventas,SUM(CostoVentas) CostoVentas,SUM(UnidadesDevolucion) UnidadesDevolucion
        INTO #NexoResumenComercial FROM #NexoEstadistico GROUP BY SucursalId,SucursalCodigo,Sucursal,ArticuloId,Referencia,Producto,Marca,TipoInventario,Unidad,Modalidad
        HAVING SUM(UnidadesCompra)<>0 OR SUM(Compras)<>0 OR SUM(UnidadesVenta)<>0 OR SUM(Ventas)<>0 OR SUM(CostoVentas)<>0 OR SUM(UnidadesDevolucion)<>0;
        DECLARE @Cantidad bigint=(SELECT COUNT_BIG(*) FROM #NexoResumenComercial);
        DECLARE @Paginas int=CASE WHEN @Cantidad=0 THEN 1 ELSE CONVERT(int,CEILING(CONVERT(decimal(20,2),@Cantidad)/@Tamano)) END;
        DECLARE @Actual int=CASE WHEN @Pagina>@Paginas THEN @Paginas ELSE @Pagina END;
        SELECT COALESCE(SUM(UnidadesCompra),0),COALESCE(SUM(Compras),0),COALESCE(SUM(UnidadesVenta),0),COALESCE(SUM(Ventas),0),COALESCE(SUM(CostoVentas),0),COALESCE(SUM(UnidadesDevolucion),0),
          (SELECT COALESCE(SUM(VentaCostoCero),0) FROM #NexoEstadistico),(SELECT COALESCE(SUM(CompraNoIncluida),0) FROM #NexoEstadistico),
          (SELECT COALESCE(SUM(DevolucionSinFactura),0) FROM #NexoEstadistico),(SELECT COUNT_BIG(*) FROM #NexoEstadistico WHERE SucursalId=-1),@Cantidad,@Actual,@Paginas,@Moneda FROM #NexoResumenComercial;
        SELECT SucursalId,SucursalCodigo,Sucursal,SUM(UnidadesCompra),SUM(Compras),SUM(UnidadesVenta),SUM(Ventas),SUM(CostoVentas),SUM(UnidadesDevolucion),
          SUM(CASE WHEN Modalidad='CONTADO' THEN Ventas ELSE 0 END),SUM(CASE WHEN Modalidad='CREDITO' THEN Ventas ELSE 0 END)
          FROM #NexoResumenComercial GROUP BY SucursalId,SucursalCodigo,Sucursal ORDER BY SucursalCodigo,SucursalId;
        SELECT Modalidad,SUM(UnidadesCompra),SUM(Compras),SUM(UnidadesVenta),SUM(Ventas),SUM(CostoVentas),SUM(UnidadesDevolucion) FROM #NexoResumenComercial GROUP BY Modalidad ORDER BY Modalidad;
        WITH Ordenado AS(SELECT *,ROW_NUMBER() OVER(ORDER BY SucursalCodigo,SucursalId,Producto,ArticuloId,Modalidad) Fila FROM #NexoResumenComercial)
        SELECT SucursalId,SucursalCodigo,Sucursal,ArticuloId,Referencia,Producto,Marca,TipoInventario,Unidad,Modalidad,UnidadesCompra,Compras,UnidadesVenta,Ventas,CostoVentas,UnidadesDevolucion
        FROM Ordenado WHERE (@Exportar=1 AND @Cantidad<=@Limite) OR (@Exportar=0 AND Fila>CONVERT(bigint,(@Actual-1))*@Tamano AND Fila<=CONVERT(bigint,@Actual)*@Tamano) ORDER BY Fila;
        DROP TABLE #NexoResumenComercial,#NexoEstadistico,#NexoComercial;
        """;
}

public static class CommercialStatisticsModule
{
    public static void MapCommercialStatistics(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{empresaId:long}/commercial-statistics",async(long empresaId,DateOnly? desde,DateOnly? hasta,long? sucursal,string? tipo,long? marca,string? modalidad,string? q,int? pagina,bool? exportar,CommercialStatisticsReport reports,CancellationToken ct)=>
        {
            try{var end=hasta??DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SA Pacific Standard Time"));return Results.Ok(await reports.GetAsync(empresaId,desde??new DateOnly(end.Year,end.Month,1),end,sucursal,tipo,marca,modalidad,q,pagina??1,exportar??false,ct));}
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo consultar el estadístico de compras y ventas en Nexo. Vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(CommercialStatisticsReport.Permission);
        app.MapGet("/api/v1/companies/{empresaId:long}/commercial-statistics/lookups/{tipo}",async(long empresaId,string tipo,string? q,ConsolidatedInventoryReport catalogs,CancellationToken ct)=>
        {
            try{if(tipo is not("sucursal" or "marca"))throw new ArgumentException("Catálogo no válido para el estadístico.");return Results.Ok(await catalogs.LookupAsync(empresaId,tipo,q,ct));}
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo buscar en los maestros de Nexo. Vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(CommercialStatisticsReport.Permission);
    }
}
