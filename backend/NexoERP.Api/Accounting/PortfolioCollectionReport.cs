using System.Data;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Security;

namespace NexoERP.Api.Accounting;

public sealed record CollectionTotals(decimal Abonos,decimal Debitos,decimal Neto,long Aplicaciones,long Comprobantes,long Clientes);
public sealed record CollectionSource(string Fuente,string Nombre,long Comprobantes,long Aplicaciones,decimal Abonos,decimal Debitos,decimal Neto);
public sealed record CollectionApplication(DateOnly Fecha,string Periodo,string Fuente,string NombreFuente,string Comprobante,int Consecutivo,
    string Nit,string Cliente,string CodigoCliente,string TipoFactura,string Factura,string Vencimiento,string Referencia,string Cuenta,
    string NombreCuenta,string CentroCosto,string NombreCentro,string UnidadNegocio,string Usuario,string Descripcion,decimal Abono,decimal Debito,decimal Neto);
public sealed record CollectionReportResult(DateOnly Desde,DateOnly Hasta,CollectionTotals Resumen,List<CollectionSource> Fuentes,
    List<CollectionApplication> Aplicaciones,int Pagina,int TamanoPagina,int TotalPaginas,DateTime GeneradoEnUtc);

public sealed class PortfolioCollectionReport(AccountingReports accounting)
{
    public const int PageSize=50;
    public const int ExportLimit=50000;

    public static void Validate(DateOnly from,DateOnly to,string account,string third,string center,string source,string movement,string search,int page)
    {
        if(from>to||from.Year<2000||to.Year>2100||to.DayNumber-from.DayNumber>366)
            throw new ArgumentException("Selecciona fechas válidas dentro de un período máximo de un año.");
        if(account.Length>16||(account.Length>0&&(!account.StartsWith("13",StringComparison.Ordinal)||!account.All(char.IsAsciiDigit))))
            throw new ArgumentException("Selecciona una cuenta de cartera del sistema contable o escribe su código o prefijo (13).");
        if(third.Length>100||center.Length>16||source.Length>2||search.Length>50||page<1
            ||third.Any(char.IsControl)||center.Any(char.IsControl)||source.Any(char.IsControl)||search.Any(char.IsControl)
            ||movement is not("" or "ABONO" or "DEBITO"))throw new ArgumentException("Revisa los filtros del reporte de recaudo.");
    }

