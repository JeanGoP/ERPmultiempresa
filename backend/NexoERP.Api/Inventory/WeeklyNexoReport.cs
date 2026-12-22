using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Inventory;

public sealed record WeeklyNexoRow(DateOnly Fecha,long SucursalId,string SucursalCodigo,string Sucursal,string Categoria,
    string Modalidad,string Tipo,decimal Unidades,decimal? ValorSinIva,decimal? ValorConIva);
public sealed record WeeklyNexoStock(DateOnly Corte,long SucursalId,string SucursalCodigo,string Sucursal,string Categoria,
    decimal Unidades,decimal ValorCosto);
public sealed record WeeklyNexoResult(DateOnly Desde,DateOnly Hasta,string Moneda,string Fuente,List<WeeklyNexoRow> Filas,
    List<WeeklyNexoStock> Inventario,List<string> Advertencias,DateTime GeneradoEnUtc);

// Fuente operativa Nexo: unidades contabilizadas y precios históricos de cada línea de artículo.
// No consulta Zeus, no calcula cartera ni infiere financieras o subfamilias inexistentes en los maestros.
public sealed class WeeklyNexoReport(TenantConnectionFactory connections)
{
    public static void Validate(DateOnly from,DateOnly until,IReadOnlyList<DateOnly> cuts)
    {
        if(from>until||from.Year<2000||until.Year>2100||until.DayNumber-from.DayNumber>366||cuts.Count>54
            ||cuts.Any(cut=>cut.Year<2000||cut>until))
            throw new ArgumentException("Selecciona un período válido de máximo un año y hasta 54 cortes anteriores o iguales a la fecha final.");
    }

