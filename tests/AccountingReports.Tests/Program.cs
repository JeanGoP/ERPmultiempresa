using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Accounting;

WeeklyManagementPeriodChecks.Run();
var testConnection=Environment.GetEnvironmentVariable("NEXO_ACCOUNTING_TEST_CONNECTION")
    ?? "Server=(localdb)\\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True";
{
    await using var connection=new SqlConnection(testConnection);
    await connection.OpenAsync();
    await using var command=connection.CreateCommand();
    command.CommandText="""
        CREATE TABLE #TRANSAC(IDFUENTE char(2),NUMDOCTRA char(10),FECHATRA datetime,CODICTA char(16),VALORTRA decimal(18,2),
          REFEFAC varchar(20),DESCRITRA varchar(100),IDCENCO char(8),NITTRA char(15),STATUSTRA char(2));
        CREATE TABLE #MAECONT(CODICTA char(16),DESCCTA varchar(40),IDMONEDA char(3) NULL);
        CREATE TABLE #FUENTES(IDFUENTE char(2),DESFUENTE varchar(40));
        CREATE TABLE #TERCEROS(IDTERCERO char(15),NOMBRETER varchar(60));
        CREATE TABLE #CLIENTES(IDCLIENTE char(10),IDTERCERO varchar(25),RAZONCIAL varchar(250));
        CREATE TABLE #PROVEEDORES(IDPROVE char(10),IDTERCERO varchar(25),RAZONCIAL varchar(250));
        CREATE TABLE #FACTURAS_BU(BU varchar(25),CODICTA char(16),IDUNIDAD char(3),IDCLIPRV char(10),
          TIPOFACT char(3),NUMEFAC varchar(15),VENCFAC char(10),REFEFAC varchar(25),ANOMESFAC char(7),SACTFAC money);
        INSERT #MAECONT VALUES('110505','Caja',NULL),('4135','Ingresos',NULL);
        INSERT #FUENTES VALUES('09','Notas'),('21','Factura');
        INSERT #TERCEROS VALUES('9001','Tercero anterior');
        INSERT #TRANSAC VALUES
          ('09','0000000001','2020-01-01','110505',100,'','Histórico','01','9001','AC'),
          ('09','0000000001','2020-01-01','4135',-100,'','Histórico','01','9001','AC'),
          ('21','0000000002','2026-06-01','110505',50,'','Nexo','01','9001','XA'),
          ('21','0000000002','2026-06-01','4135',-50,'','Nexo','01','9001','XA'),
          ('21','0000000003','2026-06-02','110505',500,'','No vigente','01','9001','AN');
        """;
    await command.ExecuteNonQueryAsync();
    var type=typeof(AccountingReports);
    var baseSql=(string)type.GetField("BaseSql",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!;
    var balanceSql=(string)type.GetMethod("BalanceSql",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,["1,2,3,4,5,6,7,8,9"])!;
    command.CommandText=(baseSql+balanceSql).Replace("dbo.TRANSAC","#TRANSAC",StringComparison.Ordinal)
        .Replace("dbo.MAECONT","#MAECONT",StringComparison.Ordinal)
        .Replace("dbo.FUENTES","#FUENTES",StringComparison.Ordinal)
        .Replace("dbo.TERCEROS","#TERCEROS",StringComparison.Ordinal);
    command.Parameters.Add("@Hasta",SqlDbType.Date).Value=new DateTime(2026,12,31);
    command.Parameters.Add("@Desde",SqlDbType.Date).Value=new DateTime(2026,1,1);
    command.Parameters.Add("@Cuenta",SqlDbType.VarChar,30).Value="";
    command.Parameters.Add("@Centro",SqlDbType.VarChar,50).Value="";
    command.Parameters.Add("@Tercero",SqlDbType.NVarChar,100).Value="";
    command.Parameters.Add("@TerceroExacto",SqlDbType.Bit).Value=false;
    var result=new Dictionary<string,(decimal initial,decimal debits,decimal credits,decimal final)>();
    await using(var reader=await command.ExecuteReaderAsync())
        while(await reader.ReadAsync())result.Add(reader.GetString(0).Trim(),(reader.GetDecimal(2),reader.GetDecimal(3),reader.GetDecimal(4),reader.GetDecimal(5)));
    if(result.Count!=2||result["110505"]!=(100m,50m,0m,150m)||result["4135"]!=(-100m,0m,50m,-150m))
        throw new Exception("El balance no incluyó el histórico Zeus, duplicó Nexo o incluyó un movimiento anulado.");
    foreach(var queryName in new[]{"DetailSql","ThirdPartySql","TaxSql","CostCenterSql","DocumentSql","AccountsSql"})
    {
        command.CommandText=(baseSql+(string)type.GetField(queryName,BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!)
            .Replace("dbo.TRANSAC","#TRANSAC",StringComparison.Ordinal)
            .Replace("dbo.MAECONT","#MAECONT",StringComparison.Ordinal)
            .Replace("dbo.FUENTES","#FUENTES",StringComparison.Ordinal)
            .Replace("dbo.TERCEROS","#TERCEROS",StringComparison.Ordinal);
        await using var reader=await command.ExecuteReaderAsync();
        while(await reader.ReadAsync()){}
    }
    command.CommandText="""
        INSERT #MAECONT(CODICTA,DESCCTA,IDMONEDA) VALUES('130505','Cartera clientes',NULL),('220505','Proveedores',NULL);
        INSERT #CLIENTES VALUES('C1','9001','Cliente anterior');
        INSERT #PROVEEDORES VALUES('P1','9002','Proveedor anterior');
        INSERT #FACTURAS_BU VALUES
          ('Local','130505','','C1','FA','F1','2026/10/03','','2026/09',1000),
          ('Local','130505','','C1','FA','F1','2026/10/03','','2026/11',600),
          ('Local','130505','','C1','FA','F1','2026/11/03','','2026/11',300),
          ('Local','220505','','P1','FA','F1','2026/10/03','','2026/09',-500),
          ('Local','220505','','P1','FA','F1','2026/10/03','','2026/11',-200);
        """;
    await command.ExecuteNonQueryAsync();
    var portfolio=type.GetMethod("PortfolioSql",BindingFlags.NonPublic|BindingFlags.Static)!;
    foreach(var (suppliers,expectedCount,expectedTotal) in new[]{(false,2,900m),(true,1,200m)})
    {
        command.CommandText=((string)portfolio.Invoke(null,[suppliers])!)
            .Replace("dbo.FACTURAS_BU","#FACTURAS_BU",StringComparison.Ordinal)
            .Replace("dbo.MAECONT","#MAECONT",StringComparison.Ordinal)
            .Replace("dbo.CLIENTES","#CLIENTES",StringComparison.Ordinal)
            .Replace("dbo.PROVEEDORES","#PROVEEDORES",StringComparison.Ordinal)
            .Replace("dbo.TERCEROS","#TERCEROS",StringComparison.Ordinal);
        var count=0;var total=0m;
        await using var reader=await command.ExecuteReaderAsync();
        while(await reader.ReadAsync()){count++;total+=reader.GetDecimal(10);}
        if(count!=expectedCount||total!=expectedTotal)throw new Exception("La cartera Zeus mezcló períodos, cuotas o saldos de clientes y proveedores.");
    }
    Console.WriteLine("Informes Zeus: histórico contable y cartera vigente por obligación correctos.");
    await CashReportChecks.RunAsync(connection);
    await AccountingLookupChecks.RunAsync(connection);
    await PortfolioCollectionChecks.RunAsync(connection);
    await BankReportChecks.RunAsync(connection);
    await ConsolidatedInventoryChecks.RunAsync(connection);
    await CommercialStatisticsChecks.RunAsync(connection);
    await SalesProfitabilityChecks.RunAsync(connection);
    await WeeklyZeusChecks.RunAsync(connection);
}
