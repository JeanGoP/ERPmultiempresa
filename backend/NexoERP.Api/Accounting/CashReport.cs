using System.Data;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Security;
using NexoERP.Api.Zeus;

namespace NexoERP.Api.Accounting;

public sealed record CashReportOption(string Codigo,string Nombre);
public sealed record CashReportTotals(decimal SaldoInicial,decimal Ingresos,decimal Egresos,decimal SaldoFinal,long Movimientos);
public sealed record CashReportAccount(string Cuenta,string Nombre,decimal SaldoInicial,decimal Ingresos,decimal Egresos,decimal SaldoFinal);
public sealed record CashReportMovement(DateOnly Fecha,string Fuente,string NombreFuente,string Documento,string Cuenta,
    string NombreCuenta,string Nit,string Tercero,string Descripcion,string Referencia,string CentroCosto,
    string UnidadNegocio,string Usuario,decimal Ingreso,decimal Egreso,decimal Saldo);
public sealed record CashReportResult(DateOnly Desde,DateOnly Hasta,string Cuenta,string Centro,CashReportTotals Resumen,
    List<CashReportAccount> Cuentas,List<CashReportMovement> Movimientos,int Pagina,int TamanoPagina,int TotalPaginas,DateTime GeneradoEnUtc);

public sealed class CashReport(ZeusConnectionStore connections,ZeusRepository settings)
{
    public const int PageSize=50;
    public const int ExportLimit=50000;

