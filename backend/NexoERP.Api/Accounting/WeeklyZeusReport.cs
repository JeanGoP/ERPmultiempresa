using System.Data;
using Microsoft.Data.SqlClient;

namespace NexoERP.Api.Accounting;

public sealed record WeeklyZeusPayment(DateOnly Fecha,string ProveedorCodigo,string Nit,string Proveedor,
    decimal Debitos,decimal Creditos,decimal Neto,long Comprobantes);
public sealed record WeeklyZeusSupplierDebt(string ProveedorCodigo,string Nit,string Proveedor,decimal Saldo,
    decimal Vencido,DateOnly? ProximoVencimiento,decimal? PorVencer,long Obligaciones,
    decimal SaldoSinDocumento,decimal SaldoSinVencimiento);
public sealed record WeeklyZeusLiquidity(string Tipo,string Cuenta,string Nombre,decimal SaldoInicial,decimal SaldoFinal);
public sealed record WeeklyZeusLiquidityMovement(DateOnly Fecha,string Tipo,string Cuenta,decimal Neto);
public sealed record WeeklyZeusCollection(DateOnly Fecha,string Cuenta,string Centro,string NombreCentro,bool CentroAtribuible,
    decimal Abonos,decimal Debitos,decimal Neto,long Comprobantes);
public sealed record WeeklyZeusPortfolioBalance(string Cuenta,string Centro,string NombreCentro,bool CentroAtribuible,
    decimal SaldoInicial,decimal SaldoFinal);
public sealed record WeeklyZeusQuality(long FechasInvalidas,long PagosSinProveedor,decimal SaldoProveedorSinDocumento,
    long ObligacionesSinVencimiento,long RecaudosNoAtribuibles,decimal CarteraInicialNoAtribuible,long RecaudosSinFactura);
public sealed record WeeklyZeusResult(DateOnly Desde,DateOnly Hasta,string Estado,
    List<WeeklyZeusPayment> PagosProveedor,List<WeeklyZeusSupplierDebt> ObligacionesProveedor,
    List<WeeklyZeusLiquidity> Liquidez,List<WeeklyZeusLiquidityMovement> LiquidezMovimientos,
    List<WeeklyZeusCollection> Recaudos,List<WeeklyZeusPortfolioBalance> Cartera,
    WeeklyZeusQuality Calidad,string[] Limitaciones,DateTime GeneradoEnUtc);

// Fuente contable de sólo lectura. Los flujos se entregan por día para conservar las semanas
// y los límites contables escogidos por el informe que los integra.
public sealed class WeeklyZeusReport(AccountingReports accounting)
{
    public const int MaxRowsPerSection=30000;
    public static void Validate(DateOnly from,DateOnly to)
    {
        if(from>to||from.Year<2000||to.Year>2100||to.DayNumber-from.DayNumber>366)
            throw new ArgumentException("Selecciona fechas válidas dentro de un período máximo de un año para la información semanal de Zeus.");
    }

