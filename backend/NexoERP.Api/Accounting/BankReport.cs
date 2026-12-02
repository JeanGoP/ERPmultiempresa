using System.Data;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Security;

namespace NexoERP.Api.Accounting;

public sealed record BankReportAccount(string Cuenta,string Nombre,string BancoCodigo,string Banco,string CuentaBancaria,
    decimal SaldoInicial,decimal Ingresos,decimal Egresos,decimal SaldoFinal);
public sealed record BankReportMovement(DateOnly Fecha,string Periodo,string Fuente,string NombreFuente,string Documento,int Consecutivo,
    string Cuenta,string NombreCuenta,string BancoCodigo,string Banco,string CuentaBancaria,string Nit,string Tercero,string CentroCosto,
    string NombreCentro,string Descripcion,string Referencia,string Soporte,string Conciliacion,string UnidadNegocio,string Usuario,
    decimal Ingreso,decimal Egreso,decimal Saldo);
public sealed record BankReportResult(DateOnly Desde,DateOnly Hasta,CashReportTotals Resumen,List<BankReportAccount> Cuentas,
    List<BankReportMovement> Movimientos,int Pagina,int TamanoPagina,int TotalPaginas,DateTime GeneradoEnUtc);

public sealed class BankReport(AccountingReports accounting)
{
    public const int PageSize=50;
    public const int ExportLimit=50000;
    // Incluye corrientes/ahorros y otras cuentas disponibles configuradas con banco; excluye caja e inversiones.
    internal const string AccountPredicate="a.TIPOCTA='D' AND (a.CODICTA LIKE '1110%' OR a.CODICTA LIKE '1120%' OR (a.CODICTA LIKE '11%' AND a.CODICTA NOT LIKE '1105%' AND NULLIF(RTRIM(a.IDBANCO),'') IS NOT NULL))";

    public static void Validate(DateOnly from,DateOnly to,string bank,string account,string center,int page)
    {
        if(from>to||from.Year<2000||to.Year>2100||to.DayNumber-from.DayNumber>366)
            throw new ArgumentException("Selecciona fechas válidas dentro de un período máximo de un año.");
        if(bank.Length>3||account.Length>16||center.Length>16||page<1||bank.Any(char.IsControl)||center.Any(char.IsControl)
            ||(account.Length>0&&(!account.StartsWith("11",StringComparison.Ordinal)||account.StartsWith("1105",StringComparison.Ordinal)||!account.All(char.IsAsciiDigit))))
            throw new ArgumentException("Selecciona un banco, una cuenta bancaria o un centro de costo válido del sistema contable.");
    }

