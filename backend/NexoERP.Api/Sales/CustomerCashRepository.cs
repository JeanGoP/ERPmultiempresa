using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

namespace NexoERP.Api.Sales;

public sealed record CashReceiptApplication(long FacturaVentaId,decimal Valor,long? FacturaVentaCuotaId=null,
    ZeusObligationKey? ObligacionZeus=null);
public sealed record CashReceiptConcept(string Codigo,decimal Valor,string? CuentaZeus=null);
public sealed record CashReceiptInput(Guid OperacionGuid,long SucursalId,long ClienteId,DateOnly FechaContable,
    string Tipo,string MedioPago,string? Referencia,string Concepto,decimal Total,string? CuentaContrapartida,
    CashReceiptApplication[] Aplicaciones,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool PagoExtraordinarioRefinanciacion=false,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] CashReceiptConcept[]? Conceptos=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] decimal InteresMora=0,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] decimal IngresoRetencionMoto=0,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] decimal DescuentoProntoPago=0,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] decimal RetencionClienteValor=0,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? CuentaRetencionCliente=null);

public sealed record ExtraordinaryRefinancingPaymentInput(Guid OperacionGuid,DateOnly FechaContable,
    string MedioPago,string? Referencia,string Concepto,decimal Valor);

public sealed class CustomerCashRepository(TenantConnectionFactory connections,ZeusHistoricalPortfolio historical,ZeusTransport zeus)
{
    public async Task<object> RefinancingPaymentsAsync(long company,long invoiceId,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,"""
            SELECT r.ReciboCajaId,r.FechaContable,r.Total,r.ZeusEstado,r.ZeusFuente,r.ZeusDocumento,r.ZeusError,r.MedioPago
            FROM cxc.ReciboCaja r
            WHERE r.EmpresaId=@E AND r.Tipo='CARTERA'
                AND JSON_VALUE(r.Contenido,'$.PagoExtraordinarioRefinanciacion')='true'
                AND EXISTS(SELECT 1 FROM cxc.ReciboCajaAplicacion a WHERE a.EmpresaId=r.EmpresaId
                    AND a.ReciboCajaId=r.ReciboCajaId AND a.FacturaVentaId=@Invoice)
            ORDER BY r.ReciboCajaId DESC
            """,company);
        ZeusRepository.Add(q,"@Invoice",invoiceId);
        var items=new List<object>();await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))items.Add(new{id=r.GetInt64(0),fecha=r.GetDateTime(1).ToString("yyyy-MM-dd"),valor=r.GetDecimal(2),zeusEstado=r.GetString(3),fuente=r.IsDBNull(4)?null:r.GetString(4),documento=r.IsDBNull(5)?null:r.GetString(5),error=r.IsDBNull(6)?null:r.GetString(6),medioPago=r.GetString(7)});
        return new{items};
    }

    public async Task<object> ListAsync(long company,string? search,long? before,string? type,CancellationToken ct)
    {
        search=search?.Trim()??"";if(search.Length>100)throw new ArgumentException("Búsqueda demasiado larga.");
        type=type?.Trim().ToUpperInvariant()??"";
        if(type is not("" or "ANTICIPO" or "CARTERA" or "NORMAL"))throw new ArgumentException("El tipo de recibo no es válido.");
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,"""
            SELECT TOP(51) r.ReciboCajaId,r.FechaContable,r.Tipo,t.RazonSocial,r.Total,r.ZeusEstado,r.ZeusFuente,r.ZeusDocumento,r.ZeusError,r.Concepto,a.Saldo,
                r.ReversionEstado,r.ReversionFuente,r.ReversionDocumento,r.ReversionError,r.ReversionMotivo,
                (SELECT d.Codigo codigo,d.Valor valor,d.CuentaZeus cuentaZeus FROM cxc.ReciboCajaConcepto d WHERE d.EmpresaId=r.EmpresaId AND d.ReciboCajaId=r.ReciboCajaId ORDER BY d.LineaId FOR JSON PATH) AS ConceptosJson,
                r.MoraTasaPct,r.MoraCalculada,r.MoraValor,r.IngresoRetencionMoto,r.DescuentoProntoPago,
                r.RetencionClienteValor,r.CuentaRetencionCliente
            FROM cxc.ReciboCaja r JOIN ter.Tercero t ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.ClienteId
            LEFT JOIN cxc.AnticipoCliente a ON a.EmpresaId=r.EmpresaId AND a.ReciboCajaId=r.ReciboCajaId
            WHERE r.EmpresaId=@E AND (@Type='' OR r.Tipo=@Type) AND (@Before IS NULL OR r.ReciboCajaId<@Before)
              AND (@Q='' OR r.ReciboCajaId=TRY_CONVERT(bigint,@Q) OR t.RazonSocial LIKE '%'+@Q+'%'
                   OR t.NumeroIdentificacion LIKE '%'+@Q+'%' OR r.ZeusDocumento LIKE '%'+@Q+'%'
                   OR r.Concepto LIKE '%'+@Q+'%')
            ORDER BY r.ReciboCajaId DESC;
            """,company);
        q.Parameters.Add("@Q",SqlDbType.NVarChar,100).Value=search;
        q.Parameters.Add("@Type",SqlDbType.VarChar,12).Value=type;
        q.Parameters.Add("@Before",SqlDbType.BigInt).Value=(object?)before??DBNull.Value;
        var list=new List<object>();long? next=null;await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))
        {
            if(list.Count==50)return new{items=list,siguiente=next};
            next=r.GetInt64(0);list.Add(new{id=next,fecha=r.GetDateTime(1).ToString("yyyy-MM-dd"),tipo=r.GetString(2),cliente=r.GetString(3),total=r.GetDecimal(4),zeusEstado=r.GetString(5),fuente=r.IsDBNull(6)?null:r.GetString(6),documento=r.IsDBNull(7)?null:r.GetString(7),error=r.IsDBNull(8)?null:r.GetString(8),concepto=r.GetString(9),saldoAnticipo=r.IsDBNull(10)?(decimal?)null:r.GetDecimal(10),reversionEstado=r.IsDBNull(11)?null:r.GetString(11),reversionFuente=r.IsDBNull(12)?null:r.GetString(12),reversionDocumento=r.IsDBNull(13)?null:r.GetString(13),reversionError=r.IsDBNull(14)?null:r.GetString(14),reversionMotivo=r.IsDBNull(15)?null:r.GetString(15),conceptos=r.IsDBNull(16)?[]:JsonSerializer.Deserialize<CashReceiptConcept[]>(r.GetString(16),new JsonSerializerOptions(JsonSerializerDefaults.Web))??[],moraTasaPct=r.GetDecimal(17),moraCalculada=r.GetDecimal(18),moraValor=r.GetDecimal(19),ingresoRetencionMoto=r.GetDecimal(20),descuentoProntoPago=r.GetDecimal(21),retencionClienteValor=r.GetDecimal(22),cuentaRetencionCliente=r.IsDBNull(23)?null:r.GetString(23)});
        }
        return new{items=list,siguiente=(long?)null};
    }
    public async Task<object> OptionsAsync(long company,long? customer,string? search,CancellationToken ct)
    {
        search=search?.Trim()??"";
        if(search.Length>100)throw new ArgumentException("La búsqueda admite máximo 100 caracteres.");
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,"""
            SELECT SucursalId,Codigo,Nombre FROM inv.vPuntoVentaBodega WHERE EmpresaId=@E AND Activa=1 ORDER BY Codigo;
            SELECT TOP(50) t.TerceroId,t.NumeroIdentificacion,t.RazonSocial FROM ter.Tercero t
            JOIN ven.ClientePerfil p ON p.EmpresaId=t.EmpresaId AND p.TerceroId=t.TerceroId
            WHERE t.EmpresaId=@E AND t.Activo=1 AND (@Q='' OR t.RazonSocial LIKE '%'+@Q+'%' OR t.NumeroIdentificacion LIKE '%'+@Q+'%' OR t.TerceroId=@C)
            ORDER BY CASE WHEN t.TerceroId=@C THEN 0 ELSE 1 END,t.RazonSocial;
            SELECT f.FacturaVentaId,f.Numero,f.FechaContable,COALESCE(c.FechaVencimiento,f.Vencimiento),
                COALESCE(c.ValorOriginal,f.Total),COALESCE(c.SaldoPendiente,f.SaldoPendiente),f.ZeusEstado,
                c.FacturaVentaCuotaId,c.NumeroCuota,f.ClaseCartera,c.TipoCuota
            FROM ven.FacturaVenta f LEFT JOIN ven.FacturaVentaCuota c ON c.EmpresaId=f.EmpresaId AND c.FacturaVentaId=f.FacturaVentaId AND c.PlanVersion=f.PlanVersion AND c.EstadoPlan='ACTIVA'
            WHERE f.EmpresaId=@E AND f.ClienteId=@C AND f.SaldoPendiente>0 AND f.RefinanciacionEstado='LIBRE'
                AND (c.FacturaVentaCuotaId IS NULL OR c.SaldoPendiente>0)
            ORDER BY COALESCE(c.FechaVencimiento,f.Vencimiento),f.FacturaVentaId,c.NumeroCuota;
            SELECT a.ReciboCajaId,a.Saldo,r.Concepto,r.FechaContable,r.ZeusEstado
            FROM cxc.AnticipoCliente a JOIN cxc.ReciboCaja r ON r.EmpresaId=a.EmpresaId AND r.ReciboCajaId=a.ReciboCajaId
            WHERE a.EmpresaId=@E AND a.ClienteId=@C AND a.Saldo>0 ORDER BY a.ReciboCajaId;
            SELECT SucursalId,MedioPago,Cuenta,Nombre FROM cxp.EgresoCuentaSucursal WHERE EmpresaId=@E;
            SELECT l.FacturaVentaId,l.FacturaVentaLineaId,a.Descripcion,l.Cantidad,
                MAX(CASE WHEN ui.Tipo='CHASIS' THEN ui.Valor END) AS Chasis,
                MAX(CASE WHEN ui.Tipo='VIN' THEN ui.Valor END) AS Vin,
                MAX(CASE WHEN ui.Tipo='SERIAL' THEN ui.Valor END) AS Serial
            FROM ven.FacturaVentaLinea l
            JOIN ven.FacturaVenta f ON f.EmpresaId=l.EmpresaId AND f.FacturaVentaId=l.FacturaVentaId
            JOIN inv.Articulo a ON a.EmpresaId=l.EmpresaId AND a.ArticuloId=l.ArticuloId
            OUTER APPLY OPENJSON(l.UnidadesJson) unit
            LEFT JOIN inv.UnidadSerializada serial ON serial.EmpresaId=l.EmpresaId
                AND serial.UnidadSerializadaId=TRY_CONVERT(bigint,unit.[value]) AND serial.ArticuloId=l.ArticuloId
            LEFT JOIN inv.UnidadIdentificador ui ON ui.EmpresaId=serial.EmpresaId AND ui.UnidadSerializadaId=serial.UnidadSerializadaId
            WHERE f.EmpresaId=@E AND f.ClienteId=@C AND f.SaldoPendiente>0 AND f.RefinanciacionEstado='LIBRE'
            GROUP BY l.FacturaVentaId,l.FacturaVentaLineaId,a.Descripcion,l.Cantidad,unit.[key]
            ORDER BY l.FacturaVentaId,l.FacturaVentaLineaId,unit.[key];
            SELECT OrdenCobroCartera,MoraMensualPct FROM core.Empresa WHERE EmpresaId=@E;
            """,company);
        q.Parameters.Add("@Q",SqlDbType.NVarChar,100).Value=search;
        q.Parameters.Add("@C",SqlDbType.BigInt).Value=(object?)customer??DBNull.Value;
        var branches=new List<object>();var clients=new List<object>();
        var invoices=new List<(long Id,string Numero,string Fecha,string Vence,decimal Total,decimal Saldo,string ZeusEstado,long? CuotaId,int? NumeroCuota,string ClaseCartera,string TipoCuota)>();
        var advances=new List<object>();var accounts=new List<object>();
        await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))branches.Add(new{id=r.GetInt64(0),codigo=r.GetString(1),nombre=r.GetString(2)});
        await r.NextResultAsync(ct);while(await r.ReadAsync(ct))clients.Add(new{id=r.GetInt64(0),identificacion=r.GetString(1),nombre=r.GetString(2)});
        await r.NextResultAsync(ct);while(await r.ReadAsync(ct))
            invoices.Add((r.GetInt64(0),r.GetString(1),r.GetDateTime(2).ToString("yyyy-MM-dd"),r.GetDateTime(3).ToString("yyyy-MM-dd"),r.GetDecimal(4),r.GetDecimal(5),r.GetString(6),r.IsDBNull(7)?null:r.GetInt64(7),r.IsDBNull(8)?null:r.GetInt32(8),r.GetString(9),r.IsDBNull(10)?"ORDINARIA":r.GetString(10)));
        await r.NextResultAsync(ct);while(await r.ReadAsync(ct))advances.Add(new{id=r.GetInt64(0),saldo=r.GetDecimal(1),concepto=r.GetString(2),fecha=r.GetDateTime(3).ToString("yyyy-MM-dd"),zeusEstado=r.GetString(4)});
        await r.NextResultAsync(ct);while(await r.ReadAsync(ct))accounts.Add(new{sucursalId=r.GetInt64(0),medioPago=r.GetString(1),cuenta=r.GetString(2),nombre=r.GetString(3)});
        var productLines=new Dictionary<long,(long InvoiceId,string Name,decimal Quantity,List<(string? Chassis,string? Vin,string? Serial)> Units)>();
        await r.NextResultAsync(ct);while(await r.ReadAsync(ct))
        {
            var lineId=r.GetInt64(1);
            if(!productLines.TryGetValue(lineId,out var line))
            {
                line=(r.GetInt64(0),r.GetString(2),r.GetDecimal(3),[]);
                productLines.Add(lineId,line);
            }
            if(!r.IsDBNull(4)||!r.IsDBNull(5)||!r.IsDBNull(6))
                line.Units.Add((r.IsDBNull(4)?null:r.GetString(4),r.IsDBNull(5)?null:r.GetString(5),r.IsDBNull(6)?null:r.GetString(6)));
        }
        var productsByInvoice=productLines.OrderBy(x=>x.Key).GroupBy(x=>x.Value.InvoiceId)
            .ToDictionary(g=>g.Key,g=>(object)g.Select(x=>new{nombre=x.Value.Name,cantidad=x.Value.Quantity,
                unidades=x.Value.Units.Select(u=>new{chasis=u.Chassis,vin=u.Vin,serial=u.Serial}).ToArray()}).ToArray());
        var pending=invoices.Select(x=>new{id=x.Id,numero=x.Numero,fecha=x.Fecha,vence=x.Vence,total=x.Total,saldo=x.Saldo,
            zeusEstado=x.ZeusEstado,cuotaId=x.CuotaId,numeroCuota=x.NumeroCuota,claseCartera=x.ClaseCartera,tipoCuota=x.TipoCuota,
            articulos=productsByInvoice.TryGetValue(x.Id,out var products)?products:Array.Empty<object>()}).ToArray();
        await r.NextResultAsync(ct);
        if(!await r.ReadAsync(ct))throw new InvalidOperationException("La empresa ya no existe.");
        var collectionOrder=r.GetString(0);
        var lateRate=r.GetDecimal(1);
        return new{sucursales=branches,clientes=clients,facturas=pending,anticipos=advances,cuentas=accounts,ordenCobroCartera=collectionOrder,moraMensualPct=lateRate};
    }

    public async Task<object> PostExtraordinaryRefinancingAsync(long company,long invoiceId,ExtraordinaryRefinancingPaymentInput payment,long user,CancellationToken ct)
    {
        if(payment.Valor<=0||decimal.Round(payment.Valor,2)!=payment.Valor)
            throw new ArgumentException("El pago extraordinario debe ser positivo y tener máximo dos decimales.");
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,"""
            SELECT r.ReciboCajaId,r.Contenido,r.ZeusEstado,
                (SELECT COUNT(DISTINCT a.FacturaVentaId) FROM cxc.ReciboCajaAplicacion a WHERE a.EmpresaId=r.EmpresaId AND a.ReciboCajaId=r.ReciboCajaId),
                (SELECT MIN(a.FacturaVentaId) FROM cxc.ReciboCajaAplicacion a WHERE a.EmpresaId=r.EmpresaId AND a.ReciboCajaId=r.ReciboCajaId)
            FROM cxc.ReciboCaja r WHERE r.EmpresaId=@E AND r.OperacionGuid=@Key;
            """,company);
        ZeusRepository.Add(q,"@Key",payment.OperacionGuid);
        await using(var previous=await q.ExecuteReaderAsync(ct))if(await previous.ReadAsync(ct))
        {
            var prior=JsonSerializer.Deserialize<CashReceiptInput>(previous.GetString(1));
            if(prior?.PagoExtraordinarioRefinanciacion!=true||prior.FechaContable!=payment.FechaContable||
               prior.MedioPago!=payment.MedioPago||prior.Referencia?.Trim()!=payment.Referencia?.Trim()||
               prior.Concepto!=payment.Concepto||prior.Total!=payment.Valor||previous.GetInt32(3)!=1||previous.GetInt64(4)!=invoiceId)
                throw new ArgumentException("La clave de operación ya corresponde a otro recibo.");
            return new{id=previous.GetInt64(0),zeusEstado=previous.GetString(2),repetido=true};
        }
        q.CommandText="""
            SELECT SucursalId,ClienteId,SaldoPendiente,ZeusEstado,RefinanciacionEstado
            FROM ven.FacturaVenta WHERE EmpresaId=@E AND FacturaVentaId=@Invoice;
            SELECT c.FacturaVentaCuotaId,c.SaldoPendiente
            FROM ven.FacturaVentaCuota c JOIN ven.FacturaVenta f ON f.EmpresaId=c.EmpresaId AND f.FacturaVentaId=c.FacturaVentaId
            WHERE c.EmpresaId=@E AND c.FacturaVentaId=@Invoice AND c.PlanVersion=f.PlanVersion
                AND c.EstadoPlan='ACTIVA' AND c.SaldoPendiente>0
            ORDER BY c.FechaVencimiento,c.NumeroCuota;
            """;
        ZeusRepository.Add(q,"@Invoice",invoiceId);
        long branch,client;decimal balance;var installments=new List<(long Id,decimal Balance)>();
        await using(var r=await q.ExecuteReaderAsync(ct))
        {
            if(!await r.ReadAsync(ct)||r.GetString(3)!="CONTABILIZADO"||r.GetString(4)!="LIBRE")
                throw new ArgumentException("La factura debe estar confirmada en contabilidad y libre para refinanciar.");
            branch=r.GetInt64(0);client=r.GetInt64(1);balance=r.GetDecimal(2);
            await r.NextResultAsync(ct);
            while(await r.ReadAsync(ct))installments.Add((r.GetInt64(0),r.GetDecimal(1)));
        }
        if(payment.Valor>=balance||installments.Sum(x=>x.Balance)!=balance||installments.Count>120)
            throw new ArgumentException("El abono debe dejar saldo positivo y coincidir con las cuotas vigentes.");
        q.CommandText="""
            SELECT TOP(1) r.ZeusEstado FROM cxc.ReciboCajaAplicacion a
            JOIN cxc.ReciboCaja r ON r.EmpresaId=a.EmpresaId AND r.ReciboCajaId=a.ReciboCajaId
            WHERE a.EmpresaId=@E AND a.FacturaVentaId=@Invoice AND r.ZeusEstado<>'CONTABILIZADO'
            ORDER BY r.ReciboCajaId DESC
            """;
        if(await q.ExecuteScalarAsync(ct) is string pending)
            throw new ArgumentException($"Hay un recibo de esta factura pendiente en el sistema contable ({pending}). Confírmalo o concílialo antes de otro abono.");
        var remaining=payment.Valor;var applications=new List<CashReceiptApplication>();
        foreach(var installment in installments)
        {
            if(remaining==0)break;
            var applied=Math.Min(remaining,installment.Balance);
            applications.Add(new(invoiceId,applied,installment.Id));remaining-=applied;
        }
        var receipt=new CashReceiptInput(payment.OperacionGuid,branch,client,payment.FechaContable,"CARTERA",
            payment.MedioPago,payment.Referencia,payment.Concepto,payment.Valor,null,applications.ToArray(),true);
        return await PostAsync(company,receipt,user,ct,true);
    }

    public async Task<object> PostAsync(long company,CashReceiptInput input,long user,CancellationToken ct,bool allowExtraordinaryRefinancing=false)
    {
        if(input.PagoExtraordinarioRefinanciacion&&!allowExtraordinaryRefinancing)
            throw new ArgumentException("El pago extraordinario solo se registra desde la refinanciación.");
        if(input.OperacionGuid==Guid.Empty||input.SucursalId<=0||input.ClienteId<=0||input.FechaContable.Year<2000)
            throw new ArgumentException("Selecciona bodega, cliente y fecha contable.");
        if(input.Tipo is not("ANTICIPO" or "CARTERA" or "NORMAL")||input.MedioPago is not("EFECTIVO" or "TRANSFERENCIA" or "CHEQUE"))
            throw new ArgumentException("Tipo de recibo o medio de pago no válido.");
        if(input.Total<=0||input.Total>1_000_000_000_000m||decimal.Round(input.Total,2)!=input.Total)
            throw new ArgumentException("El valor del recibo debe ser positivo y tener máximo dos decimales.");
        if(input.InteresMora<0||input.InteresMora>input.Total||decimal.Round(input.InteresMora,2)!=input.InteresMora)
            throw new ArgumentException("El interés de mora debe ser un valor positivo o cero, con máximo dos decimales.");
        if(input.IngresoRetencionMoto<0||input.IngresoRetencionMoto>input.Total||decimal.Round(input.IngresoRetencionMoto,2)!=input.IngresoRetencionMoto)
            throw new ArgumentException("Otros ingresos debe ser un valor positivo o cero, con máximo dos decimales.");
        if(input.DescuentoProntoPago<0||decimal.Round(input.DescuentoProntoPago,2)!=input.DescuentoProntoPago)
            throw new ArgumentException("El descuento por pronto pago debe ser positivo o cero, con máximo dos decimales.");
        if(input.RetencionClienteValor<0||input.RetencionClienteValor>1_000_000_000_000m||decimal.Round(input.RetencionClienteValor,2)!=input.RetencionClienteValor)
            throw new ArgumentException("La retención del cliente debe ser positiva o cero, con máximo dos decimales.");
        if(input.Tipo!="NORMAL"&&(input.RetencionClienteValor!=0||!string.IsNullOrWhiteSpace(input.CuentaRetencionCliente)))
            throw new ArgumentException("La retención practicada por el cliente solo corresponde a recibos normales.");
        if(input.Tipo=="NORMAL"&&(input.RetencionClienteValor>0)!=!string.IsNullOrWhiteSpace(input.CuentaRetencionCliente))
            throw new ArgumentException("Indica el valor retenido y su cuenta contable, o deja ambos campos vacíos.");
        if(input.Tipo=="NORMAL"&&input.RetencionClienteValor>0&&
            (input.Total+input.RetencionClienteValor>1_000_000_000_000m||input.CuentaRetencionCliente!.Trim().Length>16||
             !input.CuentaRetencionCliente.Trim().StartsWith("13",StringComparison.Ordinal)||
             input.CuentaRetencionCliente.Trim()==input.CuentaContrapartida?.Trim()))
            throw new ArgumentException("Selecciona una cuenta de retención de clase 13, distinta de la contrapartida, y verifica el valor del recibo.");
        if(string.IsNullOrWhiteSpace(input.Concepto)||input.Concepto.Length>300||input.Referencia?.Length>20)
            throw new ArgumentException("Escribe un concepto y una referencia válida.");
        if(input.MedioPago!="EFECTIVO"&&string.IsNullOrWhiteSpace(input.Referencia))
            throw new ArgumentException("Indica la referencia de la transferencia o el número de cheque.");
        var applications=input.Aplicaciones??[];
        var localApplications=applications.Where(a=>a.ObligacionZeus is null).ToArray();
        var historicalApplications=applications.Where(a=>a.ObligacionZeus is not null).ToArray();
        if(input.Tipo=="CARTERA")
        {
            if(applications.Length is <1 or >120||applications.Any(a=>a.Valor<=0||decimal.Round(a.Valor,2)!=a.Valor
                    ||a.ObligacionZeus is null&&a.FacturaVentaId<=0
                    ||a.ObligacionZeus is not null&&(a.FacturaVentaId!=0||a.FacturaVentaCuotaId is not null))
                ||localApplications.GroupBy(a=>(a.FacturaVentaId,a.FacturaVentaCuotaId)).Any(g=>g.Count()>1)
                ||historicalApplications.GroupBy(a=>a.ObligacionZeus).Any(g=>g.Count()>1)
                ||localApplications.Length>0&&historicalApplications.Length>0
                ||input.DescuentoProntoPago>=applications.Sum(a=>a.Valor)
                ||applications.Sum(a=>a.Valor)+input.InteresMora+input.IngresoRetencionMoto-input.DescuentoProntoPago!=input.Total)
                throw new ArgumentException("Revisa las cuotas y valores. Las cuotas históricas se cobran en un recibo separado.");
        }
        else if(applications.Length!=0)throw new ArgumentException("Solo un recaudo de cartera puede aplicar facturas.");
        if(input.Tipo!="CARTERA"&&input.InteresMora!=0)throw new ArgumentException("El interés de mora solo se cobra al recaudar cuotas.");
        if(input.Tipo!="CARTERA"&&input.IngresoRetencionMoto!=0)throw new ArgumentException("Otros ingresos solo se cobran al recaudar cuotas.");
        if(input.Tipo!="CARTERA"&&input.DescuentoProntoPago!=0)throw new ArgumentException("El descuento por pronto pago solo se aplica al recaudar cuotas.");
        if(input.Tipo=="NORMAL"&&string.IsNullOrWhiteSpace(input.CuentaContrapartida))
            throw new ArgumentException("Selecciona la cuenta de ingreso para el recibo normal.");
        if(input.Tipo!="NORMAL"&&!string.IsNullOrWhiteSpace(input.CuentaContrapartida))
            throw new ArgumentException("La cuenta de anticipo/cartera se toma de la configuración, no se digita.");
        var advanceLines=input.Tipo=="ANTICIPO"?CashReceiptAdvancePolicy.Normalize(input.Conceptos,input.Total):[];
        if(input.Tipo!="ANTICIPO"&&input.Conceptos is {Length:>0})
            throw new ArgumentException("El desglose de anticipos solo corresponde a recibos de anticipo.");
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var q=ZeusRepository.Command(c,"SELECT ReciboCajaId,Contenido FROM cxc.ReciboCaja WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND OperacionGuid=@Key",company,tx);
        ZeusRepository.Add(q,"@Key",input.OperacionGuid);
        await using(var prior=await q.ExecuteReaderAsync(ct))
            if(await prior.ReadAsync(ct))
            {
                if(prior.GetString(1)!=JsonSerializer.Serialize(input))throw new ArgumentException("La clave de operación ya corresponde a otro recibo. Actualiza y vuelve a intentarlo.");
                var priorId=prior.GetInt64(0);await prior.CloseAsync();await tx.CommitAsync(ct);
                return new{id=priorId,estado="CONTABILIZADO",repetido=true};
            }
        ZeusRepository.Add(q,"@B",input.SucursalId);ZeusRepository.Add(q,"@C",input.ClienteId);
        ZeusRepository.Add(q,"@Date",input.FechaContable.ToDateTime(TimeOnly.MinValue));
        q.CommandText="SELECT COUNT(*) FROM core.PeriodoInventario WHERE EmpresaId=@E AND Estado IN('ABIERTO','REABIERTO') AND @Date BETWEEN FechaInicio AND FechaFin";
        if(Convert.ToInt32(await q.ExecuteScalarAsync(ct))!=1)throw new ArgumentException("Abre el período de la fecha contable antes de registrar el recibo.");
        q.CommandText="SELECT Nombre FROM inv.vPuntoVentaBodega WHERE EmpresaId=@E AND SucursalId=@B AND Activa=1";
        var branch=await q.ExecuteScalarAsync(ct) as string??throw new ArgumentException("Bodega inexistente o inactiva.");
        q.CommandText="SELECT t.RazonSocial,t.NumeroIdentificacion,p.ZeusEstado FROM ter.Tercero t JOIN ven.ClientePerfil p ON p.EmpresaId=t.EmpresaId AND p.TerceroId=t.TerceroId WHERE t.EmpresaId=@E AND t.TerceroId=@C AND t.Activo=1";
        string customer,identification;
        await using(var r=await q.ExecuteReaderAsync(ct))
        {
            if(!await r.ReadAsync(ct))throw new ArgumentException("Selecciona un cliente activo.");
            customer=r.GetString(0);identification=r.GetString(1);
            if(r.GetString(2) is not("TERCERO" or "CLIENTE"))throw new ArgumentException("Espera a que el tercero del cliente esté confirmado en contabilidad antes de recibir dinero.");
        }
        q.CommandText="SELECT Cuenta,Banco,MonedaZeus,Servidor,BaseDatos FROM cxp.EgresoCuentaSucursal WHERE EmpresaId=@E AND SucursalId=@B AND MedioPago=@Method";
        ZeusRepository.Add(q,"@Method",input.MedioPago);
        string cashAccount,bank,paymentCurrency,accountServer,accountDb;
        await using(var r=await q.ExecuteReaderAsync(ct))
        {
            if(!await r.ReadAsync(ct))throw new ArgumentException("Configura caja/banco para esta bodega y medio de pago en Integración contable.");
            cashAccount=r.GetString(0);bank=r.GetString(1);paymentCurrency=r.GetString(2);accountServer=r.GetString(3);accountDb=r.GetString(4);
        }
        q.CommandText="SELECT Configuracion FROM core.ZeusConfiguracion WHERE EmpresaId=@E";
        var settings=JsonSerializer.Deserialize<ZeusSettings>(await q.ExecuteScalarAsync(ct) as string??throw new ArgumentException("Configura la integración contable para esta empresa."))!;
        if(!settings.Habilitado)throw new ArgumentException("Habilita la integración contable antes de contabilizar recibos.");
        if(accountServer!=settings.ServidorEsperado||accountDb!=settings.BaseEsperada)
            throw new ArgumentException("La cuenta de caja/banco pertenece a otro destino contable. Configúrala nuevamente.");
        if(!(settings.FuentesAutomaticas??[]).Any(x=>x.Movimiento=="RECIBO_CAJA"&&x.SucursalId==input.SucursalId))
            throw new ArgumentException("Configura la fuente RECIBO_CAJA de esta bodega.");
        settings=ZeusRouting.Resolve(settings,input.SucursalId,"RECIBO_CAJA",branch);
        if(input.Tipo=="ANTICIPO")
        {
            foreach(var line in advanceLines.Where(x=>x.Codigo!="LIBRE"))
                if(ZeusJournal.GeneralAdvanceAccount(settings,line.Codigo=="ANTICIPO"?"ANTICIPO":"ANTICIPO_"+line.Codigo) is null)
                    throw new ArgumentException($"Configura la cuenta de {line.Codigo} en Integración → Configuración de empresa.");
            if(advanceLines.Any(x=>x.Codigo=="LIBRE"))
            {
                var chart=await zeus.AdvanceAccountsAsync(company,settings,ct);
                if(advanceLines.Where(x=>x.Codigo=="LIBRE").Any(x=>!chart.Any(a=>a.Codigo==x.CuentaZeus)))
                    throw new ArgumentException("Selecciona cuentas de detalle habilitadas y compatibles para los otros destinos del recibo.");
            }
        }
        if(input.Tipo=="NORMAL"&&(input.CuentaContrapartida!.Length>16||input.CuentaContrapartida==cashAccount))
            throw new ArgumentException("Selecciona una cuenta de ingreso válida, diferente de caja/banco.");
        if(input.RetencionClienteValor>0&&input.CuentaRetencionCliente!.Trim()==cashAccount)
            throw new ArgumentException("La cuenta de retención debe ser diferente de caja o banco.");
        q.CommandText="SELECT OrdenCobroCartera,MoraMensualPct FROM core.Empresa WITH(HOLDLOCK) WHERE EmpresaId=@E";
        string collectionOrder;decimal lateRate;
        await using(var companyReader=await q.ExecuteReaderAsync(ct))
        {
            if(!await companyReader.ReadAsync(ct))throw new InvalidOperationException("La empresa ya no existe.");
            collectionOrder=companyReader.GetString(0);lateRate=companyReader.GetDecimal(1);
        }
        var openInstallments=new List<CustomerPaymentPolicy.OpenInstallment>();
        if(input.Tipo=="CARTERA"&&localApplications.Length>0)
        {
            if(collectionOrder==CustomerPaymentPolicy.OldestAcrossInvoices)
            {
                q.CommandText="""
                    SELECT f.FacturaVentaId,ISNULL(c.FacturaVentaCuotaId,CONVERT(bigint,0)),
                        COALESCE(c.FechaVencimiento,f.Vencimiento),ISNULL(c.NumeroCuota,1),
                        COALESCE(c.SaldoPendiente,f.SaldoPendiente)
                    FROM ven.FacturaVenta f WITH(UPDLOCK,HOLDLOCK)
                    LEFT JOIN ven.FacturaVentaCuota c WITH(UPDLOCK,HOLDLOCK)
                        ON c.EmpresaId=f.EmpresaId AND c.FacturaVentaId=f.FacturaVentaId
                        AND c.PlanVersion=f.PlanVersion AND c.EstadoPlan='ACTIVA'
                    WHERE f.EmpresaId=@E AND f.ClienteId=@C AND f.ZeusEstado='CONTABILIZADO'
                        AND f.RefinanciacionEstado='LIBRE' AND f.FechaContable<=@Date AND f.SaldoPendiente>0
                        AND (c.SaldoPendiente>0 OR (c.FacturaVentaCuotaId IS NULL
                            AND NOT EXISTS(SELECT 1 FROM ven.FacturaVentaCuota prior
                                WHERE prior.EmpresaId=f.EmpresaId AND prior.FacturaVentaId=f.FacturaVentaId)))
                    ORDER BY COALESCE(c.FechaVencimiento,f.Vencimiento),f.FacturaVentaId,ISNULL(c.NumeroCuota,1)
                    """;
                await using(var due=await q.ExecuteReaderAsync(ct))while(await due.ReadAsync(ct))
                    openInstallments.Add(new(due.GetInt64(0),due.GetInt64(1),due.GetDateTime(2),due.GetInt32(3),due.GetDecimal(4)));
                CustomerPaymentPolicy.ValidateGlobalOrder(openInstallments,localApplications);
            }
            else
            {
                foreach(var invoiceId in localApplications.Select(x=>x.FacturaVentaId).Distinct())
                {
                    ZeusRepository.Add(q,"@Invoice",invoiceId);
                    q.CommandText="""
                        SELECT c.FacturaVentaId,c.FacturaVentaCuotaId,c.FechaVencimiento,c.NumeroCuota,c.SaldoPendiente
                        FROM ven.FacturaVentaCuota c WITH(UPDLOCK,HOLDLOCK)
                        JOIN ven.FacturaVenta f ON f.EmpresaId=c.EmpresaId AND f.FacturaVentaId=c.FacturaVentaId
                        WHERE c.EmpresaId=@E AND c.FacturaVentaId=@Invoice AND f.ClienteId=@C
                            AND c.PlanVersion=f.PlanVersion AND c.EstadoPlan='ACTIVA' AND c.SaldoPendiente>0
                        ORDER BY c.FechaVencimiento,c.NumeroCuota,c.FacturaVentaCuotaId
                        """;
                    await using(var due=await q.ExecuteReaderAsync(ct))while(await due.ReadAsync(ct))
                        openInstallments.Add(new(due.GetInt64(0),due.GetInt64(1),due.GetDateTime(2),due.GetInt32(3),due.GetDecimal(4)));
                    q.Parameters.RemoveAt("@Invoice");
                }
                CustomerPaymentPolicy.ValidateOrder(openInstallments,localApplications);
            }
        }
        var invoiceApplications=new List<ZeusCustomerInvoice>();
        if(localApplications.Length>0&&collectionOrder==CustomerPaymentPolicy.OldestAcrossInvoices)
        {
            var oldestHistorical=(await historical.ListAsync(company,input.ClienteId,false,ct))
                .Select(x=>DateOnly.TryParse(x.Clave.Vencimiento.Replace('/','-'),out var due)?due:(DateOnly?)null)
                .Where(x=>x.HasValue).Min();
            var firstLocal=openInstallments.Where(x=>localApplications.Any(a=>a.FacturaVentaId==x.InvoiceId&&
                (a.FacturaVentaCuotaId??0)==x.InstallmentId)).Min(x=>DateOnly.FromDateTime(x.DueDate));
            if(oldestHistorical is not null&&oldestHistorical<firstLocal)
                throw new ArgumentException("El cliente tiene una cuota anterior en el sistema contable. Recaúdala primero.");
        }
        foreach(var line in localApplications.OrderBy(x=>openInstallments.FirstOrDefault(d=>d.InvoiceId==x.FacturaVentaId&&d.InstallmentId==(x.FacturaVentaCuotaId??0))?.DueDate??DateTime.MinValue)
            .ThenBy(x=>x.FacturaVentaId).ThenBy(x=>x.FacturaVentaCuotaId))
        {
            ZeusRepository.Add(q,"@Invoice",line.FacturaVentaId);ZeusRepository.Add(q,"@Value",line.Valor);
            ZeusRepository.Add(q,"@Installment",(object?)line.FacturaVentaCuotaId??DBNull.Value);
            q.CommandText="SELECT COUNT(*) FROM cxc.ReciboCajaAplicacion a JOIN cxc.ReciboCaja r ON r.EmpresaId=a.EmpresaId AND r.ReciboCajaId=a.ReciboCajaId WHERE a.EmpresaId=@E AND a.FacturaVentaId=@Invoice AND r.ReversionEstado IN('PENDIENTE','ENVIANDO','INCIERTO')";
            if(Convert.ToInt32(await q.ExecuteScalarAsync(ct))!=0)
                throw new ArgumentException("Hay una reversión de recaudo en curso para esta factura. Espera su confirmación en el sistema contable.");
            q.CommandText="""
                SELECT f.SaldoPendiente,f.ZeusEstado,f.Numero,f.Vencimiento,f.Snapshot,c.SaldoPendiente,c.FechaVencimiento,
                    f.ZeusDocumento,
                    CASE WHEN EXISTS(SELECT 1 FROM ven.FacturaVentaCuota x WHERE x.EmpresaId=f.EmpresaId AND x.FacturaVentaId=f.FacturaVentaId) THEN 1 ELSE 0 END
                FROM ven.FacturaVenta f WITH(UPDLOCK,HOLDLOCK)
                LEFT JOIN ven.FacturaVentaCuota c WITH(UPDLOCK,HOLDLOCK)
                    ON c.EmpresaId=f.EmpresaId AND c.FacturaVentaId=f.FacturaVentaId AND c.FacturaVentaCuotaId=@Installment
                    AND c.PlanVersion=f.PlanVersion AND c.EstadoPlan='ACTIVA'
                WHERE f.EmpresaId=@E AND f.FacturaVentaId=@Invoice AND f.ClienteId=@C AND f.FechaContable<=@Date AND f.RefinanciacionEstado='LIBRE'
                """;
            await using(var reader=await q.ExecuteReaderAsync(ct))
            {
                if(!await reader.ReadAsync(ct)||reader.GetDecimal(0)<line.Valor||reader.GetString(1)!="CONTABILIZADO")
                    throw new ArgumentException("Una factura no pertenece al cliente, no tiene saldo suficiente o aún no fue confirmada en contabilidad.");
                if(line.FacturaVentaCuotaId.HasValue&&(reader.IsDBNull(5)||reader.GetDecimal(5)<line.Valor))
                    throw new ArgumentException("La cuota no pertenece a esta factura o su saldo cambió.");
                if(!line.FacturaVentaCuotaId.HasValue&&reader.GetInt32(8)!=0)
                    throw new ArgumentException("Selecciona una cuota concreta para aplicar el recaudo de esta factura.");
                if(reader.IsDBNull(4))throw new ArgumentException("La factura no tiene comprobante contable verificable.");
                var original=JsonSerializer.Deserialize<ZeusSnapshot>(reader.GetString(4))!;
                if(original.Configuracion.ServidorEsperado!=settings.ServidorEsperado||original.Configuracion.BaseEsperada!=settings.BaseEsperada)
                    throw new ArgumentException("La factura pertenece a otro destino contable. Concíliala antes de recaudar.");
                var dueDate=line.FacturaVentaCuotaId.HasValue?reader.GetDateTime(6):reader.GetDateTime(3);
                var account=original.ClienteDocumento?.CuentaCliente??throw new ArgumentException("La factura no tiene cuenta de cartera de cliente.");
                var invoiceNumber=reader.GetString(2);
                if(original.ClienteDocumento?.FacturaUsaConsecutivoZeus==true)
                {
                    if(reader.IsDBNull(7))throw new ArgumentException("La factura aún no tiene consecutivo confirmado en contabilidad.");
                    var document=reader.GetString(7).Trim();
                    if(document.Length!=10||!document.StartsWith(original.Configuracion.Serie,StringComparison.Ordinal)||!document[2..].All(char.IsDigit))
                        throw new ArgumentException("El consecutivo contable de la factura no coincide con su serie. Concíliala antes de recaudar.");
                    invoiceNumber=original.ClienteDocumento.CarteraConsecutivoCompleto?document:document[2..];
                }
                invoiceApplications.Add(new(line.FacturaVentaId,account,original.Configuracion.TipoFactura,invoiceNumber,original.Configuracion.UnidadNegocio,
                    dueDate,line.Valor));
            }
            q.Parameters.RemoveAt("@Invoice");q.Parameters.RemoveAt("@Value");q.Parameters.RemoveAt("@Installment");
        }
        string? historicalCode=null;
        if(historicalApplications.Length>0)
        {
            var available=await historical.ListAsync(company,input.ClienteId,false,ct);
            if(collectionOrder==CustomerPaymentPolicy.OldestAcrossInvoices)
            {
                q.CommandText="""
                    SELECT MIN(COALESCE(c.FechaVencimiento,f.Vencimiento))
                    FROM ven.FacturaVenta f LEFT JOIN ven.FacturaVentaCuota c
                      ON c.EmpresaId=f.EmpresaId AND c.FacturaVentaId=f.FacturaVentaId
                      AND c.PlanVersion=f.PlanVersion AND c.EstadoPlan='ACTIVA'
                    WHERE f.EmpresaId=@E AND f.ClienteId=@C AND f.ZeusEstado='CONTABILIZADO'
                      AND f.SaldoPendiente>0 AND (c.FacturaVentaCuotaId IS NULL OR c.SaldoPendiente>0)
                    """;
                var oldestLocal=await q.ExecuteScalarAsync(ct);
                var firstHistorical=historicalApplications.Min(x=>DateOnly.TryParse(x.ObligacionZeus?.Vencimiento?.Replace('/','-'),out var due)?due:DateOnly.MaxValue);
                if(oldestLocal is DateTime localDue&&DateOnly.FromDateTime(localDue)<firstHistorical)
                    throw new ArgumentException("El cliente tiene una cuota anterior de Nexo. Recaúdala primero.");
            }
            foreach(var line in historicalApplications)
            {
                var match=available.SingleOrDefault(x=>x.Clave==line.ObligacionZeus)
                    ??throw new ArgumentException("La cuota histórica ya no está abierta en el sistema contable. Actualiza la cartera.");
                if(match.Saldo<line.Valor)throw new ArgumentException("El abono supera el saldo del histórico contable.");
                var key=match.Clave;
                if(DateOnly.TryParse(match.FechaFactura.Replace('/','-'),out var invoiceDate)&&invoiceDate>input.FechaContable)
                    throw new ArgumentException("El recibo no puede anteceder la factura histórica.");
                if(key.Unidad.Length!=0)throw new ArgumentException("Esta cuota usa unidad adicional del sistema contable y aún no puede identificarse en el recibo.");
                if(historicalCode is not null&&historicalCode!=key.ClienteProveedor)
                    throw new ArgumentException("Las cuotas del recibo deben pertenecer al mismo código de cliente en el sistema contable.");
                historicalCode=key.ClienteProveedor;
                if(!DateTime.TryParseExact(key.Vencimiento,new[]{"yyyy/MM/dd","yyyy-MM-dd"},
                    System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var due))
                    throw new ArgumentException("El vencimiento histórico no es válido.");
                invoiceApplications.Add(new(0,key.Cuenta,key.Tipo,key.Numero,key.Bu,due,line.Valor,key.Referencia));
            }
            var ordered=available.Where(x=>x.Clave.ClienteProveedor==historicalCode).OrderBy(x=>x.Clave.Vencimiento).ThenBy(x=>x.Clave.Numero).ToArray();
            var selected=historicalApplications.ToDictionary(x=>x.ObligacionZeus!,x=>x.Valor);
            var blocked=new HashSet<(string,string,string,string)>();var globalBlocked=false;
            foreach(var due in ordered)
            {
                var group=(due.Clave.Cuenta,due.Clave.Tipo,due.Clave.Numero,due.Clave.Bu);
                var prior=collectionOrder==CustomerPaymentPolicy.OldestAcrossInvoices?globalBlocked:blocked.Contains(group);
                var paid=selected.TryGetValue(due.Clave,out var amount)&&amount==due.Saldo;
                if(prior&&selected.ContainsKey(due.Clave))throw new ArgumentException("Paga primero las cuotas anteriores del histórico contable.");
                if(!paid){if(collectionOrder==CustomerPaymentPolicy.OldestAcrossInvoices)globalBlocked=true;else blocked.Add(group);}
            }
        }
        var calculatedMora=LateInterestPolicy.Calculate(input.FechaContable,lateRate,
            invoiceApplications.Select(x=>(DateOnly.FromDateTime(x.Vencimiento),x.Valor)));
        if(input.InteresMora>0)
        {
            if(lateRate<=0||!invoiceApplications.Any(x=>DateOnly.FromDateTime(x.Vencimiento)<input.FechaContable))
                throw new ArgumentException("La mora requiere una tasa configurada y una cuota vencida en este recaudo.");
            if(ZeusJournal.GeneralLateInterestAccount(settings) is not {Cuenta:var lateAccount}||!lateAccount.StartsWith('4'))
                throw new ArgumentException("Configura la cuenta de ingreso por interés de mora en Integración → Configuración de empresa.");
        }
        if(input.IngresoRetencionMoto>0)
        {
            var retentionAccount=ZeusJournal.GeneralMotorcycleRetentionIncomeAccount(settings);
            if(retentionAccount is null||!retentionAccount.Cuenta.StartsWith('4'))
                throw new ArgumentException("Configura la cuenta de otros ingresos en Integración → Configuración de empresa.");
        }
        if(input.DescuentoProntoPago>0)
        {
            var discountAccount=ZeusJournal.GeneralEarlyPaymentDiscountAccount(settings);
            if(discountAccount is null||discountAccount.Cuenta[0] is not('4' or '5'))
                throw new ArgumentException("Configura una cuenta de descuento por pronto pago de clase 4 o 5 en Integración → Configuración de empresa.");
        }
        ZeusRepository.Add(q,"@Type",input.Tipo);ZeusRepository.Add(q,"@Concept",input.Concepto.Trim());
        ZeusRepository.Add(q,"@Ref",input.Referencia?.Trim()??"");ZeusRepository.Add(q,"@Total",input.Total);
        ZeusRepository.Add(q,"@LateRate",input.Tipo=="CARTERA"?lateRate:0m);ZeusRepository.Add(q,"@LateCalculated",calculatedMora);ZeusRepository.Add(q,"@LateValue",input.InteresMora);
        ZeusRepository.Add(q,"@RetentionIncome",input.IngresoRetencionMoto);
        ZeusRepository.Add(q,"@EarlyDiscount",input.DescuentoProntoPago);
        ZeusRepository.Add(q,"@CustomerWithholding",input.RetencionClienteValor);
        ZeusRepository.Add(q,"@CustomerWithholdingAccount",string.IsNullOrWhiteSpace(input.CuentaRetencionCliente)?DBNull.Value:input.CuentaRetencionCliente.Trim());
        ZeusRepository.Add(q,"@Contra",input.CuentaContrapartida?.Trim()??"");ZeusRepository.Add(q,"@Json",JsonSerializer.Serialize(input));ZeusRepository.Add(q,"@User",user);
        q.CommandText="INSERT cxc.ReciboCaja(EmpresaId,OperacionGuid,SucursalId,ClienteId,FechaContable,Tipo,MedioPago,Referencia,Concepto,CuentaContrapartida,Total,MoraTasaPct,MoraCalculada,MoraValor,IngresoRetencionMoto,DescuentoProntoPago,RetencionClienteValor,CuentaRetencionCliente,Contenido,CreadoPor) OUTPUT inserted.ReciboCajaId VALUES(@E,@Key,@B,@C,@Date,@Type,@Method,@Ref,@Concept,NULLIF(@Contra,''),@Total,@LateRate,@LateCalculated,@LateValue,@RetentionIncome,@EarlyDiscount,@CustomerWithholding,@CustomerWithholdingAccount,@Json,@User)";
        var id=Convert.ToInt64(await q.ExecuteScalarAsync(ct));ZeusRepository.Add(q,"@Id",id);
        if(input.Tipo=="ANTICIPO")
        {
            foreach(var line in advanceLines)
            {
                ZeusRepository.Add(q,"@Code",line.Codigo);ZeusRepository.Add(q,"@Value",line.Valor);
                ZeusRepository.Add(q,"@Account",(object?)line.CuentaZeus??DBNull.Value);
                q.CommandText="INSERT cxc.ReciboCajaConcepto(EmpresaId,ReciboCajaId,Codigo,Valor,CuentaZeus) VALUES(@E,@Id,@Code,@Value,@Account)";
                await q.ExecuteNonQueryAsync(ct);q.Parameters.RemoveAt("@Code");q.Parameters.RemoveAt("@Value");q.Parameters.RemoveAt("@Account");
            }
            var purchaseAdvance=CashReceiptAdvancePolicy.PurchaseAmount(advanceLines);
            if(purchaseAdvance>0)
            {
                ZeusRepository.Add(q,"@Advance",purchaseAdvance);
                q.CommandText="INSERT cxc.AnticipoCliente(EmpresaId,ReciboCajaId,ClienteId,Saldo) VALUES(@E,@Id,@C,@Advance)";
                await q.ExecuteNonQueryAsync(ct);q.Parameters.RemoveAt("@Advance");
            }
        }
        foreach(var line in localApplications)
        {
            q.Parameters.Add("@Invoice",SqlDbType.BigInt).Value=line.FacturaVentaId;
            q.Parameters.Add("@Value",SqlDbType.Decimal).Value=line.Valor;
            q.Parameters.Add("@Installment",SqlDbType.BigInt).Value=(object?)line.FacturaVentaCuotaId??DBNull.Value;
            q.CommandText="""
                UPDATE ven.FacturaVenta SET SaldoPendiente=SaldoPendiente-@Value WHERE EmpresaId=@E AND FacturaVentaId=@Invoice AND ClienteId=@C AND RefinanciacionEstado='LIBRE' AND SaldoPendiente>=@Value;
                IF @@ROWCOUNT<>1 THROW 52310,'El saldo de la factura cambió. Actualiza antes de cobrar.',1;
                IF @Installment IS NOT NULL
                BEGIN
                    UPDATE ven.FacturaVentaCuota SET SaldoPendiente=SaldoPendiente-@Value
                    WHERE EmpresaId=@E AND FacturaVentaId=@Invoice AND FacturaVentaCuotaId=@Installment AND EstadoPlan='ACTIVA' AND SaldoPendiente>=@Value;
                    IF @@ROWCOUNT<>1 THROW 52310,'El saldo de la cuota cambió. Actualiza antes de cobrar.',1;
                END;
                INSERT cxc.ReciboCajaAplicacion(EmpresaId,ReciboCajaId,FacturaVentaId,FacturaVentaCuotaId,Valor)
                VALUES(@E,@Id,@Invoice,@Installment,@Value);
                """;
            await q.ExecuteNonQueryAsync(ct);q.Parameters.RemoveAt("@Invoice");q.Parameters.RemoveAt("@Value");q.Parameters.RemoveAt("@Installment");
        }
        var movements=invoiceApplications.Select(x=>new ZeusMovement(new ZeusAccount("CLIENTE",x.Cuenta),-x.Valor)).ToList();
        if(input.Tipo=="ANTICIPO")foreach(var line in advanceLines)
        {
            var concept=line.Codigo=="ANTICIPO"?"ANTICIPO":"ANTICIPO_"+line.Codigo;
            var account=line.Codigo=="LIBRE"?line.CuentaZeus!:ZeusJournal.GeneralAdvanceAccount(settings,concept)!.Cuenta;
            movements.Add(new(new ZeusAccount(concept,account),-line.Valor));
        }
        if(input.Tipo=="NORMAL")
        {
            movements.Add(new(new ZeusAccount("INGRESO",input.CuentaContrapartida!.Trim()),-(input.Total+input.RetencionClienteValor)));
            if(input.RetencionClienteValor>0)movements.Add(new(new ZeusAccount("RETENCION_CLIENTE",input.CuentaRetencionCliente!.Trim()),input.RetencionClienteValor));
        }
        if(input.InteresMora>0)movements.Add(new(ZeusJournal.GeneralLateInterestAccount(settings)!,-input.InteresMora));
        if(input.IngresoRetencionMoto>0)movements.Add(new(ZeusJournal.GeneralMotorcycleRetentionIncomeAccount(settings)!,-input.IngresoRetencionMoto));
        if(input.DescuentoProntoPago>0)movements.Add(new(ZeusJournal.GeneralEarlyPaymentDiscountAccount(settings)!,input.DescuentoProntoPago));
        movements.Add(new(new ZeusAccount("BANCO_CAJA",cashAccount),input.Total));
        var source=new ZeusSource(0,input.ClienteId,"RC-"+id,input.FechaContable.ToDateTime(TimeOnly.MinValue),input.FechaContable.ToDateTime(TimeOnly.MinValue),input.FechaContable.ToDateTime(TimeOnly.MinValue),input.Total,0,0,[],ProveedorNombre:customer);
        var snapshot=new ZeusSnapshot(settings,source,new(input.ClienteId,historicalCode??identification,identification),movements.ToArray(),
            ClienteDocumento:new("RECIBO",input.Concepto,"",bank,cashAccount,input.Referencia?.Trim()??"",paymentCurrency,invoiceApplications.ToArray()));
        q.CommandText="UPDATE cxc.ReciboCaja SET Snapshot=@Snapshot WHERE EmpresaId=@E AND ReciboCajaId=@Id";
        ZeusRepository.Add(q,"@Snapshot",JsonSerializer.Serialize(snapshot));await q.ExecuteNonQueryAsync(ct);
        q.CommandText="INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen) VALUES(@E,@User,'CONTABILIZAR_RECIBO_CAJA','cxc.ReciboCaja',CONVERT(varchar(30),@Id),@Json,'ERP')";
        await q.ExecuteNonQueryAsync(ct);await tx.CommitAsync(ct);
        return new{id,estado="CONTABILIZADO",zeusEstado="PENDIENTE",cliente=customer,cuentaCaja=cashAccount,repetido=false};
    }
}
