using System.Data;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace NexoERP.Api.Zeus;

public sealed record ZeusResult(string Estado,string? Fuente=null,string? Documento=null,string? Error=null);
public sealed partial class ZeusTransport(IConfiguration configuration,ZeusConnectionStore? connectionsStore=null)
{
    private Task<string?> ConnectionAsync(long company,CancellationToken ct)=>connectionsStore is null?Task.FromResult(configuration[$"Zeus:Companies:{company}:ConnectionString"]):connectionsStore.ResolveAsync(company,ct);
    private async Task<SqlConnection> OpenAsync(long company,ZeusSettings settings,CancellationToken ct,string? resolved=null)
    {
        // La clave depende de EmpresaId, no de un alias suministrado por el navegador.
        var secret=resolved??await ConnectionAsync(company,ct);
        if(string.IsNullOrWhiteSpace(secret)) throw new ArgumentException("Configura la conexión contable privada de esta empresa.");
        SqlConnectionStringBuilder builder;
        try {builder=new SqlConnectionStringBuilder(secret);}
        catch(ArgumentException){throw new ArgumentException("Pide a soporte que revise el formato de la conexión contable.");}
        if(!string.Equals(builder.DataSource,settings.ServidorEsperado,StringComparison.OrdinalIgnoreCase)
           || !string.Equals(builder.InitialCatalog,settings.BaseEsperada,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("La conexión privada no coincide con el destino configurado para esta empresa.");
        builder.ConnectTimeout=15;builder.ApplicationName="NexoERP.Zeus";builder.Enlist=false;
        var c=new SqlConnection(builder.ConnectionString);
        try { await c.OpenAsync(ct);return c; } catch { await c.DisposeAsync();throw; }
    }
    public async Task<object> CheckAsync(long company,ZeusSettings settings,CancellationToken ct)
    {
        await using var c=await OpenAsync(company,settings,ct);
        await using var q=c.CreateCommand();q.CommandText="SELECT DB_NAME(), CASE WHEN OBJECT_ID('dbo.spWSG_Contabilidad','P') IS NOT NULL AND OBJECT_ID('dbo.DOCUMENT','U') IS NOT NULL AND OBJECT_ID('dbo.TRANSAC','U') IS NOT NULL THEN 1 ELSE 0 END";
        await using var r=await q.ExecuteReaderAsync(ct);await r.ReadAsync(ct);
        return new { conectado=true,baseDatos=r.GetString(0),contratoDisponible=r.GetInt32(1)==1,contabilizacionProbada=false };
    }
    private static async Task<string?> VerifyAsync(SqlConnection c,SqlTransaction? tx,ZeusSnapshot s,Guid key,CancellationToken ct)
    {
        await using var q=c.CreateCommand();q.Transaction=tx;
        q.CommandText="""
            SELECT NUMEDCTO,FECHDCTO,SUDBDCTO,SUCRDCTO FROM dbo.DOCUMENT
            WHERE FNTEDCTO=@F AND (DESCDCTO=@M OR CONVERT(nvarchar(max),XmlAdicionales)=@M);
            """;
        q.Parameters.Add("@F",SqlDbType.VarChar,2).Value=s.Configuracion.Fuente;
        q.Parameters.Add("@M",SqlDbType.VarChar,120).Value=ZeusXml.Marker(key);
        string number;var debit=s.Movimientos.Where(m=>m.Valor>0).Sum(m=>m.Valor);
        await using(var r=await q.ExecuteReaderAsync(ct))
        {
            if(!await r.ReadAsync(ct)) return null;
            number=r.GetString(0).Trim();
            if(Convert.ToString(r.GetValue(1))?.Replace("/","")!=s.Origen.FechaContable.ToString("yyyyMMdd")
               || Convert.ToDecimal(r.GetValue(2))!=debit || Convert.ToDecimal(r.GetValue(3))!=debit)
                throw new InvalidOperationException("El comprobante encontrado no coincide con las fechas o totales esperados.");
            if(await r.ReadAsync(ct)) throw new InvalidOperationException("Hay más de un comprobante con la misma clave de integración.");
        }
        if (s.Traslado is not null)
        {
            await VerifyTransferLinesAsync(c,tx,s,number,ct);
            return number;
        }
        if(s.ReversionEntrada is not null)
        {
            await VerifyPurchaseEntryLinesAsync(c,tx,s,number,ct);
            return number;
        }
        q.CommandText="""
            SELECT RTRIM(CODICTA),CASE WHEN VALORTRA>0 THEN 1 ELSE -1 END,SUM(VALORTRA)
            FROM dbo.TRANSAC WHERE IDFUENTE=@F AND NUMDOCTRA=@N AND STATUSTRA IN('AC','XA') AND (@Payment=1 OR BU=@B)
            GROUP BY CODICTA,CASE WHEN VALORTRA>0 THEN 1 ELSE -1 END;
            """;
        q.Parameters.Add("@N",SqlDbType.VarChar,10).Value=number;
        q.Parameters.Add("@B",SqlDbType.VarChar,20).Value=s.Configuracion.UnidadNegocio;
        q.Parameters.AddWithValue("@Payment",s.Egreso is null&&s.ClienteDocumento?.Tipo is not("RECIBO" or "REVERSO_RECIBO")&&s.NotaCartera is null?0:1);
        var expected=s.Movimientos.GroupBy(m=>(m.Regla.Cuenta,Math.Sign(m.Valor))).ToDictionary(g=>g.Key,g=>g.Sum(m=>m.Valor));
        await using(var r=await q.ExecuteReaderAsync(ct))
            while(await r.ReadAsync(ct))
                if(!expected.Remove((r.GetString(0),r.GetInt32(1)),out var amount) || amount!=Convert.ToDecimal(r.GetValue(2)))
                    throw new InvalidOperationException("Los movimientos encontrados no coinciden con las cuentas e importes aprobados.");
        if(expected.Count!=0) throw new InvalidOperationException("El comprobante tiene movimientos contables pendientes de confirmar.");
        if(s.ClienteDocumento is { Tipo:"FACTURA",FacturaUsaConsecutivoZeus:true })
        {
            if(number.Length!=10||!number.StartsWith(s.Configuracion.Serie,StringComparison.Ordinal))
                throw new InvalidOperationException("El comprobante contable no coincide con la serie reservada de la factura.");
            foreach(var installment in s.Movimientos.Where(m=>m.Regla.Concepto=="CLIENTE"))
            {
                await using var line=c.CreateCommand();line.Transaction=tx;
                line.CommandText="SELECT SUM(VALORTRA) FROM dbo.TRANSAC WHERE IDFUENTE=@F AND NUMDOCTRA=@N AND CODICTA=@A AND CLIPRV=@C AND NITTRA=@T AND TIPOFAC=@Type AND NUMEFAC=@Invoice AND CONVERT(date,VENCEFAC)=@Due AND ISNULL(REFEFAC,'')=@Ref AND BU=@Bu AND INDCPITRA='2' AND STATUSTRA IN('AC','XA')";
                var invoiceNumber=s.ClienteDocumento.CarteraConsecutivoCompleto?number:number[2..];
                foreach(var p in new (string,object)[]{("@F",s.Configuracion.Fuente),("@N",number),("@A",installment.Regla.Cuenta),("@C",s.Proveedor.CodigoProveedor),("@T",s.Proveedor.CodigoTercero),("@Type",s.Configuracion.TipoFactura),("@Invoice",invoiceNumber),("@Bu",s.Configuracion.UnidadNegocio)})line.Parameters.AddWithValue(p.Item1,p.Item2);
                line.Parameters.Add("@Due",SqlDbType.Date).Value=(installment.VencimientoCartera??s.Origen.Vencimiento).Date;
                var value=await line.ExecuteScalarAsync(ct);
                if(value is null or DBNull||Convert.ToDecimal(value)!=installment.Valor)
                    throw new InvalidOperationException("El sistema contable no confirmó una cuota de cartera con el número y vencimiento del comprobante.");
            }
        }
        if(s.Egreso is not null)await VerifyPaymentLines(c,tx,s,number,ct);
        if(s.NotaCartera is { } note)
        {
            await using var lines=c.CreateCommand();lines.Transaction=tx;
            lines.CommandText="""
                SELECT RTRIM(CODICTA),CONVERT(date,VENCEFAC),CASE WHEN VALORTRA>0 THEN 1 ELSE -1 END,
                    SUM(VALORTRA),COUNT_BIG(*)
                FROM dbo.TRANSAC WHERE IDFUENTE=@F AND NUMDOCTRA=@N AND INDCPITRA='2'
                  AND RTRIM(NITTRA)=@Third AND RTRIM(CLIPRV)=@Customer
                  AND RTRIM(TIPOFAC)=@Type AND RTRIM(NUMEFAC)=@Invoice AND RTRIM(BU)=@Bu
                  AND STATUSTRA IN('AC','XA')
                GROUP BY CODICTA,CONVERT(date,VENCEFAC),CASE WHEN VALORTRA>0 THEN 1 ELSE -1 END;
                """;
            foreach(var p in new (string,object)[]{("@F",s.Configuracion.Fuente),("@N",number),("@Third",s.Proveedor.CodigoTercero),("@Customer",s.Proveedor.CodigoProveedor),("@Type",note.TipoFactura),("@Invoice",note.NumeroFactura),("@Bu",note.UnidadNegocio)})lines.Parameters.AddWithValue(p.Item1,p.Item2);
            var due=s.Movimientos.Where(m=>m.Regla.Concepto=="CLIENTE")
                .GroupBy(m=>(m.Regla.Cuenta,DateOnly.FromDateTime(m.VencimientoCartera!.Value),Math.Sign(m.Valor)))
                .ToDictionary(g=>g.Key,g=>(Amount:g.Sum(x=>x.Valor),Count:(long)g.Count()));
            await using var lr=await lines.ExecuteReaderAsync(ct);
            while(await lr.ReadAsync(ct))
            {
                var keyLine=(lr.GetString(0),DateOnly.FromDateTime(lr.GetDateTime(1)),lr.GetInt32(2));
                if(!due.Remove(keyLine,out var expectedLine)||expectedLine.Amount!=Convert.ToDecimal(lr.GetValue(3))||expectedLine.Count!=lr.GetInt64(4))
                    throw new InvalidOperationException("La nota de cartera no confirmó la factura, vencimientos y valores esperados.");
            }
            if(due.Count!=0)throw new InvalidOperationException("Faltan cuotas de la nota de cartera en el sistema contable.");
        }
        if(s.ClienteDocumento is { Tipo:"RECIBO" or "REVERSO_RECIBO" } receipt)
            foreach(var invoice in receipt.Facturas??[])
            {
                await using var line=c.CreateCommand();line.Transaction=tx;
                line.CommandText="SELECT SUM(VALORTRA) FROM dbo.TRANSAC WHERE IDFUENTE=@F AND NUMDOCTRA=@N AND CODICTA=@A AND CLIPRV=@C AND NITTRA=@T AND TIPOFAC=@Type AND NUMEFAC=@Invoice AND CONVERT(date,VENCEFAC)=@Due AND BU=@Bu AND INDCPITRA='2' AND STATUSTRA IN('AC','XA')";
                foreach(var p in new (string,object)[]{("@F",s.Configuracion.Fuente),("@N",number),("@A",invoice.Cuenta),("@C",s.Proveedor.CodigoProveedor),("@T",s.Proveedor.CodigoTercero),("@Type",invoice.Tipo),("@Invoice",invoice.Numero),("@Bu",invoice.UnidadNegocio)})line.Parameters.AddWithValue(p.Item1,p.Item2);
                line.Parameters.Add("@Due",SqlDbType.Date).Value=invoice.Vencimiento.Date;
                line.Parameters.AddWithValue("@Ref",invoice.Referencia);
                var value=await line.ExecuteScalarAsync(ct);
                if(value is null or DBNull||Convert.ToDecimal(value)!=(receipt.Tipo=="REVERSO_RECIBO"?invoice.Valor:-invoice.Valor))
                    throw new InvalidOperationException($"El sistema contable no confirmó el recaudo de la factura {invoice.Numero}.");
            }
        return number;
    }

    private static async Task VerifyTransferLinesAsync(SqlConnection connection,SqlTransaction? transaction,ZeusSnapshot snapshot,string number,CancellationToken ct)
    {
        await using var query = connection.CreateCommand();
        query.Transaction = transaction;
        query.CommandText = """
            SELECT RTRIM(CODICTA),ISNULL(RTRIM(IDCENCO),''),ISNULL(RTRIM(BU),''),
                   CASE WHEN VALORTRA>0 THEN 1 ELSE -1 END,SUM(VALORTRA),
                   SUM(CASE WHEN ISNULL(RTRIM(INDCPITRA),'') NOT IN ('1','4')
                         OR ISNULL(RTRIM(NITTRA),'')<>'' OR ISNULL(RTRIM(CLIPRV),'')<>''
                         OR ISNULL(RTRIM(TIPOFAC),'')<>'' OR ISNULL(RTRIM(NUMEFAC),'')<>''
                         OR ISNULL(RTRIM(REFEFAC),'')<>'' THEN 1 ELSE 0 END)
            FROM dbo.TRANSAC
            WHERE IDFUENTE=@Source AND NUMDOCTRA=@Number AND ANOTRA=@Period AND STATUSTRA IN ('AC','XA')
            GROUP BY RTRIM(CODICTA),ISNULL(RTRIM(IDCENCO),''),ISNULL(RTRIM(BU),''),CASE WHEN VALORTRA>0 THEN 1 ELSE -1 END;
            """;
        query.Parameters.Add("@Source",SqlDbType.VarChar,2).Value=snapshot.Configuracion.Fuente;
        query.Parameters.Add("@Number",SqlDbType.VarChar,10).Value=number;
        query.Parameters.Add("@Period",SqlDbType.VarChar,6).Value=snapshot.Origen.FechaContable.ToString("yyyyMM",System.Globalization.CultureInfo.InvariantCulture);
        var expected = snapshot.Movimientos
            .GroupBy(line => (line.Regla.Cuenta.Trim(),line.Regla.CentroCosto.Trim(),snapshot.Configuracion.UnidadNegocio.Trim(),Math.Sign(line.Valor)))
            .ToDictionary(group => group.Key,group => group.Sum(line => line.Valor));
        await using var reader = await query.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var key = (reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetInt32(3));
            if (!expected.Remove(key,out var amount) || amount != Convert.ToDecimal(reader.GetValue(4)) || reader.GetInt32(5) != 0)
                throw new InvalidOperationException("El sistema contable no confirmó las cuentas, centros de costo y valores del traslado sin cartera ni terceros.");
        }
        if (expected.Count != 0) throw new InvalidOperationException("Faltan movimientos del traslado en el sistema contable.");
    }

    private static async Task<IReadOnlyDictionary<string,string>> TransferAccountIndicatorsAsync(SqlConnection connection,SqlTransaction transaction,ZeusSnapshot snapshot,CancellationToken ct)
    {
        await using var query = connection.CreateCommand();
        query.Transaction = transaction;
        query.CommandText = """
            SELECT COUNT(*) FROM dbo.FUENTES WHERE IDFUENTE=@Source AND Deshabilitado=0;
            SELECT desired.Cuenta,desired.CentroCosto,ISNULL(account.INDCPICTA,0),
                CASE WHEN account.CODICTA IS NULL OR ISNULL(account.HABILITARCTA,0)<>1 OR ISNULL(account.TIPOCTA,'')<>'D'
                       OR ISNULL(account.INDCPICTA,0) NOT IN (0,1,4) OR ISNULL(account.ExigeItem,0)<>0
                     THEN 0 ELSE 1 END,
                CASE WHEN desired.CentroCosto='' AND ISNULL(account.INDCCOCTA,0)<>1 THEN 1
                     WHEN desired.CentroCosto<>'' AND EXISTS(SELECT 1 FROM dbo.MAECCO cc
                         WHERE cc.IDCENCO=desired.CentroCosto AND cc.TIPOCENCO='D' AND cc.Deshabilitado=0) THEN 1
                     ELSE 0 END
            FROM @Rules.nodes('/Cuentas/Cuenta') nodes(n)
            CROSS APPLY (SELECT n.value('@Codigo','varchar(16)') Cuenta,n.value('@Centro','varchar(16)') CentroCosto) desired
            LEFT JOIN dbo.MAECONT account ON account.CODICTA=desired.Cuenta;
            """;
        query.Parameters.Add("@Source",SqlDbType.VarChar,2).Value=snapshot.Configuracion.Fuente;
        query.Parameters.Add("@Rules",SqlDbType.Xml).Value=new XElement("Cuentas",snapshot.Movimientos
            .Select(line => (line.Regla.Cuenta,line.Regla.CentroCosto)).Distinct()
            .Select(rule => new XElement("Cuenta",new XAttribute("Codigo",rule.Cuenta),new XAttribute("Centro",rule.CentroCosto))))
            .ToString(SaveOptions.DisableFormatting);
        var indicators = new Dictionary<string,string>(StringComparer.Ordinal);
        await using var reader = await query.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || reader.GetInt32(0) != 1)
            throw new ArgumentException("La fuente del traslado no está habilitada en el catálogo contable.");
        await reader.NextResultAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var account = reader.GetString(0);
            if (reader.GetInt32(3) != 1)
                throw new ArgumentException($"La cuenta de inventario {account} no está habilitada para el comprobante de traslado en el sistema contable.");
            if (reader.GetInt32(4) != 1)
            {
                var center = reader.GetString(1);
                throw new ArgumentException(center.Length == 0
                    ? $"Configura el centro de costo de la bodega que usa la cuenta {account}."
                    : $"El centro de costo {center} de la cuenta {account} no está habilitado en el catálogo contable.");
            }
            indicators[account] = Convert.ToInt32(reader.GetValue(2)) == 4 ? "4" : "1";
        }
        return indicators;
    }

    public async Task<ZeusResult> ReconcileAsync(long company,ZeusSnapshot s,Guid key,CancellationToken ct)
    {
        await using var c=await OpenAsync(company,s.Configuracion,ct);
        var number=await VerifyAsync(c,null,s,key,ct);
        return number is null ? new("INCIERTO",Error:"Concilia el comprobante en el sistema contable antes de reenviar. Aún falta confirmar el resultado.") : new("CONTABILIZADO",s.Configuracion.Fuente,number);
    }
    public async Task<ZeusResult> SendAsync(long company,ZeusSnapshot s,Guid key,CancellationToken ct)
    {
        SqlConnection? c=null;SqlTransaction? tx=null;bool commitStarted=false;
        string? diagnosticConnection=null;
        var stage="conexión con el sistema contable";
        try
        {
            ZeusJournal.ValidateTransfer(s);
            ZeusPurchaseEntryReversalPolicy.Validate(s);
            diagnosticConnection=await ConnectionAsync(company,ct);
            c=await OpenAsync(company,s.Configuracion,ct,diagnosticConnection);
            stage="inicio de transacción y bloqueo del envío";
            tx=(SqlTransaction)await c.BeginTransactionAsync(ct);
            await using var q=c.CreateCommand();q.Transaction=tx;q.CommandTimeout=90;
            q.CommandText="""
                SET XACT_ABORT ON;
                DECLARE @L int;
                EXEC @L=sys.sp_getapplock @Resource='NexoERP.Zeus.Contabilizar',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
                IF @L<0 THROW 51710,'No se pudo reservar el envío del comprobante.',1;
                """;
            await q.ExecuteNonQueryAsync(ct);
            stage="comprobación de envío previo";
            var existing=await VerifyAsync(c,tx,s,key,ct);
            if(existing is not null) { await tx.RollbackAsync(CancellationToken.None);return new("CONTABILIZADO",s.Configuracion.Fuente,existing); }
            if(s.ReversionEntrada is not null)
            {
                stage="validación del comprobante y saldo original de la entrada";
                await CheckPurchaseEntryReversalAsync(c,tx,s,ct);
            }
            if(s.Egreso is not null)
            {
                stage="validación del egreso";
                s=await CheckPayment(c,tx,s,ct);
            }
            IReadOnlyDictionary<string,string>? transferIndicators = null;
            if (s.Traslado is not null)
            {
                stage="validación de fuente, cuentas y centros de costo del traslado";
                transferIndicators = await TransferAccountIndicatorsAsync(c,tx,s,ct);
            }
            else if(s.NotaCartera is { } portfolioNote)
            {
                stage="validación de nota de cartera";
                if(s.Movimientos.Sum(m=>m.Valor)!=0||s.Movimientos.Count(m=>m.Regla.Concepto=="CLIENTE")<2
                   ||s.Movimientos.Where(m=>m.Regla.Concepto=="CLIENTE").Any(m=>m.VencimientoCartera is null)
                   ||string.IsNullOrWhiteSpace(portfolioNote.NumeroFactura))
                    throw new ArgumentException("La nota de cartera no está balanceada o carece de referencias de factura.");
                if(!await CustomerThirdExists(c,tx,s.Proveedor.CodigoTercero,ct))throw new ArgumentException("El tercero del cliente no existe en el sistema contable.");
                q.Parameters.Clear();q.CommandText="SELECT COUNT(*) FROM dbo.FUENTES WHERE IDFUENTE=@F AND Deshabilitado=0";
                q.Parameters.AddWithValue("@F",s.Configuracion.Fuente);
                if(Convert.ToInt32(await q.ExecuteScalarAsync(ct))!=1)throw new ArgumentException("La fuente de la nota no está habilitada en el catálogo contable.");
            }
            else if(s.ClienteDocumento is { } customerDocument)
            {
                stage="validación del cliente y recibo/factura";
                if(s.Movimientos.Sum(m=>m.Valor)!=0)throw new ArgumentException("El comprobante de cliente no está balanceado.");
                if(!await CustomerThirdExists(c,tx,s.Proveedor.CodigoTercero,ct))throw new ArgumentException("El tercero del cliente no existe en el sistema contable.");
                foreach(var invoice in customerDocument.Tipo=="RECIBO"
                    ?customerDocument.Facturas?.Where(x=>x.FacturaVentaId==0)??[]
                    :[])
                {
                    q.Parameters.Clear();q.CommandText="""
                        WITH Vigente AS (
                          SELECT SACTFAC,ROW_NUMBER() OVER(ORDER BY ANOMESFAC DESC) Fila
                          FROM dbo.FACTURAS_BU f WITH(UPDLOCK,HOLDLOCK)
                          JOIN dbo.CLIENTES p ON p.IDCLIENTE=f.IDCLIPRV AND p.IDTERCERO=@Third
                          WHERE f.BU=@Bu AND f.CODICTA=@A AND f.IDUNIDAD='' AND f.IDCLIPRV=@P
                            AND f.TIPOFACT=@Type AND f.NUMEFAC=@Invoice AND f.VENCFAC=@Due AND ISNULL(f.REFEFAC,'')=@Ref
                        ) SELECT SACTFAC FROM Vigente WHERE Fila=1;
                        """;
                    q.Parameters.AddWithValue("@Bu",invoice.UnidadNegocio);
                    q.Parameters.AddWithValue("@A",invoice.Cuenta);
                    q.Parameters.AddWithValue("@P",s.Proveedor.CodigoProveedor);
                    q.Parameters.AddWithValue("@Third",s.Proveedor.CodigoTercero);
                    q.Parameters.AddWithValue("@Type",invoice.Tipo);
                    q.Parameters.AddWithValue("@Invoice",invoice.Numero);
                    q.Parameters.AddWithValue("@Due",invoice.Vencimiento.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture));
                    q.Parameters.AddWithValue("@Ref",invoice.Referencia);
                    var balance=await q.ExecuteScalarAsync(ct);
                    if(balance is null or DBNull||Convert.ToDecimal(balance)<invoice.Valor)
                        throw new ArgumentException($"El saldo de la cuota {invoice.Numero} cambió en el sistema contable. Actualiza antes de cobrar.");
                }
                if(customerDocument.Tipo=="FACTURA")
                {
                    q.Parameters.Clear();q.CommandText="SELECT COUNT(*) FROM dbo.CLIENTES WHERE IDCLIENTE=@Id AND IDTERCERO=@Id AND ISNULL(Deshabilitado,0)=0";
                    q.Parameters.AddWithValue("@Id",s.Proveedor.CodigoTercero);
                    if(Convert.ToInt32(await q.ExecuteScalarAsync(ct))!=1)throw new ArgumentException("Crea el cliente en el sistema contable antes de emitir su primera factura.");
                }
                else if(customerDocument.Tipo is "RECIBO" or "REVERSO_RECIBO")
                {
                    var cash=(await CashAccounts(c,tx,ct)).SingleOrDefault(a=>a.Codigo==customerDocument.CuentaCaja)
                        ??throw new ArgumentException("La cuenta de caja/banco del recibo no está habilitada en el catálogo contable.");
                    if(cash.Banco!=customerDocument.Banco)throw new ArgumentException("El banco de la cuenta cambió en el sistema contable.");
                    s=s with{ClienteDocumento=customerDocument with{IndicadorCaja=cash.Indicador,CuentaBancaria=cash.CuentaBancaria}};
                }
                else throw new ArgumentException("Tipo de documento de cliente no válido.");
                q.Parameters.Clear();q.CommandText="SELECT COUNT(*) FROM dbo.FUENTES WHERE IDFUENTE=@F AND Deshabilitado=0";
                q.Parameters.AddWithValue("@F",s.Configuracion.Fuente);
                if(Convert.ToInt32(await q.ExecuteScalarAsync(ct))!=1)throw new ArgumentException("La fuente del documento no está habilitada en el catálogo contable.");
            }
            else if(s.Proveedor.CodigoProveedor==s.Proveedor.CodigoTercero)
            {
                stage="validación del tercero y proveedor";
                (bool Third,bool Supplier) master;
                try { master=await SupplierExists(c,tx,s.Proveedor.CodigoProveedor,ct); }
                catch(ArgumentException error) { throw new InvalidOperationException(SafeSupplierDiagnostic(error.Message,diagnosticConnection)); }
                if(!master.Third||!master.Supplier)
                    throw new InvalidOperationException("El tercero o proveedor no existe en el sistema contable. Sincroniza el proveedor desde su maestro y vuelve a preparar la entrada.");
            }
            stage="validación de cuentas contables";
            q.CommandText="""
                IF EXISTS(SELECT 1 FROM
                    (SELECT n.value('@Cuenta','varchar(20)') Cuenta,n.value('@Proveedor','bit') Proveedor,
                            n.value('@Retencion','bit') Retencion,n.value('@Tarifa','decimal(18,6)') Tarifa,
                            n.value('@Cliente','bit') Cliente,n.value('@Caja','bit') Caja
                     FROM @Accounts.nodes('/Cuentas/Cuenta') x(n)) a
                    LEFT JOIN dbo.MAECONT m ON m.CODICTA=a.Cuenta
                    WHERE m.CODICTA IS NULL OR ISNULL(m.HABILITARCTA,0)<>1 OR ISNULL(m.TIPOCTA,'')<>'D'
                       OR (a.Proveedor=1 AND ISNULL(m.INDCPICTA,0)<>3)
                       OR (a.Cliente=1 AND ISNULL(m.INDCPICTA,0)<>2)
                       OR (a.Caja=1 AND ISNULL(m.INDCPICTA,0) NOT IN(1,6))
                       OR (a.Proveedor=0 AND a.Cliente=0 AND a.Caja=0 AND m.INDCPICTA IN(2,3,6))
                       OR (a.Retencion=1 AND (ISNULL(m.IndValorRetenido,0)<>0 OR @PurchaseReversal=0
                           AND (m.PORCEIMPUESTO IS NULL OR m.PORCEIMPUESTO<>a.Tarifa))))
                    THROW 51711,'Cuenta no habilitada, incompatible o con una tarifa de retención diferente de PORCEIMPUESTO en el catálogo contable. Revisa y guarda las cuentas de la empresa.',1;
                """;
            // Zeus puede conservar compatibilidad 100: XML evita depender de OPENJSON (130+).
            q.Parameters.Add("@Accounts",SqlDbType.Xml).Value=new XElement("Cuentas",s.Movimientos
                .Select(m=>(m.Regla.Cuenta,Proveedor:m.Regla.Concepto=="PROVEEDOR",Cliente:m.Regla.Concepto=="CLIENTE",Caja:m.Regla.Concepto=="BANCO_CAJA",Retencion:ZeusJournal.IsRetention(m.Regla.Concepto),m.Tarifa)).Distinct()
                .Select(a=>new XElement("Cuenta",new XAttribute("Cuenta",a.Cuenta),new XAttribute("Proveedor",a.Proveedor?1:0),new XAttribute("Cliente",a.Cliente?1:0),new XAttribute("Caja",a.Caja?1:0),new XAttribute("Retencion",a.Retencion?1:0),new XAttribute("Tarifa",a.Tarifa))))
                .ToString(SaveOptions.DisableFormatting);
            q.Parameters.AddWithValue("@PurchaseReversal",s.ReversionEntrada is null?0:1);
            q.Parameters.AddWithValue("@Payment",s.Egreso is null&&s.ClienteDocumento?.Tipo is not("RECIBO" or "REVERSO_RECIBO")&&s.NotaCartera is null?0:1);
            await q.ExecuteNonQueryAsync(ct);q.Parameters.Clear();
            if(s.ReversionEntrada is null&&s.Egreso is null&&s.Traslado is null&&s.ClienteDocumento is null&&s.NotaCartera is null
                &&s.Movimientos.Any(m=>m.Regla.Concepto=="PROVEEDOR"&&m.Valor<0))
            {
                stage="comprobación de la factura del proveedor";
                q.CommandText="""
                    SELECT TOP(1) 1
                    FROM dbo.TRANSAC WITH(UPDLOCK,HOLDLOCK)
                    WHERE NUMEFAC=@Invoice AND (CLIPRV=@Supplier OR NITTRA=@Third)
                        AND INDCPITRA='3' AND STATUSTRA IN('AC','XA') AND VALORTRA<0;
                    """;
                q.Parameters.AddWithValue("@Invoice",s.Origen.Factura);
                q.Parameters.AddWithValue("@Supplier",s.Proveedor.CodigoProveedor);
                q.Parameters.AddWithValue("@Third",s.Proveedor.CodigoTercero);
                if(await q.ExecuteScalarAsync(ct) is not null)
                    throw new ArgumentException("La factura del proveedor ya tiene un comprobante contable. Concilia el documento existente antes de reenviar.");
                q.Parameters.Clear();
            }
            stage="dbo.spWSG_Contabilidad";
            string? invoiceDocument=null;
            if(s.ClienteDocumento is { Tipo:"FACTURA",FacturaUsaConsecutivoZeus:true })
            {
                stage="reserva del consecutivo de la factura en el sistema contable";
                q.Parameters.Clear();q.CommandText="dbo.spConsecutivo";q.CommandType=CommandType.StoredProcedure;
                q.Parameters.Add("@XANOTRA",SqlDbType.VarChar,6).Value="*";
                q.Parameters.Add("@XIDFUENTE",SqlDbType.Char,2).Value=s.Configuracion.Fuente;
                q.Parameters.Add("@XNUMDOC",SqlDbType.VarChar,2).Value=s.Configuracion.Serie;
                q.Parameters.Add("@XOPER",SqlDbType.Char,1).Value="I";
                var consecutive=q.Parameters.Add("@XNUMCONSE",SqlDbType.Decimal);consecutive.Precision=18;consecutive.Scale=0;consecutive.Direction=ParameterDirection.InputOutput;consecutive.Value=0m;
                var code=q.Parameters.Add("@RETURN_VALUE",SqlDbType.Int);code.Direction=ParameterDirection.ReturnValue;
                await q.ExecuteNonQueryAsync(ct);
                var sequence=Convert.ToDecimal(consecutive.Value);
                if(Convert.ToInt32(code.Value)!=0||sequence<1||sequence>99999999||sequence!=decimal.Truncate(sequence))
                    throw new InvalidOperationException("El sistema contable no reservó un consecutivo válido para la factura.");
                invoiceDocument=s.Configuracion.Serie+sequence.ToString("00000000",System.Globalization.CultureInfo.InvariantCulture);
                q.Parameters.Clear();q.CommandType=CommandType.Text;
                stage="dbo.spWSG_Contabilidad";
            }
            q.CommandText="dbo.spWSG_Contabilidad";q.CommandType=CommandType.StoredProcedure;
            q.Parameters.Add("@Iden",SqlDbType.Int).Value=16;
            q.Parameters.Add("@XML",SqlDbType.VarChar,-1).Value=ZeusXml.Build(s,key,invoiceDocument,transferIndicators);
            var returned=q.Parameters.Add("@RETURN_VALUE",SqlDbType.Int);returned.Direction=ParameterDirection.ReturnValue;
            // Consumir todos los resultados: el adaptador original devuelve un SELECT antes de terminar.
            await using(var r=await q.ExecuteReaderAsync(ct))
                do { while(await r.ReadAsync(ct)) { } } while(await r.NextResultAsync(ct));
            if(Convert.ToInt32(returned.Value)!=0) throw new InvalidOperationException($"El comprobante quedó sin confirmar. Código contable {Convert.ToInt32(returned.Value)}.");
            stage="verificación del comprobante y movimientos creados";
            var number=await VerifyAsync(c,tx,s,key,ct)
                ?? throw new InvalidOperationException("Se revirtió la transacción porque el sistema contable no creó el comprobante esperado.");
            // Zeus aplica su cartera al procesar los movimientos por factura. Confirmamos
            // el comprobante y sus líneas, sin depender de sus acumulados por período.
            stage="confirmación de la transacción";commitStarted=true;await tx.CommitAsync(ct);
            return new("CONTABILIZADO",s.Configuracion.Fuente,number);
        }
        catch(Exception error) when(error is SqlException or InvalidOperationException or ArgumentException or OperationCanceledException)
        {
            var uncertain=commitStarted;
            if(tx is not null && !commitStarted)
            {
                try { await tx.RollbackAsync(CancellationToken.None); }
                catch { uncertain=true; }
            }
            // Conservar el motivo de negocio de RAISERROR/THROW, incluso de procedimientos
            // anidados o errores posteriores a un SELECT. Ocultar secretos antes de truncar.
            string detail;
            if(error is SqlException sql)
            {
                var errors=sql.Errors.Cast<SqlError>().Where(e=>e.Number!=3621).Take(5);
                detail=string.Join(" | ",errors.Select(e=>$"SQL {e.Number} · {(string.IsNullOrWhiteSpace(e.Procedure)?stage:e.Procedure)} · línea {e.LineNumber}: {e.Message}"));
                if(string.IsNullOrWhiteSpace(detail))detail=$"SQL {sql.Number}: {sql.Message}";
            }
            else detail=error is OperationCanceledException?"La operación se interrumpió o excedió su tiempo máximo.":error.Message;
            var message=SafeSupplierDiagnostic($"Etapa: {stage}. {detail}",diagnosticConnection);
            return new(uncertain?"INCIERTO":"RECHAZADO",Error:message+(uncertain?
                " Concilia el comprobante en el sistema contable antes de reenviar. Aún falta confirmar el resultado.":
                tx is null?" No se inició una transacción contable.":" Se revirtió la transacción; no se confirmó la contabilización."));
        }
        finally { if(tx is not null) await tx.DisposeAsync();if(c is not null) await c.DisposeAsync(); }
    }
}