    public async Task<BankReportResult> GetAsync(long company,DateOnly from,DateOnly to,string? bank,string? account,string? center,int page,bool export,CancellationToken ct)
    {
        bank=(bank??"").Trim();account=(account??"").Trim();center=(center??"").Trim();Validate(from,to,bank,account,center,page);
        await using var connection=await accounting.OpenZeusAsync(company,ct);
        await using var command=connection.CreateCommand();command.CommandTimeout=90;command.CommandText=QuerySql;
        command.Parameters.Add("@Desde",SqlDbType.Date).Value=from.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Hasta",SqlDbType.Date).Value=to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Banco",SqlDbType.VarChar,3).Value=bank;command.Parameters.Add("@Cuenta",SqlDbType.VarChar,16).Value=account;
        command.Parameters.Add("@Centro",SqlDbType.VarChar,16).Value=center;command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;
        command.Parameters.Add("@Tamano",SqlDbType.Int).Value=PageSize;command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;command.Parameters.Add("@Limite",SqlDbType.Int).Value=ExportLimit;
        await using var reader=await command.ExecuteReaderAsync(ct);await reader.ReadAsync(ct);
        var totals=new CashReportTotals(reader.GetDecimal(0),reader.GetDecimal(1),reader.GetDecimal(2),reader.GetDecimal(3),reader.GetInt64(4));
        var actualPage=reader.GetInt32(5);var totalPages=reader.GetInt32(6);
        if(export&&totals.Movimientos>ExportLimit)throw new ArgumentException($"La consulta supera {ExportLimit:N0} movimientos. Reduce el período o selecciona un banco o cuenta para descargar el reporte completo.");
        var accounts=new List<BankReportAccount>();var movements=new List<BankReportMovement>();
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))accounts.Add(new(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetDecimal(5),reader.GetDecimal(6),reader.GetDecimal(7),reader.GetDecimal(8)));
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))movements.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetInt32(5),
            reader.GetString(6),reader.GetString(7),reader.GetString(8),reader.GetString(9),reader.GetString(10),reader.GetString(11),reader.GetString(12),reader.GetString(13),reader.GetString(14),
            reader.GetString(15),reader.GetString(16),reader.GetString(17),reader.GetString(18),reader.GetString(19),reader.GetString(20),reader.GetDecimal(21),reader.GetDecimal(22),reader.GetDecimal(23)));
        return new(from,to,totals,accounts,movements,actualPage,export?movements.Count:PageSize,totalPages,DateTime.UtcNow);
    }

    internal static string QuerySql=>"""
        SET NOCOUNT ON;
        SELECT RTRIM(a.CODICTA) Cuenta,RTRIM(ISNULL(a.DESCCTA,'')) Nombre,RTRIM(ISNULL(a.IDBANCO,'')) BancoCodigo,
          RTRIM(ISNULL(b.NOMBANCO,'')) Banco,RTRIM(ISNULL(a.CTACORRIENTE,'')) CuentaBancaria
        INTO #NexoCuentasBanco FROM dbo.MAECONT a LEFT JOIN dbo.BANCOS b ON b.IDBANCO=a.IDBANCO
        WHERE
        """+" "+AccountPredicate+" "+"""

          AND (@Banco='' OR a.IDBANCO=@Banco) AND (@Cuenta='' OR a.CODICTA=@Cuenta);

        SELECT CONVERT(date,m.FECHATRA,111) Fecha,m.ANOTRA,m.IDFUENTE,m.NUMDOCTRA,m.CONSECUTRA,RTRIM(m.CODICTA) Cuenta,
          CONVERT(decimal(28,4),m.VALORTRA) Valor
        INTO #NexoBancos FROM dbo.TRANSAC m JOIN #NexoCuentasBanco a ON a.Cuenta=m.CODICTA
        WHERE m.STATUSTRA IN('AC','XA') AND m.FECHATRA<CONVERT(char(10),DATEADD(day,1,@Hasta),111)
          AND (@Centro='' OR m.IDCENCO=@Centro OR (@Centro='__SIN_CENTRO__' AND NULLIF(RTRIM(m.IDCENCO),'') IS NULL));

        SELECT Cuenta,SUM(CASE WHEN Fecha<@Desde THEN Valor ELSE 0 END) SaldoInicial,
          SUM(CASE WHEN Fecha>=@Desde AND Valor>0 THEN Valor ELSE 0 END) Ingresos,
          SUM(CASE WHEN Fecha>=@Desde AND Valor<0 THEN -Valor ELSE 0 END) Egresos,SUM(Valor) SaldoFinal
        INTO #NexoBancosSaldos FROM #NexoBancos GROUP BY Cuenta;
        DECLARE @Cantidad bigint=(SELECT COUNT_BIG(*) FROM #NexoBancos WHERE Fecha>=@Desde);
        DECLARE @Paginas int=CASE WHEN @Cantidad=0 THEN 1 ELSE CONVERT(int,CEILING(CONVERT(decimal(20,2),@Cantidad)/@Tamano)) END;
        DECLARE @Actual int=CASE WHEN @Pagina>@Paginas THEN @Paginas ELSE @Pagina END;
        SELECT COALESCE(SUM(SaldoInicial),0),COALESCE(SUM(Ingresos),0),COALESCE(SUM(Egresos),0),COALESCE(SUM(SaldoFinal),0),@Cantidad,@Actual,@Paginas
          FROM #NexoBancosSaldos;
        SELECT a.Cuenta,a.Nombre,a.BancoCodigo,a.Banco,a.CuentaBancaria,s.SaldoInicial,s.Ingresos,s.Egresos,s.SaldoFinal
          FROM #NexoBancosSaldos s JOIN #NexoCuentasBanco a ON a.Cuenta=s.Cuenta
          WHERE s.SaldoInicial<>0 OR s.Ingresos<>0 OR s.Egresos<>0 OR s.SaldoFinal<>0
            OR EXISTS(SELECT 1 FROM #NexoBancos m WHERE m.Cuenta=s.Cuenta AND m.Fecha>=@Desde) ORDER BY a.Banco,a.Cuenta;
        WITH Ordenado AS (
          SELECT r.*,s.SaldoInicial+SUM(r.Valor) OVER(PARTITION BY r.Cuenta ORDER BY r.Fecha,r.ANOTRA,r.IDFUENTE,r.NUMDOCTRA,r.CONSECUTRA ROWS UNBOUNDED PRECEDING) Saldo,
            ROW_NUMBER() OVER(ORDER BY r.Fecha,r.ANOTRA,r.IDFUENTE,r.NUMDOCTRA,r.CONSECUTRA) Fila
          FROM #NexoBancos r JOIN #NexoBancosSaldos s ON s.Cuenta=r.Cuenta WHERE r.Fecha>=@Desde
        ),Pagina AS (
          SELECT * FROM Ordenado WHERE (@Exportar=1 AND @Cantidad<=@Limite)
            OR (@Exportar=0 AND Fila>CONVERT(bigint,(@Actual-1))*@Tamano AND Fila<=CONVERT(bigint,@Actual)*@Tamano)
        )
        SELECT r.Fecha,RTRIM(r.ANOTRA),RTRIM(r.IDFUENTE),RTRIM(ISNULL(f.DESFUENTE,'')),RTRIM(r.NUMDOCTRA),r.CONSECUTRA,
          a.Cuenta,a.Nombre,a.BancoCodigo,a.Banco,a.CuentaBancaria,RTRIM(ISNULL(m.NITTRA,'')),RTRIM(ISNULL(t.NOMBRETER,'')),
          RTRIM(ISNULL(m.IDCENCO,'')),RTRIM(ISNULL(cc.DESCENCO,'')),RTRIM(ISNULL(m.DESCRITRA,'')),RTRIM(ISNULL(m.REFEFAC,'')),
          CASE WHEN NULLIF(RTRIM(m.Voucher),'') IS NULL THEN RTRIM(ISNULL(d.CHEDCTO,''))
            WHEN NULLIF(RTRIM(d.CHEDCTO),'') IS NULL OR RTRIM(m.Voucher)=RTRIM(d.CHEDCTO) THEN RTRIM(m.Voucher)
            ELSE RTRIM(m.Voucher)+' / '+RTRIM(d.CHEDCTO) END Soporte,
          CASE WHEN UPPER(RTRIM(ISNULL(m.CONCILTRA,''))) IN('','NULL') THEN '' ELSE RTRIM(m.CONCILTRA) END Conciliacion,
          RTRIM(ISNULL(m.BU,'')),RTRIM(ISNULL(m.IDUSUARIO,'')),
          CASE WHEN r.Valor>0 THEN r.Valor ELSE 0 END Ingreso,CASE WHEN r.Valor<0 THEN -r.Valor ELSE 0 END Egreso,r.Saldo
        FROM Pagina r JOIN dbo.TRANSAC m ON m.ANOTRA=r.ANOTRA AND m.IDFUENTE=r.IDFUENTE AND m.NUMDOCTRA=r.NUMDOCTRA AND m.CONSECUTRA=r.CONSECUTRA
        JOIN #NexoCuentasBanco a ON a.Cuenta=r.Cuenta
        LEFT JOIN dbo.FUENTES f ON f.IDFUENTE=r.IDFUENTE LEFT JOIN dbo.TERCEROS t ON t.IDTERCERO=m.NITTRA
        LEFT JOIN dbo.MAECCO cc ON cc.IDCENCO=m.IDCENCO
        LEFT JOIN dbo.DOCUMENT d ON d.ANODCTO=r.ANOTRA AND d.FNTEDCTO=r.IDFUENTE AND d.NUMEDCTO=r.NUMDOCTRA
        ORDER BY r.Fila;
        DROP TABLE #NexoBancosSaldos;
        DROP TABLE #NexoBancos;
        DROP TABLE #NexoCuentasBanco;
        """;
}

public static class BankReportModule
{
    public static void MapBankReport(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{empresaId:long}/bank-report",async(long empresaId,DateOnly? desde,DateOnly? hasta,string? banco,string? cuenta,string? centro,
            int? pagina,bool? exportar,BankReport reports,CancellationToken ct)=>
        {
            try
            {
                var end=hasta??DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SA Pacific Standard Time"));
                return Results.Ok(await reports.GetAsync(empresaId,desde??new DateOnly(end.Year,end.Month,1),end,banco,cuenta,centro,pagina??1,exportar??false,ct));
            }
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo consultar el reporte de bancos en el sistema contable. Revisa la conexión de esta empresa y vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(AccountingReports.Permission);
    }
}