    public async Task<WeeklyZeusResult> GetAsync(long company,DateOnly from,DateOnly to,CancellationToken ct)
    {
        Validate(from,to);
        await using var connection=await accounting.OpenZeusAsync(company,ct);
        await using var command=connection.CreateCommand();command.CommandTimeout=120;command.CommandText=QuerySql;
        command.Parameters.Add("@Desde",SqlDbType.Date).Value=from.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Hasta",SqlDbType.Date).Value=to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Limite",SqlDbType.Int).Value=MaxRowsPerSection;
        try
        {
            await using var reader=await command.ExecuteReaderAsync(ct);await reader.ReadAsync(ct);
            var quality=new WeeklyZeusQuality(reader.GetInt64(0),reader.GetInt64(1),reader.GetDecimal(2),reader.GetInt64(3),
                reader.GetInt64(4),reader.GetDecimal(5),reader.GetInt64(6));
            var payments=new List<WeeklyZeusPayment>();var debts=new List<WeeklyZeusSupplierDebt>();
            var liquidity=new List<WeeklyZeusLiquidity>();var liquidityMovements=new List<WeeklyZeusLiquidityMovement>();
            var collections=new List<WeeklyZeusCollection>();var balances=new List<WeeklyZeusPortfolioBalance>();
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))payments.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetDecimal(4),reader.GetDecimal(5),reader.GetDecimal(6),reader.GetInt64(7)));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))debts.Add(new(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetDecimal(3),reader.GetDecimal(4),
                reader.IsDBNull(5)?null:DateOnly.FromDateTime(reader.GetDateTime(5)),reader.IsDBNull(6)?null:reader.GetDecimal(6),reader.GetInt64(7),reader.GetDecimal(8),reader.GetDecimal(9)));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))liquidity.Add(new(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetDecimal(3),reader.GetDecimal(4)));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))liquidityMovements.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetString(1),reader.GetString(2),reader.GetDecimal(3)));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))collections.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetBoolean(4),reader.GetDecimal(5),reader.GetDecimal(6),reader.GetDecimal(7),reader.GetInt64(8)));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))balances.Add(new(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetBoolean(3),reader.GetDecimal(4),reader.GetDecimal(5)));
            var partial=quality.FechasInvalidas>0||quality.PagosSinProveedor>0||quality.SaldoProveedorSinDocumento>0
                ||quality.ObligacionesSinVencimiento>0||quality.RecaudosNoAtribuibles>0||quality.CarteraInicialNoAtribuible>0||quality.RecaudosSinFactura>0;
            var state=payments.Count+debts.Count+liquidity.Count+collections.Count+balances.Count==0?"SIN_DATOS":partial?"PARCIAL":"DISPONIBLE_CON_LIMITACIONES";
            return new(from,to,state,payments,debts,liquidity,liquidityMovements,collections,balances,quality,Limitations,DateTime.UtcNow);
        }
        catch(SqlException error) when(error.Number==52780)
        {
            throw new ArgumentException("La información de Zeus supera 30.000 registros en una sección. Reduce el período del reporte semanal.",error);
        }
    }

    private static readonly string[] Limitations=[
        "Los saldos se reconstruyen desde TRANSAC activo (AC/XA) por fecha contable con el historial y las reversiones que conserva Zeus. Pueden diferir del auxiliar mensual de cartera de Zeus (FACTURAS_BU).",
        "Pagos: aplicaciones a proveedores de egresos 003 y de otros comprobantes con movimiento neto de caja o bancos de signo contrario en el mismo día y documento. Recaudos: aplicaciones de ingresos 001. Los importes de cartera pueden incluir retenciones, descuentos o compensaciones.",
        "El recaudo llamado capital corresponde a cuentas de control de clientes (indicador 2), sin las líneas separadas de mora; Zeus no permite separar una financiación incluida dentro de la propia obligación.",
        "La cartera inicial y final suma saldos deudores por obligación. Un centro sólo se atribuye si existe un origen deudor con centro único, sin cargos de origen vacíos ni otros centros contradictorios; el resto conserva su cuenta para parametrización explícita.",
        "La deuda de proveedores suma saldos acreedores por obligación sin compensarlos con anticipos o saldos deudores de otras facturas. Los importes sin documento o vencimiento válido se señalan por separado.",
        "Próximo vencimiento es la primera fecha documentada igual o posterior al corte; PorVencer es el saldo de esa fecha. Si no existe, ambos son nulos. Las obligaciones atrasadas se informan en Vencido.",
        "Caja y bancos usan VALORTRA en moneda contable. Los flujos diarios permiten reconstruir cada cierre semanal desde SaldoInicial; las inversiones y las cuentas de caja no se mezclan con bancos.",
        "No se infieren motos, electrodomésticos, sucursales ni clasificaciones comerciales a partir de nombres. Los conteos de comprobantes son propios de cada grupo y no deben sumarse como un conteo global único."
    ];

    internal static string QuerySql=>SqlTemplate.Replace("__BANK_ACCOUNT__",BankReport.AccountPredicate,StringComparison.Ordinal);
    private const string SqlTemplate="""
        SET NOCOUNT ON;
        SELECT a.CODICTA,RTRIM(ISNULL(a.DESCCTA,'')) Nombre,ISNULL(a.INDCPICTA,0) Indicador,
          CASE WHEN a.CODICTA LIKE '1105%' THEN 'CAJA' WHEN (__BANK_ACCOUNT__) THEN 'BANCO' ELSE '' END TipoLiquidez
        INTO #WAccounts FROM dbo.MAECONT a
        WHERE a.INDCPICTA IN(2,3) OR a.CODICTA LIKE '1105%' OR (__BANK_ACCOUNT__);
        SELECT CASE WHEN ISDATE(m.FECHATRA)=1 AND m.FECHATRA LIKE '[12][0-9][0-9][0-9]/[01][0-9]/[0-3][0-9]' THEN CONVERT(date,m.FECHATRA,111) END Fecha,
          RTRIM(m.ANOTRA) Periodo,RTRIM(m.IDFUENTE) Fuente,RTRIM(m.NUMDOCTRA) Documento,
          RTRIM(m.CODICTA) Cuenta,a.Nombre,a.Indicador,a.TipoLiquidez,RTRIM(ISNULL(f.IDTIPDOC,'')) TipoDocumento,
          RTRIM(ISNULL(m.INDCPITRA,'')) IndicadorMovimiento,RTRIM(ISNULL(m.NITTRA,'')) Nit,
          RTRIM(ISNULL(m.CLIPRV,'')) ClienteProveedor,RTRIM(ISNULL(m.TIPOFAC,'')) TipoFactura,
          RTRIM(ISNULL(m.NUMEFAC,'')) Factura,RTRIM(ISNULL(m.VENCEFAC,'')) Vencimiento,RTRIM(ISNULL(m.REFEFAC,'')) Referencia,
          RTRIM(ISNULL(m.BU,'')) Bu,RTRIM(ISNULL(m.IDCENCO,'')) Centro,CONVERT(decimal(28,4),m.VALORTRA) Valor
        INTO #WMov FROM dbo.TRANSAC m JOIN #WAccounts a ON a.CODICTA=m.CODICTA
        LEFT JOIN dbo.FUENTES f ON f.IDFUENTE=m.IDFUENTE
        WHERE m.STATUSTRA IN('AC','XA') AND (m.FECHATRA<CONVERT(char(10),DATEADD(day,1,@Hasta),111) OR ISDATE(m.FECHATRA)=0
          OR m.FECHATRA NOT LIKE '[12][0-9][0-9][0-9]/[01][0-9]/[0-3][0-9]');

        SELECT m.*,COALESCE(NULLIF(RTRIM(p.IDTERCERO),''),NULLIF(m.Nit,''),'') NitProveedor,
          COALESCE(NULLIF(RTRIM(p.RAZONCIAL),''),NULLIF(RTRIM(t.NOMBRETER),''),'Proveedor no identificado') Proveedor
        INTO #WSupplierSource FROM #WMov m LEFT JOIN dbo.PROVEEDORES p ON p.IDPROVE=m.ClienteProveedor
        LEFT JOIN dbo.TERCEROS t ON t.IDTERCERO=COALESCE(NULLIF(RTRIM(p.IDTERCERO),''),NULLIF(m.Nit,''),'')
        WHERE m.Indicador=3 AND m.IndicadorMovimiento='3' AND m.Fecha<=@Hasta;
        SELECT *,CASE WHEN NitProveedor<>'' THEN 'N:'+NitProveedor ELSE 'P:'+ClienteProveedor END ProveedorClave
        INTO #WSupplier FROM #WSupplierSource;
        SELECT ProveedorClave,MAX(NitProveedor) Nit,MAX(Proveedor) Proveedor,
          CASE WHEN COUNT(DISTINCT NULLIF(ClienteProveedor,''))=1 THEN MIN(NULLIF(ClienteProveedor,'')) ELSE '' END Codigo
        INTO #WParties FROM #WSupplier GROUP BY ProveedorClave;
        SELECT Fecha,Periodo,Fuente,Documento,SUM(Valor) Neto INTO #WTreasuryDocuments
        FROM #WMov WHERE Fecha BETWEEN @Desde AND @Hasta AND TipoLiquidez<>''
        GROUP BY Fecha,Periodo,Fuente,Documento HAVING SUM(Valor)<>0;
        CREATE UNIQUE CLUSTERED INDEX IX_WTreasuryDocuments_Key ON #WTreasuryDocuments(Fecha,Periodo,Fuente,Documento);

        -- Algunos pagos históricos se asentaron como notas con contrapartida de caja o banco.
        -- Exige la misma clave del comprobante y signo contrario. Así también entran sus devoluciones.
        SELECT s.Fecha,s.ProveedorClave,s.Periodo,s.Fuente,s.Documento,s.Valor,s.NitProveedor
        INTO #WPaymentLines FROM #WSupplier s LEFT JOIN #WTreasuryDocuments t
          ON t.Fecha=s.Fecha AND t.Periodo=s.Periodo AND t.Fuente=s.Fuente AND t.Documento=s.Documento
        WHERE s.Fecha>=@Desde AND s.Valor<>0 AND (s.TipoDocumento='003' OR SIGN(t.Neto)=-SIGN(s.Valor));
        SELECT Fecha,ProveedorClave,Periodo,Fuente,Documento INTO #WPaymentDocuments FROM #WPaymentLines
        GROUP BY Fecha,ProveedorClave,Periodo,Fuente,Documento;
        SELECT s.Fecha,s.ProveedorClave,SUM(CASE WHEN s.Valor>0 THEN s.Valor ELSE 0 END) Debitos,
          SUM(CASE WHEN s.Valor<0 THEN -s.Valor ELSE 0 END) Creditos,SUM(s.Valor) Neto
        INTO #WPayments FROM #WPaymentLines s GROUP BY s.Fecha,s.ProveedorClave;
        SELECT ProveedorClave,Cuenta,Bu,ClienteProveedor,TipoFactura,Factura,Vencimiento,Referencia,
          CONVERT(decimal(28,4),-SUM(Valor)) Saldo,
          CASE WHEN Factura<>'' AND TipoFactura<>'' AND ClienteProveedor<>'' THEN 1 ELSE 0 END Documentada,
          CASE WHEN ISDATE(Vencimiento)=1 AND Vencimiento LIKE '[12][0-9][0-9][0-9]/[01][0-9]/[0-3][0-9]' THEN CONVERT(date,Vencimiento,111) END Vence
        INTO #WObligations FROM #WSupplier GROUP BY ProveedorClave,Cuenta,Bu,ClienteProveedor,TipoFactura,Factura,Vencimiento,Referencia HAVING SUM(Valor)<0;
        CREATE INDEX IX_WObligations_Due ON #WObligations(ProveedorClave,Vence) INCLUDE(Saldo,Documentada);
        SELECT o.ProveedorClave,SUM(o.Saldo) Saldo,
          SUM(CASE WHEN o.Documentada=1 AND o.Vence<@Hasta THEN o.Saldo ELSE 0 END) Vencido,
          nextDue.Fecha ProximoVencimiento,
          CASE WHEN nextDue.Fecha IS NOT NULL THEN SUM(CASE WHEN o.Documentada=1 AND o.Vence=nextDue.Fecha THEN o.Saldo ELSE 0 END) END PorVencer,
          COUNT_BIG(CASE WHEN o.Documentada=1 THEN 1 END) Obligaciones,
          SUM(CASE WHEN o.Documentada=0 THEN o.Saldo ELSE 0 END) SaldoSinDocumento,
          SUM(CASE WHEN o.Documentada=0 OR o.Vence IS NULL THEN o.Saldo ELSE 0 END) SaldoSinVencimiento
        INTO #WDebts FROM #WObligations o OUTER APPLY(SELECT MIN(v.Vence) Fecha FROM #WObligations v
          WHERE v.ProveedorClave=o.ProveedorClave AND v.Documentada=1 AND v.Vence>=@Hasta) nextDue
        GROUP BY o.ProveedorClave,nextDue.Fecha;

        SELECT TipoLiquidez Tipo,Cuenta,MAX(Nombre) Nombre,
          SUM(CASE WHEN Fecha<@Desde THEN Valor ELSE 0 END) SaldoInicial,SUM(Valor) SaldoFinal
        INTO #WLiquidity FROM #WMov WHERE TipoLiquidez<>'' AND Fecha<=@Hasta GROUP BY TipoLiquidez,Cuenta
        HAVING SUM(CASE WHEN Fecha<@Desde THEN Valor ELSE 0 END)<>0 OR SUM(Valor)<>0 OR COUNT_BIG(CASE WHEN Fecha>=@Desde THEN 1 END)>0;
        SELECT Fecha,TipoLiquidez Tipo,Cuenta,SUM(Valor) Neto INTO #WLiquidityMovements FROM #WMov
        WHERE TipoLiquidez<>'' AND Fecha BETWEEN @Desde AND @Hasta GROUP BY Fecha,TipoLiquidez,Cuenta;

        SELECT * INTO #WCustomers FROM #WMov WHERE Indicador=2 AND IndicadorMovimiento='2' AND Cuenta LIKE '13%' AND Fecha<=@Hasta;
        CREATE CLUSTERED INDEX IX_WCustomers_Key ON #WCustomers(Cuenta,Bu,ClienteProveedor,TipoFactura,Factura,Vencimiento,Referencia);
        SELECT Cuenta,Bu,ClienteProveedor,TipoFactura,Factura,Vencimiento,Referencia,
          CASE WHEN ClienteProveedor<>'' AND TipoFactura<>'' AND Factura<>''
            AND COUNT(DISTINCT CASE WHEN Valor<>0 THEN NULLIF(Centro,'') END)=1 AND COUNT_BIG(CASE WHEN Valor>0 THEN 1 END)>0
            AND COUNT_BIG(CASE WHEN Valor>0 AND Centro='' THEN 1 END)=0 THEN MIN(CASE WHEN Valor<>0 THEN NULLIF(Centro,'') END) ELSE '' END CentroOrigen,
          CONVERT(decimal(28,4),CASE WHEN SUM(CASE WHEN Fecha<@Desde THEN Valor ELSE 0 END)>0 THEN SUM(CASE WHEN Fecha<@Desde THEN Valor ELSE 0 END) ELSE 0 END) SaldoInicial,
          CONVERT(decimal(28,4),CASE WHEN SUM(Valor)>0 THEN SUM(Valor) ELSE 0 END) SaldoFinal
        INTO #WCustomerObligations FROM #WCustomers GROUP BY Cuenta,Bu,ClienteProveedor,TipoFactura,Factura,Vencimiento,Referencia;
        CREATE UNIQUE CLUSTERED INDEX IX_WCustomerObligations_Key ON #WCustomerObligations(Cuenta,Bu,ClienteProveedor,TipoFactura,Factura,Vencimiento,Referencia);
        SELECT Cuenta,CentroOrigen Centro,SUM(SaldoInicial) SaldoInicial,SUM(SaldoFinal) SaldoFinal
        INTO #WPortfolio FROM #WCustomerObligations GROUP BY Cuenta,CentroOrigen HAVING SUM(SaldoInicial)<>0 OR SUM(SaldoFinal)<>0;
        SELECT m.*,o.CentroOrigen INTO #WCollectionSource FROM #WCustomers m JOIN #WCustomerObligations o
          ON o.Cuenta=m.Cuenta AND o.Bu=m.Bu AND o.ClienteProveedor=m.ClienteProveedor AND o.TipoFactura=m.TipoFactura
          AND o.Factura=m.Factura AND o.Vencimiento=m.Vencimiento AND o.Referencia=m.Referencia
        WHERE m.Fecha>=@Desde AND m.TipoDocumento='001' AND m.Valor<>0;
        SELECT Fecha,Cuenta,CentroOrigen,Periodo,Fuente,Documento INTO #WCollectionDocuments FROM #WCollectionSource
        GROUP BY Fecha,Cuenta,CentroOrigen,Periodo,Fuente,Documento;
        SELECT Fecha,Cuenta,CentroOrigen Centro,SUM(CASE WHEN Valor<0 THEN -Valor ELSE 0 END) Abonos,
          SUM(CASE WHEN Valor>0 THEN Valor ELSE 0 END) Debitos,SUM(-Valor) Neto
        INTO #WCollections FROM #WCollectionSource GROUP BY Fecha,Cuenta,CentroOrigen;
        IF (SELECT COUNT_BIG(*) FROM #WPayments)>@Limite OR (SELECT COUNT_BIG(*) FROM #WDebts)>@Limite
          OR (SELECT COUNT_BIG(*) FROM #WLiquidity)>@Limite OR (SELECT COUNT_BIG(*) FROM #WLiquidityMovements)>@Limite
          OR (SELECT COUNT_BIG(*) FROM #WCollections)>@Limite OR (SELECT COUNT_BIG(*) FROM #WPortfolio)>@Limite
          THROW 52780,'La información semanal de Zeus excede el límite por sección.',1;

        SELECT (SELECT COUNT_BIG(*) FROM #WMov WHERE Fecha IS NULL),
          (SELECT COUNT_BIG(*) FROM #WPaymentLines WHERE NitProveedor=''),
          (SELECT COALESCE(SUM(SaldoSinDocumento),0) FROM #WDebts),
          (SELECT COUNT_BIG(*) FROM #WObligations WHERE Documentada=0 OR Vence IS NULL),
          (SELECT COUNT_BIG(*) FROM #WCollectionSource WHERE CentroOrigen=''),
          (SELECT COALESCE(SUM(SaldoInicial),0) FROM #WPortfolio WHERE Centro=''),
          (SELECT COUNT_BIG(*) FROM #WCollectionSource WHERE Factura='' OR TipoFactura='' OR ClienteProveedor='');
        SELECT p.Fecha,ISNULL(t.Codigo,''),t.Nit,t.Proveedor,p.Debitos,p.Creditos,p.Neto,
          (SELECT COUNT_BIG(*) FROM #WPaymentDocuments d WHERE d.Fecha=p.Fecha AND d.ProveedorClave=p.ProveedorClave)
        FROM #WPayments p JOIN #WParties t ON t.ProveedorClave=p.ProveedorClave ORDER BY p.Fecha,t.Nit,t.Codigo;
        SELECT ISNULL(p.Codigo,''),p.Nit,p.Proveedor,d.Saldo,d.Vencido,d.ProximoVencimiento,d.PorVencer,d.Obligaciones,d.SaldoSinDocumento,d.SaldoSinVencimiento
        FROM #WDebts d JOIN #WParties p ON p.ProveedorClave=d.ProveedorClave ORDER BY p.Nit,p.Codigo;
        SELECT Tipo,Cuenta,Nombre,SaldoInicial,SaldoFinal FROM #WLiquidity ORDER BY Tipo,Cuenta;
        SELECT Fecha,Tipo,Cuenta,Neto FROM #WLiquidityMovements ORDER BY Fecha,Tipo,Cuenta;
        SELECT c.Fecha,c.Cuenta,c.Centro,CASE WHEN c.Centro='' THEN N'Sin centro atribuible' ELSE RTRIM(ISNULL(m.DESCENCO,c.Centro)) END,
          CONVERT(bit,CASE WHEN c.Centro<>'' THEN 1 ELSE 0 END),c.Abonos,c.Debitos,c.Neto,
          (SELECT COUNT_BIG(*) FROM #WCollectionDocuments d WHERE d.Fecha=c.Fecha AND d.Cuenta=c.Cuenta AND d.CentroOrigen=c.Centro)
        FROM #WCollections c LEFT JOIN dbo.MAECCO m ON m.IDCENCO=c.Centro ORDER BY c.Fecha,c.Cuenta,c.Centro;
        SELECT c.Cuenta,c.Centro,CASE WHEN c.Centro='' THEN N'Sin centro atribuible' ELSE RTRIM(ISNULL(m.DESCENCO,c.Centro)) END,
          CONVERT(bit,CASE WHEN c.Centro<>'' THEN 1 ELSE 0 END),c.SaldoInicial,c.SaldoFinal
        FROM #WPortfolio c LEFT JOIN dbo.MAECCO m ON m.IDCENCO=c.Centro ORDER BY c.Cuenta,c.Centro;
        DROP TABLE #WCollections,#WCollectionDocuments,#WCollectionSource,#WPortfolio,#WCustomerObligations,#WCustomers,
          #WLiquidityMovements,#WLiquidity,#WDebts,#WObligations,#WPayments,#WPaymentDocuments,#WPaymentLines,#WTreasuryDocuments,#WParties,#WSupplier,#WSupplierSource,#WMov,#WAccounts;
        """;
}