    private async Task<SqlConnection> OpenAsync(long company,CancellationToken ct)
    {
        var secret=await connections.ResolveAsync(company,ct);
        if(string.IsNullOrWhiteSpace(secret))throw new ArgumentException("Configura la conexión contable de esta empresa para consultar Caja.");
        var builder=new SqlConnectionStringBuilder(secret){ApplicationName="NexoERP.InformeCaja.Zeus",ConnectTimeout=15,Enlist=false};
        var expected=(await settings.SettingsAsync(company,ct))?.Configuracion;
        if(expected is null||!string.Equals(builder.DataSource,expected.ServidorEsperado,StringComparison.OrdinalIgnoreCase)
            ||!string.Equals(builder.InitialCatalog,expected.BaseEsperada,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("La conexión contable no coincide con el destino configurado para esta empresa.");
        var connection=new SqlConnection(builder.ConnectionString);
        try{await connection.OpenAsync(ct);return connection;}catch{await connection.DisposeAsync();throw;}
    }

    public async Task<object> OptionsAsync(long company,CancellationToken ct)
    {
        await using var connection=await OpenAsync(company,ct);
        await using var command=connection.CreateCommand();command.CommandTimeout=60;
        command.CommandText="""
            SELECT RTRIM(CODICTA),RTRIM(DESCCTA) FROM dbo.MAECONT
            WHERE CODICTA LIKE '1105%' AND TIPOCTA='D' ORDER BY CODICTA;
            SELECT RTRIM(IDCENCO),RTRIM(DESCENCO) FROM dbo.MAECCO WHERE TIPOCENCO='D' ORDER BY IDCENCO;
            """;
        var accounts=new List<CashReportOption>();var centers=new List<CashReportOption>();
        await using var reader=await command.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))accounts.Add(new(reader.GetString(0),reader.GetString(1)));
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))centers.Add(new(reader.GetString(0),reader.GetString(1)));
        return new{cuentas=accounts,centros=centers};
    }

    public static void Validate(DateOnly from,DateOnly to,string account,string center,int page)
    {
        if(from>to||from.Year<2000||to.Year>2100||to.DayNumber-from.DayNumber>366)
            throw new ArgumentException("Selecciona fechas válidas dentro de un período máximo de un año.");
        if(account.Length>16||(account.Length>0&&(!account.StartsWith("1105",StringComparison.Ordinal)||!account.All(char.IsAsciiDigit))))
            throw new ArgumentException("Selecciona una cuenta de caja del sistema contable (1105).");
        if(center.Length>16||center.Any(char.IsControl)||page<1)
            throw new ArgumentException("Los filtros de Caja no son válidos.");
    }

    public async Task<CashReportResult> GetAsync(long company,DateOnly from,DateOnly to,string? account,string? center,int page,bool export,CancellationToken ct)
    {
        account=(account??"").Trim();center=(center??"").Trim();Validate(from,to,account,center,page);
        await using var connection=await OpenAsync(company,ct);
        await using var command=connection.CreateCommand();command.CommandTimeout=90;command.CommandText=QuerySql;
        command.Parameters.Add("@Desde",SqlDbType.Date).Value=from.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Hasta",SqlDbType.Date).Value=to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Cuenta",SqlDbType.VarChar,16).Value=account;
        command.Parameters.Add("@Centro",SqlDbType.VarChar,16).Value=center;
        command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;
        command.Parameters.Add("@Tamano",SqlDbType.Int).Value=PageSize;
        command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;
        command.Parameters.Add("@Limite",SqlDbType.Int).Value=ExportLimit;
        await using var reader=await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        var totals=new CashReportTotals(reader.GetDecimal(0),reader.GetDecimal(1),reader.GetDecimal(2),reader.GetDecimal(3),reader.GetInt64(4));
        var actualPage=reader.GetInt32(5);var totalPages=reader.GetInt32(6);
        if(export&&totals.Movimientos>ExportLimit)throw new ArgumentException($"La consulta contiene más de {ExportLimit:N0} movimientos. Reduce el período o selecciona una caja para descargar el informe completo.");
        var accounts=new List<CashReportAccount>();var movements=new List<CashReportMovement>();
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))accounts.Add(new(reader.GetString(0),reader.GetString(1),reader.GetDecimal(2),reader.GetDecimal(3),reader.GetDecimal(4),reader.GetDecimal(5)));
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))movements.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetString(1),reader.GetString(2),reader.GetString(3),
            reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetString(7),reader.GetString(8),reader.GetString(9),reader.GetString(10),reader.GetString(11),reader.GetString(12),reader.GetDecimal(13),reader.GetDecimal(14),reader.GetDecimal(15)));
        return new(from,to,account,center,totals,accounts,movements,actualPage,export?movements.Count:PageSize,totalPages,DateTime.UtcNow);
    }

    internal const string QuerySql="""
        SET NOCOUNT ON;
        SELECT CONVERT(date,m.FECHATRA,111) Fecha,m.ANOTRA,m.IDFUENTE,m.NUMDOCTRA,m.CONSECUTRA,
          RTRIM(m.CODICTA) Cuenta,RTRIM(COALESCE(a.DESCCTA,m.CODICTA)) NombreCuenta,
          RTRIM(ISNULL(f.DESFUENTE,'')) NombreFuente,RTRIM(ISNULL(m.NITTRA,'')) Nit,
          RTRIM(ISNULL(t.NOMBRETER,'')) Tercero,RTRIM(ISNULL(m.DESCRITRA,'')) Descripcion,
          RTRIM(ISNULL(m.REFEFAC,'')) Referencia,RTRIM(ISNULL(m.IDCENCO,'')) CentroCosto,
          RTRIM(ISNULL(m.BU,'')) UnidadNegocio,RTRIM(ISNULL(m.IDUSUARIO,'')) Usuario,
          CONVERT(decimal(28,4),m.VALORTRA) Valor
        INTO #NexoCaja
        FROM dbo.TRANSAC m
        LEFT JOIN dbo.MAECONT a ON a.CODICTA=m.CODICTA
        LEFT JOIN dbo.FUENTES f ON f.IDFUENTE=m.IDFUENTE
        LEFT JOIN dbo.TERCEROS t ON t.IDTERCERO=m.NITTRA
        WHERE m.CODICTA LIKE '1105%' AND (@Cuenta='' OR m.CODICTA=@Cuenta)
          AND m.STATUSTRA IN('AC','XA') AND m.FECHATRA<CONVERT(char(10),DATEADD(day,1,@Hasta),111)
          AND (@Centro='' OR m.IDCENCO=@Centro OR (@Centro='__SIN_CENTRO__' AND NULLIF(RTRIM(m.IDCENCO),'') IS NULL));

        SELECT Cuenta,MAX(NombreCuenta) Nombre,
          SUM(CASE WHEN Fecha<@Desde THEN Valor ELSE 0 END) SaldoInicial,
          SUM(CASE WHEN Fecha>=@Desde AND Valor>0 THEN Valor ELSE 0 END) Ingresos,
          SUM(CASE WHEN Fecha>=@Desde AND Valor<0 THEN -Valor ELSE 0 END) Egresos,
          SUM(Valor) SaldoFinal
        INTO #NexoCajaSaldos FROM #NexoCaja GROUP BY Cuenta;
        DECLARE @Cantidad bigint=(SELECT COUNT_BIG(*) FROM #NexoCaja WHERE Fecha>=@Desde);
        DECLARE @Paginas int=CASE WHEN @Cantidad=0 THEN 1 ELSE CONVERT(int,CEILING(CONVERT(decimal(20,2),@Cantidad)/@Tamano)) END;
        DECLARE @Actual int=CASE WHEN @Pagina>@Paginas THEN @Paginas ELSE @Pagina END;
        SELECT COALESCE(SUM(SaldoInicial),0),COALESCE(SUM(Ingresos),0),COALESCE(SUM(Egresos),0),COALESCE(SUM(SaldoFinal),0),@Cantidad,@Actual,@Paginas
          FROM #NexoCajaSaldos;
        SELECT Cuenta,Nombre,SaldoInicial,Ingresos,Egresos,SaldoFinal FROM #NexoCajaSaldos
          WHERE SaldoInicial<>0 OR Ingresos<>0 OR Egresos<>0 OR SaldoFinal<>0 ORDER BY Cuenta;
        WITH Ordenado AS (
          SELECT c.*,s.SaldoInicial+SUM(c.Valor) OVER(PARTITION BY c.Cuenta ORDER BY c.Fecha,c.ANOTRA,c.IDFUENTE,c.NUMDOCTRA,c.CONSECUTRA ROWS UNBOUNDED PRECEDING) Saldo,
            ROW_NUMBER() OVER(ORDER BY c.Fecha,c.ANOTRA,c.IDFUENTE,c.NUMDOCTRA,c.CONSECUTRA) Fila
          FROM #NexoCaja c JOIN #NexoCajaSaldos s ON s.Cuenta=c.Cuenta WHERE c.Fecha>=@Desde
        )
        SELECT Fecha,RTRIM(IDFUENTE),NombreFuente,RTRIM(NUMDOCTRA),Cuenta,NombreCuenta,Nit,Tercero,Descripcion,Referencia,CentroCosto,UnidadNegocio,Usuario,
          CASE WHEN Valor>0 THEN Valor ELSE 0 END Ingreso,CASE WHEN Valor<0 THEN -Valor ELSE 0 END Egreso,Saldo
        FROM Ordenado WHERE (@Exportar=1 AND @Cantidad<=@Limite) OR (@Exportar=0 AND Fila>CONVERT(bigint,(@Actual-1))*@Tamano AND Fila<=CONVERT(bigint,@Actual)*@Tamano)
        ORDER BY Fila;
        DROP TABLE #NexoCajaSaldos;
        DROP TABLE #NexoCaja;
        """;
}

public static class CashReportModule
{
    public static void MapCashReport(this WebApplication app)
    {
        var group=app.MapGroup("/api/v1/companies/{empresaId:long}/cash-report");
        group.MapGet("/options",async(long empresaId,CashReport report,CancellationToken ct)=>
        {
            try{return Results.Ok(await report.OptionsAsync(empresaId,ct));}
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudieron leer las cuentas de caja en el sistema contable. Revisa la conexión de esta empresa."},statusCode:502);}
        }).RequireErpPermission(AccountingReports.Permission);
        group.MapGet("",async(long empresaId,DateOnly? desde,DateOnly? hasta,string? cuenta,string? centro,int? pagina,bool? exportar,CashReport report,CancellationToken ct)=>
        {
            try
            {
                var end=hasta??DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SA Pacific Standard Time"));
                return Results.Ok(await report.GetAsync(empresaId,desde??new DateOnly(end.Year,end.Month,1),end,cuenta,centro,pagina??1,exportar??false,ct));
            }
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo consultar Caja en el sistema contable. Revisa la conexión de esta empresa y vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(AccountingReports.Permission);
    }
}