    public async Task<WeeklyNexoResult> GetAsync(long company,DateOnly from,DateOnly until,IReadOnlyList<DateOnly> cuts,CancellationToken ct)
    {
        Validate(from,until,cuts);
        var actualCuts=cuts.Distinct().Order().ToArray();
        await using var connection=await connections.OpenAsync(company,false,ct);
        await using var command=connection.CreateCommand();command.CommandTimeout=90;command.CommandText=QuerySql;
        command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;
        command.Parameters.Add("@Desde",SqlDbType.Date).Value=from.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Hasta",SqlDbType.Date).Value=until.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Cortes",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(actualCuts);
        var rows=new List<WeeklyNexoRow>();var inventory=new List<WeeklyNexoStock>();
        await using var reader=await command.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct))throw new ArgumentException("La empresa no está disponible para consultar el reporte semanal.");
        var currency=reader.GetString(0).Trim();
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))rows.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetInt64(1),reader.GetString(2),reader.GetString(3),
            reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetDecimal(7),reader.IsDBNull(8)?null:reader.GetDecimal(8),reader.IsDBNull(9)?null:reader.GetDecimal(9)));
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))inventory.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetInt64(1),reader.GetString(2),reader.GetString(3),
            reader.GetString(4),reader.GetDecimal(5),reader.GetDecimal(6)));
        await reader.NextResultAsync(ct);await reader.ReadAsync(ct);
        var missingValues=reader.GetInt64(0);var missingBranch=reader.GetInt64(1);var unclassified=reader.GetInt64(2);
        var warnings=new List<string>{
            "Fuente Nexo operativa. Las ventas por artículos usan la base y el IVA guardados; no incluyen financiación ni conceptos adicionales de la factura.",
            "Contado/crédito corresponde al total y anticipo originales de la factura, sin usar el saldo o el plan de cuotas actual.",
            "Las categorías usan TipoInventario del maestro. Nexo no dispone de una clasificación independiente fiable para 3W, TK ni financiera; no se infieren del nombre.",
            "El inventario se reconstruye hasta cada corte con traslados y ajustes de costo. Se usa la bodega de cada movimiento y la categoría actual del artículo."
        };
        if(missingValues>0)warnings.Add($"{missingValues} movimiento(s) conservan unidades pero tienen importes no disponibles por falta de factura enlazada o moneda diferente. Un grupo incompleto muestra importe nulo.");
        if(missingBranch>0)warnings.Add($"{missingBranch} movimiento(s) históricos se presentan como Sin bodega.");
        if(unclassified>0)warnings.Add($"{unclassified} movimiento(s) corresponden a artículos Sin clasificar.");
        return new(from,until,currency,"NEXO_OPERATIVO",rows,inventory,warnings,DateTime.UtcNow);
    }

    internal const string QuerySql="""
        SET NOCOUNT ON;
        DECLARE @Moneda char(3)=(SELECT MonedaFuncional FROM core.Empresa WHERE EmpresaId=@E);
        SELECT MonedaFuncional FROM core.Empresa WHERE EmpresaId=@E;
        CREATE TABLE #NexoWeeklyCuts(Corte date NOT NULL PRIMARY KEY);
        INSERT #NexoWeeklyCuts SELECT DISTINCT CONVERT(date,value) FROM OPENJSON(@Cortes);

        -- El movimiento original permanece en su fecha, aunque el documento hoy esté revertido.
        -- Su reversión es otro evento, identificado por el vínculo inmutable y su propia fecha.
        WITH Eventos AS (
          SELECT m.FechaContable,m.ArticuloId,m.CantidadEntrada+m.CantidadSalida Unidades,
            CASE WHEN rv.ReversionMovimientoInventarioId IS NULL THEN 0 ELSE 1 END EsReversion,
            COALESCE(original.TipoDocumentoOrigen,m.TipoDocumentoOrigen) TipoOrigen,
            COALESCE(original.DocumentoOrigenId,m.DocumentoOrigenId) OrigenId,
            CASE WHEN rv.ReversionMovimientoInventarioId IS NULL THEN m.DocumentoLineaOrigenId ELSE original.DocumentoLineaOrigenId END LineaOrigenId,
            COALESCE(original.BodegaId,m.BodegaId) BodegaOrigenId
          FROM inv.MovimientoInventario m
          LEFT JOIN inv.ReversionMovimientoInventario rv ON rv.EmpresaId=@E AND rv.MovimientoReversionId=m.MovimientoInventarioId AND rv.Estado='CONTABILIZADA'
          LEFT JOIN inv.MovimientoInventario original ON original.EmpresaId=@E AND original.MovimientoInventarioId=rv.MovimientoOriginalId
          WHERE m.EmpresaId=@E AND m.FechaContable BETWEEN @Desde AND @Hasta AND m.CantidadEntrada+m.CantidadSalida>0
        )
        SELECT e.FechaContable,COALESCE(p.SucursalId,f.SucursalId,r.SucursalId,b.SucursalId,CONVERT(bigint,-1)) SucursalId,
          CASE WHEN a.TipoInventario IN('MOTO','ELECTRO','REPUESTO','OTRO') THEN a.TipoInventario ELSE 'SIN_CLASIFICAR' END Categoria,
          CASE WHEN e.TipoOrigen IN('FACTURA_VENTA','DEVOLUCION_VENTA') THEN
            CASE WHEN f.FacturaVentaId IS NULL THEN 'SIN_DEFINIR' WHEN f.Total>f.AnticipoAplicado THEN 'CREDITO' ELSE 'CONTADO' END
            ELSE COALESCE(NULLIF(d.CondicionPago,''),'SIN_DEFINIR') END Modalidad,
          CONVERT(varchar(40),CONCAT(CASE WHEN e.EsReversion=1 THEN 'REVERSION_' ELSE '' END,
            CASE e.TipoOrigen WHEN 'RECEPCION_MERCANCIA' THEN 'COMPRA' WHEN 'FACTURA_VENTA' THEN 'VENTA'
              WHEN 'DEVOLUCION_PROVEEDOR' THEN 'DEVOLUCION_COMPRA' ELSE 'DEVOLUCION_VENTA' END)) Tipo,
          e.Unidades,
          CONVERT(decimal(28,4),CASE WHEN e.TipoOrigen IN('FACTURA_VENTA','DEVOLUCION_VENTA') THEN
            fl.Base*e.Unidades/NULLIF(fl.Cantidad,0)
            WHEN d.Moneda=@Moneda AND dl.Clasificacion='INVENTARIO' THEN
              dl.TotalNeto*rl.CantidadDocumento/NULLIF(dl.Cantidad,0)*e.Unidades/NULLIF(rl.CantidadBase,0) END) ValorSinIva,
          CONVERT(decimal(28,4),CASE WHEN e.TipoOrigen IN('FACTURA_VENTA','DEVOLUCION_VENTA') THEN
            (fl.Base+fl.Iva)*e.Unidades/NULLIF(fl.Cantidad,0)
            WHEN d.Moneda=@Moneda AND dl.Clasificacion='INVENTARIO' THEN
              (dl.TotalNeto+dl.Impuesto)*rl.CantidadDocumento/NULLIF(dl.Cantidad,0)*e.Unidades/NULLIF(rl.CantidadBase,0) END) ValorConIva
        INTO #NexoWeeklyFlows
        FROM Eventos e JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=e.ArticuloId AND a.ManejaInventario=1
        LEFT JOIN inv.Bodega b ON b.EmpresaId=@E AND b.BodegaId=e.BodegaOrigenId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.BodegaId=e.BodegaOrigenId
        LEFT JOIN inv.DevolucionVentaLinea dv ON dv.EmpresaId=@E AND e.TipoOrigen='DEVOLUCION_VENTA'
          AND dv.DevolucionVentaId=e.OrigenId AND dv.DevolucionVentaLineaId=e.LineaOrigenId AND dv.ArticuloId=e.ArticuloId
        LEFT JOIN inv.MovimientoInventario ventaOriginal ON ventaOriginal.EmpresaId=@E AND ventaOriginal.MovimientoInventarioId=dv.MovimientoSalidaOriginalId
          AND ventaOriginal.TipoDocumentoOrigen='FACTURA_VENTA'
        LEFT JOIN ven.FacturaVentaLinea fl ON fl.EmpresaId=@E AND fl.ArticuloId=e.ArticuloId AND(
          e.TipoOrigen='FACTURA_VENTA' AND fl.FacturaVentaId=e.OrigenId AND fl.FacturaVentaLineaId=e.LineaOrigenId
          OR e.TipoOrigen='DEVOLUCION_VENTA' AND fl.FacturaVentaId=ventaOriginal.DocumentoOrigenId AND fl.FacturaVentaLineaId=ventaOriginal.DocumentoLineaOrigenId)
        LEFT JOIN ven.FacturaVenta f ON f.EmpresaId=@E AND f.FacturaVentaId=fl.FacturaVentaId
        LEFT JOIN inv.DevolucionProveedorLinea dp ON dp.EmpresaId=@E AND e.TipoOrigen='DEVOLUCION_PROVEEDOR'
          AND dp.DevolucionProveedorId=e.OrigenId AND dp.DevolucionProveedorLineaId=e.LineaOrigenId AND dp.ArticuloId=e.ArticuloId
        LEFT JOIN inv.RecepcionMercanciaLinea rl ON rl.EmpresaId=@E AND rl.ArticuloId=e.ArticuloId AND(
          e.TipoOrigen='RECEPCION_MERCANCIA' AND rl.RecepcionMercanciaId=e.OrigenId AND rl.RecepcionMercanciaLineaId=e.LineaOrigenId
          OR e.TipoOrigen='DEVOLUCION_PROVEEDOR' AND rl.RecepcionMercanciaLineaId=dp.RecepcionMercanciaLineaId)
        LEFT JOIN inv.RecepcionMercancia r ON r.EmpresaId=@E AND r.RecepcionMercanciaId=rl.RecepcionMercanciaId
        LEFT JOIN comp.DocumentoProveedor d ON d.EmpresaId=@E AND d.DocumentoProveedorId=r.DocumentoProveedorId
        LEFT JOIN comp.DocumentoProveedorLinea dl ON dl.EmpresaId=@E AND dl.DocumentoProveedorId=d.DocumentoProveedorId
          AND dl.DocumentoProveedorLineaId=rl.DocumentoProveedorLineaId AND dl.ArticuloId=e.ArticuloId
        WHERE e.TipoOrigen IN('RECEPCION_MERCANCIA','FACTURA_VENTA','DEVOLUCION_PROVEEDOR','DEVOLUCION_VENTA');

        SELECT x.FechaContable,x.SucursalId,COALESCE(p.Codigo,s.Codigo,N'') SucursalCodigo,COALESCE(p.Nombre,s.Nombre,N'Sin bodega') Sucursal,
          x.Categoria,x.Modalidad,x.Tipo,SUM(x.Unidades) Unidades,
          CASE WHEN COUNT_BIG(x.ValorSinIva)=COUNT_BIG(*) THEN SUM(x.ValorSinIva) END ValorSinIva,
          CASE WHEN COUNT_BIG(x.ValorConIva)=COUNT_BIG(*) THEN SUM(x.ValorConIva) END ValorConIva
        FROM #NexoWeeklyFlows x LEFT JOIN core.Sucursal s ON s.EmpresaId=@E AND s.SucursalId=x.SucursalId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.SucursalId=x.SucursalId
        GROUP BY x.FechaContable,x.SucursalId,p.Codigo,p.Nombre,s.Codigo,s.Nombre,x.Categoria,x.Modalidad,x.Tipo
        ORDER BY x.FechaContable,x.SucursalId,x.Categoria,x.Modalidad,x.Tipo;

        -- El delta de valor incluye AJUSTE_COSTO, que no tiene entradas/salidas físicas.
        -- No se usa SaldoArticuloBodega ni ExistenciaPosterior para cortes del pasado.
        WITH Stock AS (
          SELECT c.Corte,COALESCE(b.SucursalId,CONVERT(bigint,-1)) SucursalId,
            CASE WHEN a.TipoInventario IN('MOTO','ELECTRO','REPUESTO','OTRO') THEN a.TipoInventario ELSE 'SIN_CLASIFICAR' END Categoria,
            SUM(m.CantidadEntrada-m.CantidadSalida) Unidades,
            SUM(CONVERT(decimal(28,4),m.ValorTotalPosterior-m.ValorTotalAnterior)) ValorCosto
          FROM #NexoWeeklyCuts c JOIN inv.MovimientoInventario m ON m.EmpresaId=@E AND m.FechaContable<=c.Corte
          JOIN inv.Articulo a ON a.EmpresaId=@E AND a.ArticuloId=m.ArticuloId AND a.ManejaInventario=1
          LEFT JOIN inv.Bodega b ON b.EmpresaId=@E AND b.BodegaId=m.BodegaId
          GROUP BY c.Corte,b.SucursalId,CASE WHEN a.TipoInventario IN('MOTO','ELECTRO','REPUESTO','OTRO') THEN a.TipoInventario ELSE 'SIN_CLASIFICAR' END
        )
        SELECT x.Corte,x.SucursalId,COALESCE(p.Codigo,s.Codigo,N'') SucursalCodigo,COALESCE(p.Nombre,s.Nombre,N'Sin bodega') Sucursal,
          x.Categoria,x.Unidades,x.ValorCosto
        FROM Stock x LEFT JOIN core.Sucursal s ON s.EmpresaId=@E AND s.SucursalId=x.SucursalId
        LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@E AND p.SucursalId=x.SucursalId
        WHERE x.Unidades<>0 OR x.ValorCosto<>0 ORDER BY x.Corte,x.SucursalId,x.Categoria;
        SELECT COUNT_BIG(CASE WHEN ValorSinIva IS NULL OR ValorConIva IS NULL THEN 1 END),
          COUNT_BIG(CASE WHEN SucursalId=-1 THEN 1 END),COUNT_BIG(CASE WHEN Categoria='SIN_CLASIFICAR' THEN 1 END)
        FROM #NexoWeeklyFlows;
        DROP TABLE #NexoWeeklyFlows,#NexoWeeklyCuts;
        """;
}
