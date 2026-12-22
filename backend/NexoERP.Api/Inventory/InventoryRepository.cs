using System.Data;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Inventory;

public sealed class InventoryRepository(TenantConnectionFactory connections)
{
    public async Task<InventoryPeriodListResponse> OpenPeriodAsync(long empresaId,DateOnly mes,long usuarioId,CancellationToken ct)
    {
        await using var connection=await connections.OpenAsync(empresaId,false,ct);
        await using var command=connection.CreateCommand();
        command.CommandType=CommandType.StoredProcedure;
        command.CommandText="core.usp_AbrirPeriodoInventario";
        command.Parameters.AddWithValue("@EmpresaId",empresaId);
        command.Parameters.AddWithValue("@Mes",mes.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue("@UsuarioId",usuarioId);
        await using var reader=await command.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct)) throw new InvalidOperationException("No se obtuvo el periodo abierto.");
        return new(reader.GetInt64(0),reader.GetString(1),DateOnly.FromDateTime(reader.GetDateTime(2)),DateOnly.FromDateTime(reader.GetDateTime(3)),reader.GetString(4));
    }

    public async Task<IReadOnlyList<InventoryAgeResponse>> GetAgingAsync(long empresaId,long? bodegaId,string? q,long? recepcionId,CancellationToken ct)
    {
        await using var connection=await connections.OpenAsync(empresaId,false,ct);
        await using var command=connection.CreateCommand();
        command.CommandText="""
            WITH disponibles AS (
                SELECT o.RecepcionMercanciaLineaId LineaId,s.BodegaId,SUM(s.CantidadDisponible) Cantidad
                FROM inv.SaldoOrigenBodega s JOIN inv.OrigenInventario o ON o.EmpresaId=s.EmpresaId AND o.OrigenInventarioId=s.OrigenInventarioId
                JOIN inv.Articulo a ON a.EmpresaId=s.EmpresaId AND a.ArticuloId=s.ArticuloId AND a.ManejaSerial=0
                WHERE s.EmpresaId=@E AND s.CantidadDisponible>0 GROUP BY o.RecepcionMercanciaLineaId,s.BodegaId
                UNION ALL
                SELECT ru.RecepcionMercanciaLineaId,u.BodegaActualId,COUNT_BIG(*)
                FROM inv.RecepcionMercanciaUnidad ru JOIN inv.UnidadSerializada u ON u.EmpresaId=ru.EmpresaId AND u.UnidadSerializadaId=ru.UnidadSerializadaId
                WHERE ru.EmpresaId=@E AND u.Estado='DISPONIBLE' GROUP BY ru.RecepcionMercanciaLineaId,u.BodegaActualId
            )
            SELECT r.RecepcionMercanciaId,l.RecepcionMercanciaLineaId,r.Numero,COALESCE(d.NumeroDocumento,r.Numero),t.RazonSocial,
                a.ArticuloId,a.Codigo,a.Descripcion,s.BodegaId,b.Nombre,r.FechaContable,
                DATEDIFF(day,r.FechaContable,CONVERT(date,SYSDATETIMEOFFSET() AT TIME ZONE 'SA Pacific Standard Time')),s.Cantidad,a.ManejaSerial
            FROM disponibles s JOIN inv.RecepcionMercanciaLinea l ON l.EmpresaId=@E AND l.RecepcionMercanciaLineaId=s.LineaId
            JOIN inv.RecepcionMercancia r ON r.EmpresaId=l.EmpresaId AND r.RecepcionMercanciaId=l.RecepcionMercanciaId AND r.Estado='CONTABILIZADA'
            LEFT JOIN comp.DocumentoProveedor d ON d.EmpresaId=r.EmpresaId AND d.DocumentoProveedorId=r.DocumentoProveedorId
            JOIN ter.Tercero t ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.TerceroId
            JOIN inv.Articulo a ON a.EmpresaId=l.EmpresaId AND a.ArticuloId=l.ArticuloId
            JOIN inv.Bodega b ON b.EmpresaId=r.EmpresaId AND b.BodegaId=s.BodegaId AND b.EsTransito=0
            WHERE (@B IS NULL OR s.BodegaId=@B) AND (@R IS NULL OR r.RecepcionMercanciaId=@R)
              AND (@Q IS NULL OR a.Codigo LIKE '%'+@Q+'%' OR a.Descripcion LIKE '%'+@Q+'%' OR d.NumeroDocumento LIKE '%'+@Q+'%' OR t.RazonSocial LIKE '%'+@Q+'%')
            ORDER BY r.FechaContable,a.Codigo,r.RecepcionMercanciaId,b.Nombre;
            """;
        command.Parameters.AddWithValue("@E",empresaId);
        command.Parameters.Add(new SqlParameter("@B",SqlDbType.BigInt){Value=(object?)bodegaId??DBNull.Value});
        command.Parameters.Add(new SqlParameter("@R",SqlDbType.BigInt){Value=(object?)recepcionId??DBNull.Value});
        command.Parameters.Add(new SqlParameter("@Q",SqlDbType.NVarChar,200){Value=string.IsNullOrWhiteSpace(q)?DBNull.Value:q.Trim()});
        await using var reader=await command.ExecuteReaderAsync(ct);var rows=new List<InventoryAgeResponse>();
        while(await reader.ReadAsync(ct))rows.Add(new(reader.GetInt64(0),reader.GetInt64(1),reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetInt64(5),reader.GetString(6),reader.GetString(7),reader.GetInt64(8),reader.GetString(9),DateOnly.FromDateTime(reader.GetDateTime(10)),reader.GetInt32(11),reader.GetDecimal(12),reader.GetBoolean(13)));
        return rows;
    }

    public async Task<IReadOnlyList<WarehouseResponse>> GetWarehousesAsync(long empresaId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(empresaId, false, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.BodegaId,p.Codigo,p.Nombre,b.UsaUbicaciones,b.EsTransito,p.SucursalId
            FROM inv.vPuntoVentaBodega p JOIN inv.Bodega b ON b.EmpresaId=p.EmpresaId AND b.BodegaId=p.BodegaId
            WHERE p.EmpresaId=@EmpresaId AND p.Activa=1
            ORDER BY p.Nombre;
            """;
        command.Parameters.Add(new SqlParameter("@EmpresaId", SqlDbType.BigInt) { Value = empresaId });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<WarehouseResponse>();
        while (await reader.ReadAsync(cancellationToken))
            result.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetBoolean(3), reader.GetBoolean(4),reader.IsDBNull(5)?null:reader.GetInt64(5)));
        return result;
    }

    public async Task<IReadOnlyList<InventoryPeriodListResponse>> GetPeriodsAsync(long empresaId,CancellationToken cancellationToken)
    {
        await using var connection=await connections.OpenAsync(empresaId,false,cancellationToken);
        await using var command=connection.CreateCommand();
        command.CommandText="""
            SELECT PeriodoInventarioId,Codigo,FechaInicio,FechaFin,Estado
            FROM core.PeriodoInventario
            WHERE EmpresaId=@EmpresaId AND Estado IN('ABIERTO','REABIERTO')
            ORDER BY FechaInicio DESC;
            """;
        command.Parameters.Add(new SqlParameter("@EmpresaId",SqlDbType.BigInt){Value=empresaId});
        await using var reader=await command.ExecuteReaderAsync(cancellationToken);
        var result=new List<InventoryPeriodListResponse>();
        while(await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetInt64(0),reader.GetString(1),DateOnly.FromDateTime(reader.GetDateTime(2)),DateOnly.FromDateTime(reader.GetDateTime(3)),reader.GetString(4)));
        return result;
    }

    public async Task<IReadOnlyList<InventoryBalanceResponse>> GetBalancesAsync(long empresaId,long? bodegaId,long? articuloId,CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(empresaId, false, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT s.BodegaId, b.Nombre, s.ArticuloId, a.Codigo, a.Descripcion,
                   s.Existencia, s.ValorTotal, s.CostoPromedio, availability.Disponible
            FROM inv.SaldoArticuloBodega s
            JOIN inv.Bodega b ON b.EmpresaId=s.EmpresaId AND b.BodegaId=s.BodegaId
            JOIN inv.Articulo a ON a.EmpresaId=s.EmpresaId AND a.ArticuloId=s.ArticuloId
            {InventoryAvailability.JoinSql}
            WHERE s.EmpresaId=@EmpresaId AND (@BodegaId IS NULL OR s.BodegaId=@BodegaId)
              AND (@ArticuloId IS NULL OR s.ArticuloId=@ArticuloId)
            ORDER BY b.Nombre, a.Codigo;
            """;
        command.Parameters.Add(new SqlParameter("@EmpresaId", SqlDbType.BigInt) { Value = empresaId });
        Add(command,"@BodegaId",SqlDbType.BigInt,bodegaId);
        Add(command,"@ArticuloId",SqlDbType.BigInt,articuloId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<InventoryBalanceResponse>();
        while (await reader.ReadAsync(cancellationToken))
            result.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetString(3), reader.GetString(4), reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7),reader.GetDecimal(8)));
        return result;
    }

    public async Task<IReadOnlyList<DetailedInventoryBalanceResponse>> GetDetailedBalancesAsync(long empresaId,long? bodegaId,string? q,CancellationToken cancellationToken)
    {
        await using var connection=await connections.OpenAsync(empresaId,false,cancellationToken); await using var command=connection.CreateCommand();
        command.CommandText=$"""
            WITH detalle AS (
                SELECT m.EmpresaId,m.BodegaId,m.UbicacionId,m.ArticuloId,m.LoteId,
                       SUM(m.CantidadEntrada-m.CantidadSalida) AS Existencia,
                       SUM(CASE WHEN m.CantidadEntrada>0 THEN m.ValorMovimiento ELSE -m.ValorMovimiento END) AS Valor
                FROM inv.MovimientoInventario m
                WHERE m.EmpresaId=@EmpresaId AND (@BodegaId IS NULL OR m.BodegaId=@BodegaId)
                GROUP BY m.EmpresaId,m.BodegaId,m.UbicacionId,m.ArticuloId,m.LoteId
                HAVING SUM(m.CantidadEntrada-m.CantidadSalida)<>0
            )
            SELECT m.BodegaId,b.Nombre,m.UbicacionId,u.Codigo,m.ArticuloId,a.Codigo,a.Descripcion,m.LoteId,l.NumeroLote,l.FechaVencimiento,
                   m.Existencia,m.Valor,COALESCE(b.CodigoInventarioExterno COLLATE DATABASE_DEFAULT,b.Codigo),availability.Disponible
            FROM detalle m JOIN inv.Bodega b ON b.EmpresaId=m.EmpresaId AND b.BodegaId=m.BodegaId JOIN inv.Articulo a ON a.EmpresaId=m.EmpresaId AND a.ArticuloId=m.ArticuloId
            LEFT JOIN inv.SaldoArticuloBodega s ON s.EmpresaId=m.EmpresaId AND s.BodegaId=m.BodegaId AND s.ArticuloId=m.ArticuloId
            LEFT JOIN inv.Ubicacion u ON u.EmpresaId=m.EmpresaId AND u.UbicacionId=m.UbicacionId LEFT JOIN inv.Lote l ON l.EmpresaId=m.EmpresaId AND l.LoteId=m.LoteId
            {InventoryAvailability.JoinSql}
            WHERE @Q IS NULL OR a.Codigo LIKE '%'+@Q+'%' OR a.Descripcion LIKE '%'+@Q+'%' OR l.NumeroLote LIKE '%'+@Q+'%'
            ORDER BY b.Nombre,a.Codigo,l.FechaVencimiento,l.NumeroLote,u.Codigo;
            """;
        Add(command,"@EmpresaId",SqlDbType.BigInt,empresaId);Add(command,"@BodegaId",SqlDbType.BigInt,bodegaId);Add(command,"@Q",SqlDbType.NVarChar,string.IsNullOrWhiteSpace(q)?null:q.Trim(),120);
        await using var reader=await command.ExecuteReaderAsync(cancellationToken);var result=new List<DetailedInventoryBalanceResponse>();
        while(await reader.ReadAsync(cancellationToken)){var quantity=reader.GetDecimal(10);var value=reader.GetDecimal(11);result.Add(new(reader.GetInt64(0),reader.GetString(1),reader.IsDBNull(2)?null:reader.GetInt64(2),reader.IsDBNull(3)?null:reader.GetString(3),reader.GetInt64(4),reader.GetString(5),reader.GetString(6),reader.IsDBNull(7)?null:reader.GetInt64(7),reader.IsDBNull(8)?null:reader.GetString(8),reader.IsDBNull(9)?null:DateOnly.FromDateTime(reader.GetDateTime(9)),quantity,value,value/quantity,reader.GetString(12),reader.GetDecimal(13)));}return result;
    }

    public async Task<IReadOnlyList<KardexMovementResponse>> GetKardexAsync(long empresaId,DateOnly? desde,DateOnly? hasta,long? bodegaId,long? articuloId,string? q,CancellationToken cancellationToken,long? unidadSerializadaId=null)
    {
        await using var connection = await connections.OpenAsync(empresaId,false,cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            WITH unidadesMovimiento AS (
                SELECT mu.EmpresaId,mu.MovimientoInventarioId,mu.UnidadSerializadaId,mu.EstadoAnterior,mu.EstadoPosterior
                FROM inv.MovimientoInventarioUnidad mu
                WHERE mu.EmpresaId=@EmpresaId AND (@UnidadId IS NULL OR mu.UnidadSerializadaId=@UnidadId)
                UNION ALL
                SELECT m.EmpresaId,m.MovimientoInventarioId,ru.UnidadSerializadaId,NULL,'DISPONIBLE'
                FROM inv.MovimientoInventario m
                JOIN inv.RecepcionMercanciaLinea rl ON rl.EmpresaId=m.EmpresaId
                    AND rl.RecepcionMercanciaId=m.DocumentoOrigenId AND rl.RecepcionMercanciaLineaId=m.DocumentoLineaOrigenId
                JOIN inv.RecepcionMercanciaUnidad ru ON ru.EmpresaId=rl.EmpresaId AND ru.RecepcionMercanciaLineaId=rl.RecepcionMercanciaLineaId
                WHERE m.EmpresaId=@EmpresaId AND m.TipoDocumentoOrigen='RECEPCION_MERCANCIA' AND m.CantidadEntrada>0
                    AND ru.UnidadSerializadaId IS NOT NULL AND (@UnidadId IS NULL OR ru.UnidadSerializadaId=@UnidadId)
                    AND NOT EXISTS (
                        SELECT 1 FROM inv.MovimientoInventarioUnidad known
                        WHERE known.EmpresaId=m.EmpresaId AND known.MovimientoInventarioId=m.MovimientoInventarioId
                            AND known.UnidadSerializadaId=ru.UnidadSerializadaId
                    )
            )
            SELECT m.MovimientoInventarioId,m.FechaMovimiento,m.FechaContable,m.TipoMovimiento,m.NumeroDocumento,
                m.BodegaId,b.Nombre,m.ArticuloId,a.Codigo,a.Descripcion,l.NumeroLote,
                m.CantidadEntrada,m.CantidadSalida,m.CostoUnitarioMovimiento,m.ValorMovimiento,
                m.ExistenciaPosterior,m.CostoPromedioPosterior,
                (
                    SELECT mu.UnidadSerializadaId,k.Serial,k.Motor,k.Chasis,k.Vin,k.Placa,
                        mu.EstadoAnterior,mu.EstadoPosterior
                    FROM unidadesMovimiento mu
                    OUTER APPLY (
                        SELECT MAX(CASE WHEN ui.Tipo='SERIAL' THEN ui.Valor END) Serial,
                            MAX(CASE WHEN ui.Tipo='MOTOR' THEN ui.Valor END) Motor,
                            MAX(CASE WHEN ui.Tipo='CHASIS' THEN ui.Valor END) Chasis,
                            MAX(CASE WHEN ui.Tipo='VIN' THEN ui.Valor END) Vin,
                            MAX(CASE WHEN ui.Tipo='PLACA' THEN ui.Valor END) Placa
                        FROM inv.UnidadIdentificador ui
                        WHERE ui.EmpresaId=mu.EmpresaId AND ui.UnidadSerializadaId=mu.UnidadSerializadaId
                    ) k
                    WHERE mu.EmpresaId=m.EmpresaId AND mu.MovimientoInventarioId=m.MovimientoInventarioId
                        AND (@UnidadId IS NULL OR mu.UnidadSerializadaId=@UnidadId)
                    ORDER BY mu.UnidadSerializadaId
                    FOR JSON PATH
                ) Unidades,m.TipoDocumentoOrigen,m.DocumentoOrigenId,receipt.DocumentoProveedorId
            FROM inv.MovimientoInventario m
            JOIN inv.Bodega b ON b.EmpresaId=m.EmpresaId AND b.BodegaId=m.BodegaId
            JOIN inv.Articulo a ON a.EmpresaId=m.EmpresaId AND a.ArticuloId=m.ArticuloId
            LEFT JOIN inv.Lote l ON l.EmpresaId=m.EmpresaId AND l.LoteId=m.LoteId
            LEFT JOIN inv.RecepcionMercancia receipt ON receipt.EmpresaId=m.EmpresaId
                AND receipt.RecepcionMercanciaId=m.DocumentoOrigenId AND m.TipoDocumentoOrigen='RECEPCION_MERCANCIA'
            WHERE m.EmpresaId=@EmpresaId
                AND (@Desde IS NULL OR m.FechaContable>=@Desde) AND (@Hasta IS NULL OR m.FechaContable<=@Hasta)
                AND (@BodegaId IS NULL OR m.BodegaId=@BodegaId) AND (@ArticuloId IS NULL OR m.ArticuloId=@ArticuloId)
                AND (@UnidadId IS NULL OR EXISTS (
                    SELECT 1 FROM unidadesMovimiento selected
                    WHERE selected.EmpresaId=m.EmpresaId AND selected.MovimientoInventarioId=m.MovimientoInventarioId
                        AND selected.UnidadSerializadaId=@UnidadId
                ))
                AND (@Q IS NULL OR a.Codigo COLLATE Latin1_General_100_CI_AI LIKE '%'+@Q+'%'
                    OR a.Descripcion COLLATE Latin1_General_100_CI_AI LIKE '%'+@Q+'%'
                    OR m.NumeroDocumento COLLATE Latin1_General_100_CI_AI LIKE '%'+@Q+'%'
                    OR l.NumeroLote COLLATE Latin1_General_100_CI_AI LIKE '%'+@Q+'%'
                    OR EXISTS (
                        SELECT 1 FROM unidadesMovimiento searched
                        JOIN inv.UnidadIdentificador ui ON ui.EmpresaId=searched.EmpresaId
                            AND ui.UnidadSerializadaId=searched.UnidadSerializadaId
                        WHERE searched.EmpresaId=m.EmpresaId AND searched.MovimientoInventarioId=m.MovimientoInventarioId
                            AND (@UnidadId IS NULL OR searched.UnidadSerializadaId=@UnidadId)
                            AND ui.Valor COLLATE Latin1_General_100_CI_AI LIKE '%'+@Q+'%'
                    ))
            ORDER BY m.FechaContable DESC,m.MovimientoInventarioId DESC;
            """;
        Add(command,"@EmpresaId",SqlDbType.BigInt,empresaId);
        Add(command,"@Desde",SqlDbType.Date,desde?.ToDateTime(TimeOnly.MinValue));
        Add(command,"@Hasta",SqlDbType.Date,hasta?.ToDateTime(TimeOnly.MinValue));
        Add(command,"@BodegaId",SqlDbType.BigInt,bodegaId);
        Add(command,"@ArticuloId",SqlDbType.BigInt,articuloId);
        Add(command,"@UnidadId",SqlDbType.BigInt,unidadSerializadaId);
        Add(command,"@Q",SqlDbType.NVarChar,string.IsNullOrWhiteSpace(q)?null:q.Trim(),120);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<KardexMovementResponse>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var units = reader.IsDBNull(17) ? Array.Empty<KardexUnitResponse>()
                : System.Text.Json.JsonSerializer.Deserialize<KardexUnitResponse[]>(reader.GetString(17)) ?? [];
            result.Add(new(reader.GetInt64(0),reader.GetDateTime(1),DateOnly.FromDateTime(reader.GetDateTime(2)),
                reader.GetString(3),reader.GetString(4),reader.GetInt64(5),reader.GetString(6),reader.GetInt64(7),
                reader.GetString(8),reader.GetString(9),reader.IsDBNull(10)?null:reader.GetString(10),
                reader.GetDecimal(11),reader.GetDecimal(12),reader.GetDecimal(13),reader.GetDecimal(14),
                reader.GetDecimal(15),reader.GetDecimal(16),units,
                reader.IsDBNull(18)?null:reader.GetString(18),reader.IsDBNull(19)?null:reader.GetInt64(19),
                reader.IsDBNull(20)?null:reader.GetInt64(20)));
        }
        return result;
    }

    public async Task<IReadOnlyList<ExpiryAlertResponse>> GetExpiryAlertsAsync(long empresaId,int days,long? bodegaId,CancellationToken cancellationToken)
    {
        await using var connection=await connections.OpenAsync(empresaId,false,cancellationToken);await using var command=connection.CreateCommand();command.CommandText="""
            SELECT m.BodegaId,b.Nombre,m.ArticuloId,a.Codigo,a.Descripcion,l.LoteId,l.NumeroLote,l.FechaVencimiento,DATEDIFF(day,CONVERT(date,GETDATE()),l.FechaVencimiento),SUM(m.CantidadEntrada-m.CantidadSalida)
            FROM inv.MovimientoInventario m JOIN inv.Bodega b ON b.EmpresaId=m.EmpresaId AND b.BodegaId=m.BodegaId JOIN inv.Articulo a ON a.EmpresaId=m.EmpresaId AND a.ArticuloId=m.ArticuloId JOIN inv.Lote l ON l.EmpresaId=m.EmpresaId AND l.LoteId=m.LoteId
            WHERE m.EmpresaId=@EmpresaId AND (@BodegaId IS NULL OR m.BodegaId=@BodegaId) AND l.FechaVencimiento<=DATEADD(day,@Days,CONVERT(date,GETDATE())) GROUP BY m.BodegaId,b.Nombre,m.ArticuloId,a.Codigo,a.Descripcion,l.LoteId,l.NumeroLote,l.FechaVencimiento HAVING SUM(m.CantidadEntrada-m.CantidadSalida)>0 ORDER BY l.FechaVencimiento,b.Nombre,a.Codigo;
            """;Add(command,"@EmpresaId",SqlDbType.BigInt,empresaId);Add(command,"@BodegaId",SqlDbType.BigInt,bodegaId);Add(command,"@Days",SqlDbType.Int,Math.Clamp(days,0,3650));await using var reader=await command.ExecuteReaderAsync(cancellationToken);var result=new List<ExpiryAlertResponse>();while(await reader.ReadAsync(cancellationToken)){var remaining=reader.GetInt32(8);result.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetInt64(2),reader.GetString(3),reader.GetString(4),reader.GetInt64(5),reader.GetString(6),DateOnly.FromDateTime(reader.GetDateTime(7)),remaining,remaining<0?"VENCIDO":remaining<=30?"CRITICO":"PROXIMO",reader.GetDecimal(9)));}return result;
    }

    public async Task<InventoryMovementResponse> PostEntryAsync(long empresaId, PostInventoryEntryRequest input, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(empresaId, false, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "inv.usp_ContabilizarEntrada";
        command.CommandTimeout = 30;

        Add(command, "@EmpresaId", SqlDbType.BigInt, empresaId);
        Add(command, "@BodegaId", SqlDbType.BigInt, input.BodegaId);
        Add(command, "@UbicacionId", SqlDbType.BigInt, input.UbicacionId);
        Add(command, "@ArticuloId", SqlDbType.BigInt, input.ArticuloId);
        Add(command, "@LoteId", SqlDbType.BigInt, input.LoteId);
        Add(command, "@PeriodoInventarioId", SqlDbType.BigInt, input.PeriodoInventarioId);
        Add(command, "@FechaMovimiento", SqlDbType.DateTime2, input.FechaMovimiento);
        Add(command, "@FechaContable", SqlDbType.Date, input.FechaContable.ToDateTime(TimeOnly.MinValue));
        Add(command, "@TipoMovimiento", SqlDbType.VarChar, input.TipoMovimiento, 30);
        Add(command, "@ModuloOrigen", SqlDbType.VarChar, input.ModuloOrigen, 30);
        Add(command, "@TipoDocumentoOrigen", SqlDbType.VarChar, input.TipoDocumentoOrigen, 40);
        Add(command, "@DocumentoOrigenId", SqlDbType.BigInt, input.DocumentoOrigenId);
        Add(command, "@DocumentoLineaOrigenId", SqlDbType.BigInt, input.DocumentoLineaOrigenId);
        Add(command, "@NumeroDocumento", SqlDbType.NVarChar, input.NumeroDocumento, 50);
        Add(command, "@TerceroId", SqlDbType.BigInt, input.TerceroId);
        AddDecimal(command, "@CantidadEntrada", input.Cantidad, 20, 6);
        AddDecimal(command, "@CostoUnitarioEntrada", input.CostoUnitario, 20, 8);
        Add(command, "@IdempotencyKey", SqlDbType.UniqueIdentifier, input.IdempotencyKey);
        Add(command, "@UsuarioId", SqlDbType.BigInt, input.UsuarioId);
        Add(command, "@CorrelationId", SqlDbType.UniqueIdentifier, input.CorrelationId);
        Add(command, "@MovimientoRelacionadoId", SqlDbType.BigInt, input.MovimientoRelacionadoId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("El motor de Kardex no devolvió resultado.");
        return new(reader.GetInt64(0), reader.GetDecimal(1), reader.GetDecimal(2), reader.GetDecimal(3), reader.GetBoolean(4));
    }

    public async Task<IReadOnlyList<HistoricalInventoryResponse>> GetInventoryAtAsync(long empresaId,DateOnly fecha,long? bodegaId,long? articuloId,CancellationToken cancellationToken)
    {
        await using var connection=await connections.OpenAsync(empresaId,false,cancellationToken);
        await using var command=connection.CreateCommand();
        command.CommandType=CommandType.StoredProcedure; command.CommandText="inv.usp_ConsultarInventarioAFecha";
        Add(command,"@EmpresaId",SqlDbType.BigInt,empresaId); Add(command,"@FechaCorte",SqlDbType.Date,fecha.ToDateTime(TimeOnly.MinValue));
        Add(command,"@BodegaId",SqlDbType.BigInt,bodegaId); Add(command,"@ArticuloId",SqlDbType.BigInt,articuloId);
        await using var reader=await command.ExecuteReaderAsync(cancellationToken);
        var result=new List<HistoricalInventoryResponse>();
        while(await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetInt64(0),reader.GetInt64(1),reader.GetString(2),reader.GetString(3),reader.GetDecimal(4),reader.GetDecimal(5),reader.GetDecimal(6)));
        return result;
    }

    public async Task<IReadOnlyList<SerializedUnitResponse>> GetSerializedUnitsAsync(long empresaId,long? bodegaId,long? articuloId,string? estado,string? q,CancellationToken cancellationToken)
    {
        await using var connection=await connections.OpenAsync(empresaId,false,cancellationToken);
        await using var command=connection.CreateCommand();
        command.CommandText="""
            SELECT s.UnidadSerializadaId,s.UnidadGuid,s.ArticuloId,a.Codigo,a.Descripcion,s.Estado,s.BodegaActualId,b.Nombre,
                   MAX(CASE WHEN i.Tipo='SERIAL' THEN i.Valor END),MAX(CASE WHEN i.Tipo='MOTOR' THEN i.Valor END),
                   MAX(CASE WHEN i.Tipo='CHASIS' THEN i.Valor END),MAX(CASE WHEN i.Tipo='VIN' THEN i.Valor END),MAX(CASE WHEN i.Tipo='PLACA' THEN i.Valor END)
            FROM inv.UnidadSerializada s JOIN inv.Articulo a ON a.EmpresaId=s.EmpresaId AND a.ArticuloId=s.ArticuloId
            LEFT JOIN inv.Bodega b ON b.EmpresaId=s.EmpresaId AND b.BodegaId=s.BodegaActualId
            LEFT JOIN inv.UnidadIdentificador i ON i.EmpresaId=s.EmpresaId AND i.UnidadSerializadaId=s.UnidadSerializadaId
            WHERE s.EmpresaId=@EmpresaId AND (@BodegaId IS NULL OR s.BodegaActualId=@BodegaId) AND (@Estado IS NULL OR s.Estado=@Estado)
              AND (@ArticuloId IS NULL OR s.ArticuloId=@ArticuloId)
              AND (@Q IS NULL OR a.Codigo LIKE '%'+@Q+'%' OR a.Descripcion LIKE '%'+@Q+'%' OR EXISTS(SELECT 1 FROM inv.UnidadIdentificador f WHERE f.EmpresaId=s.EmpresaId AND f.UnidadSerializadaId=s.UnidadSerializadaId AND f.Valor LIKE '%'+@Q+'%'))
            GROUP BY s.UnidadSerializadaId,s.UnidadGuid,s.ArticuloId,a.Codigo,a.Descripcion,s.Estado,s.BodegaActualId,b.Nombre
            ORDER BY a.Codigo,s.UnidadSerializadaId;
            """;
        Add(command,"@EmpresaId",SqlDbType.BigInt,empresaId); Add(command,"@BodegaId",SqlDbType.BigInt,bodegaId); Add(command,"@Estado",SqlDbType.VarChar,string.IsNullOrWhiteSpace(estado)?null:estado,20);Add(command,"@Q",SqlDbType.NVarChar,string.IsNullOrWhiteSpace(q)?null:q.Trim(),120);
        Add(command,"@ArticuloId",SqlDbType.BigInt,articuloId);
        await using var reader=await command.ExecuteReaderAsync(cancellationToken);
        var result=new List<SerializedUnitResponse>();
        while(await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetInt64(0),reader.GetGuid(1),reader.GetInt64(2),reader.GetString(3),reader.GetString(4),reader.GetString(5),reader.IsDBNull(6)?null:reader.GetInt64(6),reader.IsDBNull(7)?null:reader.GetString(7),reader.IsDBNull(8)?null:reader.GetString(8),reader.IsDBNull(9)?null:reader.GetString(9),reader.IsDBNull(10)?null:reader.GetString(10),reader.IsDBNull(11)?null:reader.GetString(11),reader.IsDBNull(12)?null:reader.GetString(12)));
        return result;
    }

    private static void Add(SqlCommand command, string name, SqlDbType type, object? value, int size = 0)
    {
        var parameter = size > 0 ? new SqlParameter(name, type, size) : new SqlParameter(name, type);
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    private static void AddDecimal(SqlCommand command, string name, decimal value, byte precision, byte scale)
    {
        command.Parameters.Add(new SqlParameter(name, SqlDbType.Decimal) { Precision = precision, Scale = scale, Value = value });
    }
}