    public async Task<CollectionReportResult> GetAsync(long company,DateOnly from,DateOnly to,string? account,string? third,string? center,
        string? source,string? movement,string? search,bool exactThird,int page,bool export,CancellationToken ct)
    {
        account=(account??"").Trim();third=(third??"").Trim();center=(center??"").Trim();source=(source??"").Trim();
        movement=(movement??"").Trim();search=(search??"").Trim();Validate(from,to,account,third,center,source,movement,search,page);
        await using var connection=await accounting.OpenZeusAsync(company,ct);
        await using var command=connection.CreateCommand();command.CommandTimeout=90;command.CommandText=QuerySql;
        command.Parameters.Add("@Desde",SqlDbType.Date).Value=from.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Hasta",SqlDbType.Date).Value=to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Cuenta",SqlDbType.VarChar,16).Value=account;
        command.Parameters.Add("@Tercero",SqlDbType.NVarChar,100).Value=third;
        command.Parameters.Add("@TerceroPatron",SqlDbType.NVarChar,210).Value="%"+AccountingReports.EscapeLookupTerm(third)+"%";
        command.Parameters.Add("@TerceroExacto",SqlDbType.Bit).Value=exactThird;
        command.Parameters.Add("@Centro",SqlDbType.VarChar,16).Value=center;
        command.Parameters.Add("@Fuente",SqlDbType.VarChar,2).Value=source;
        command.Parameters.Add("@Movimiento",SqlDbType.VarChar,10).Value=movement;
        command.Parameters.Add("@Busqueda",SqlDbType.NVarChar,110).Value="%"+AccountingReports.EscapeLookupTerm(search)+"%";
        command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;command.Parameters.Add("@Tamano",SqlDbType.Int).Value=PageSize;
        command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;command.Parameters.Add("@Limite",SqlDbType.Int).Value=ExportLimit;
        await using var reader=await command.ExecuteReaderAsync(ct);await reader.ReadAsync(ct);
        var totals=new CollectionTotals(reader.GetDecimal(0),reader.GetDecimal(1),reader.GetDecimal(2),reader.GetInt64(3),reader.GetInt64(4),reader.GetInt64(5));
        var actualPage=reader.GetInt32(6);var totalPages=reader.GetInt32(7);
        if(export&&totals.Aplicaciones>ExportLimit)throw new ArgumentException($"La consulta supera {ExportLimit:N0} aplicaciones. Reduce el período o usa los filtros para descargar el reporte completo.");
        var sources=new List<CollectionSource>();var applications=new List<CollectionApplication>();
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))sources.Add(new(reader.GetString(0),reader.GetString(1),reader.GetInt64(2),reader.GetInt64(3),reader.GetDecimal(4),reader.GetDecimal(5),reader.GetDecimal(6)));
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))applications.Add(new(DateOnly.FromDateTime(reader.GetDateTime(0)),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetInt32(5),
            reader.GetString(6),reader.GetString(7),reader.GetString(8),reader.GetString(9),reader.GetString(10),reader.GetString(11),reader.GetString(12),reader.GetString(13),reader.GetString(14),
            reader.GetString(15),reader.GetString(16),reader.GetString(17),reader.GetString(18),reader.GetString(19),reader.GetDecimal(20),reader.GetDecimal(21),reader.GetDecimal(22)));
        return new(from,to,totals,sources,applications,actualPage,export?applications.Count:PageSize,totalPages,DateTime.UtcNow);
    }

    // IDTIPDOC 001 es comprobante de ingreso. El importe se toma una sola vez por línea de cartera,
    // sin unir las contrapartidas de caja, mora o retención que podrían multiplicar cada aplicación.
    internal const string QuerySql="""
        SET NOCOUNT ON;
        SELECT CONVERT(date,m.FECHATRA,111) Fecha,RTRIM(m.ANOTRA) Periodo,RTRIM(m.IDFUENTE) Fuente,
          RTRIM(ISNULL(f.DESFUENTE,'')) NombreFuente,RTRIM(m.NUMDOCTRA) Comprobante,m.CONSECUTRA Consecutivo,
          party.Nit,RTRIM(COALESCE(NULLIF(t.NOMBRETER,''),NULLIF(p.RAZONCIAL,''),party.Nit)) Cliente,
          RTRIM(ISNULL(m.CLIPRV,'')) CodigoCliente,RTRIM(ISNULL(m.TIPOFAC,'')) TipoFactura,RTRIM(ISNULL(m.NUMEFAC,'')) Factura,
          REPLACE(RTRIM(ISNULL(m.VENCEFAC,'')),'/','-') Vencimiento,RTRIM(ISNULL(m.REFEFAC,'')) Referencia,
          RTRIM(m.CODICTA) Cuenta,RTRIM(ISNULL(a.DESCCTA,'')) NombreCuenta,RTRIM(ISNULL(m.IDCENCO,'')) CentroCosto,
          RTRIM(ISNULL(cc.DESCENCO,'')) NombreCentro,RTRIM(ISNULL(m.BU,'')) UnidadNegocio,
          RTRIM(ISNULL(m.IDUSUARIO,'')) Usuario,RTRIM(ISNULL(m.DESCRITRA,'')) Descripcion,
          CONVERT(decimal(28,4),CASE WHEN m.VALORTRA<0 THEN -m.VALORTRA ELSE 0 END) Abono,
          CONVERT(decimal(28,4),CASE WHEN m.VALORTRA>0 THEN m.VALORTRA ELSE 0 END) Debito,
          CONVERT(decimal(28,4),-m.VALORTRA) Neto
        INTO #NexoRecaudo
        FROM dbo.TRANSAC m
        JOIN dbo.FUENTES f ON f.IDFUENTE=m.IDFUENTE AND f.IDTIPDOC='001'
        JOIN dbo.MAECONT a ON a.CODICTA=m.CODICTA AND a.INDCPICTA=2
        LEFT JOIN dbo.CLIENTES p ON p.IDCLIENTE=m.CLIPRV
        CROSS APPLY (SELECT RTRIM(COALESCE(NULLIF(m.NITTRA,''),NULLIF(p.IDTERCERO,''),ISNULL(m.CLIPRV,''))) Nit) party
        LEFT JOIN dbo.TERCEROS t ON t.IDTERCERO=party.Nit
        LEFT JOIN dbo.MAECCO cc ON cc.IDCENCO=m.IDCENCO
        WHERE m.CODICTA LIKE '13%' AND m.INDCPITRA='2' AND m.STATUSTRA IN('AC','XA') AND m.VALORTRA<>0
          AND m.FECHATRA>=CONVERT(char(10),@Desde,111) AND m.FECHATRA<CONVERT(char(10),DATEADD(day,1,@Hasta),111)
          AND (@Cuenta='' OR m.CODICTA LIKE @Cuenta+'%') AND (@Fuente='' OR m.IDFUENTE=@Fuente)
          AND (@Centro='' OR m.IDCENCO=@Centro)
          AND (@Tercero='' OR (@TerceroExacto=1 AND party.Nit=@Tercero)
            OR (@TerceroExacto=0 AND (party.Nit COLLATE Latin1_General_100_CI_AI LIKE @TerceroPatron ESCAPE '~'
              OR COALESCE(t.NOMBRETER,p.RAZONCIAL,'') COLLATE Latin1_General_100_CI_AI LIKE @TerceroPatron ESCAPE '~')))
          AND (@Movimiento='' OR (@Movimiento='ABONO' AND m.VALORTRA<0) OR (@Movimiento='DEBITO' AND m.VALORTRA>0))
          AND (ISNULL(m.NUMEFAC,'') COLLATE Latin1_General_100_CI_AI LIKE @Busqueda ESCAPE '~'
            OR m.NUMDOCTRA COLLATE Latin1_General_100_CI_AI LIKE @Busqueda ESCAPE '~');

        SELECT Periodo,Fuente,Comprobante INTO #NexoRecaudoComprobantes FROM #NexoRecaudo GROUP BY Periodo,Fuente,Comprobante;
        DECLARE @Cantidad bigint=(SELECT COUNT_BIG(*) FROM #NexoRecaudo);
        DECLARE @Paginas int=CASE WHEN @Cantidad=0 THEN 1 ELSE CONVERT(int,CEILING(CONVERT(decimal(20,2),@Cantidad)/@Tamano)) END;
        DECLARE @Actual int=CASE WHEN @Pagina>@Paginas THEN @Paginas ELSE @Pagina END;
        SELECT COALESCE(SUM(Abono),0),COALESCE(SUM(Debito),0),COALESCE(SUM(Neto),0),@Cantidad,
          (SELECT COUNT_BIG(*) FROM #NexoRecaudoComprobantes),
          (SELECT COUNT_BIG(*) FROM (SELECT Nit FROM #NexoRecaudo WHERE Nit<>'' GROUP BY Nit) Clientes),@Actual,@Paginas
        FROM #NexoRecaudo;
        SELECT r.Fuente,MAX(r.NombreFuente) Nombre,
          (SELECT COUNT_BIG(*) FROM #NexoRecaudoComprobantes d WHERE d.Fuente=r.Fuente),
          COUNT_BIG(*),SUM(r.Abono),SUM(r.Debito),SUM(r.Neto) FROM #NexoRecaudo r GROUP BY r.Fuente ORDER BY r.Fuente;
        WITH Ordenado AS (
          SELECT *,ROW_NUMBER() OVER(ORDER BY Fecha,Periodo,Fuente,Comprobante,Consecutivo) Fila FROM #NexoRecaudo
        )
        SELECT Fecha,Periodo,Fuente,NombreFuente,Comprobante,Consecutivo,Nit,Cliente,CodigoCliente,TipoFactura,Factura,Vencimiento,Referencia,
          Cuenta,NombreCuenta,CentroCosto,NombreCentro,UnidadNegocio,Usuario,Descripcion,Abono,Debito,Neto FROM Ordenado
        WHERE (@Exportar=1 AND @Cantidad<=@Limite) OR (@Exportar=0 AND Fila>CONVERT(bigint,(@Actual-1))*@Tamano AND Fila<=CONVERT(bigint,@Actual)*@Tamano)
        ORDER BY Fila;
        DROP TABLE #NexoRecaudoComprobantes;
        DROP TABLE #NexoRecaudo;
        """;
}

public static class PortfolioCollectionReportModule
{
    public static void MapPortfolioCollectionReport(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{empresaId:long}/collections-report",async(long empresaId,DateOnly? desde,DateOnly? hasta,
            string? cuenta,string? tercero,string? centro,string? fuente,string? movimiento,string? q,bool? terceroExacto,int? pagina,bool? exportar,
            PortfolioCollectionReport reports,CancellationToken ct)=>
        {
            try
            {
                var end=hasta??DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SA Pacific Standard Time"));
                return Results.Ok(await reports.GetAsync(empresaId,desde??new DateOnly(end.Year,end.Month,1),end,cuenta,tercero,centro,fuente,movimiento,q,terceroExacto??false,pagina??1,exportar??false,ct));
            }
            catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
            catch(SqlException){return Results.Json(new{error="No se pudo consultar el recaudo de cartera en el sistema contable. Revisa la conexión de esta empresa y vuelve a intentar."},statusCode:502);}
        }).RequireErpPermission(AccountingReports.Permission);
    }
}
