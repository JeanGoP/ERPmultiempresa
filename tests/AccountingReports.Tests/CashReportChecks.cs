using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Accounting;

internal static class CashReportChecks
{
    public static async Task RunAsync(SqlConnection connection)
    {
        CashReport.Validate(new(2026,11,1),new(2026,11,30),"110505001","",1);
        foreach(var (account,center,page) in new[]{("111005","",1),("1105%","",1),("110505001",new string('x',17),1),("","",0)})
        {
            try{CashReport.Validate(new(2026,11,1),new(2026,11,30),account,center,page);throw new Exception("Filtro inválido aceptado.");}
            catch(ArgumentException){}
        }
        await using var command=connection.CreateCommand();
        command.CommandText="""
            CREATE TABLE #CashTRANSAC(ANOTRA varchar(7),IDFUENTE char(2),NUMDOCTRA char(10),CONSECUTRA int,FECHATRA char(10),CODICTA char(16),
              VALORTRA money,REFEFAC varchar(25),DESCRITRA varchar(40),IDCENCO char(16),NITTRA varchar(25),STATUSTRA char(2),BU varchar(25),IDUSUARIO varchar(15));
            CREATE TABLE #CashMAECONT(CODICTA char(16),DESCCTA varchar(40));
            CREATE TABLE #CashFUENTES(IDFUENTE char(2),DESFUENTE varchar(40));
            CREATE TABLE #CashTERCEROS(IDTERCERO varchar(25),NOMBRETER varchar(250));
            INSERT #CashMAECONT VALUES('110505001','Caja 1'),('110505002','Caja 2'),('111005','Banco');
            INSERT #CashFUENTES VALUES('09','Recibo');
            INSERT #CashTERCEROS VALUES('9001','Persona <prueba>');
            INSERT #CashTRANSAC VALUES
              ('202501','09','0000000001',1,'2025/01/01','110505001',1000,'','Histórico','01','9001','AC','Local','USR'),
              ('202610','09','0000000002',2,'2026/10/31','110505001',-100,'','Salida anterior','01','9001','AC','Local','USR'),
              ('202610','09','0000000003',3,'2026/10/01','110505002',400,'','Otra caja','01','','AC','Local','USR'),
              ('202611','09','0000000004',4,'2026/11/01','110505001',200,'R1','Ingreso','01','9001','AC','Local','USR'),
              ('202611','09','0000000004',5,'2026/11/01','111005',-5000,'R1','Banco excluido','01','9001','AC','Local','USR'),
              ('202611','09','0000000005',6,'2026/11/01','110505002',-100,'','Salida','01','','AC','Local','USR'),
              ('202611','09','0000000006',7,'2026/11/02','110505001',-50,'','Egreso','01','9001','AC','Local','USR'),
              ('202611','09','0000000007',8,'2026/11/03','110505001',25,'','Vigente XA','02','9001','XA','Local','USR'),
              ('202611','09','0000000008',9,'2026/11/03','110505002',50,'','Sin centro',NULL,'','AC','Local','USR'),
              ('202611','09','0000000009',10,'2026/11/04','110505001',-1000,'','Revertido','01','9001','RV','Local','USR'),
              ('202611','09','0000000010',11,'2026/11/30','110505001',10,'','Fin de mes','',NULL,'AC','Local','USR'),
              ('202612','09','0000000011',12,'2026/12/01','110505001',999,'','Fuera del período','01','9001','AC','Local','USR');
            """;
        await command.ExecuteNonQueryAsync();
        var sql=(string)typeof(CashReport).GetField("QuerySql",BindingFlags.Static|BindingFlags.NonPublic)!.GetRawConstantValue()!;
        command.CommandText=sql.Replace("dbo.TRANSAC","#CashTRANSAC",StringComparison.Ordinal).Replace("dbo.MAECONT","#CashMAECONT",StringComparison.Ordinal)
            .Replace("dbo.FUENTES","#CashFUENTES",StringComparison.Ordinal).Replace("dbo.TERCEROS","#CashTERCEROS",StringComparison.Ordinal);
        command.Parameters.Add("@Desde",SqlDbType.Date).Value=new DateTime(2026,11,1);
        command.Parameters.Add("@Hasta",SqlDbType.Date).Value=new DateTime(2026,11,30);
        command.Parameters.Add("@Cuenta",SqlDbType.VarChar,16).Value="";
        command.Parameters.Add("@Centro",SqlDbType.VarChar,16).Value="";
        command.Parameters.Add("@Pagina",SqlDbType.Int).Value=1;
        command.Parameters.Add("@Tamano",SqlDbType.Int).Value=2;
        command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=true;
        command.Parameters.Add("@Limite",SqlDbType.Int).Value=50000;
        foreach(var (account,center,opening,income,expense,closing,count) in new[]{
            ("","",1300m,285m,150m,1435m,6L),("110505001","",900m,235m,50m,1085m,4L),
            ("","01",1300m,200m,150m,1350m,3L),("","__SIN_CENTRO__",0m,60m,0m,60m,2L)})
        {
            command.Parameters["@Cuenta"].Value=account;command.Parameters["@Centro"].Value=center;
            await using var reader=await command.ExecuteReaderAsync();await reader.ReadAsync();
            if((reader.GetDecimal(0),reader.GetDecimal(1),reader.GetDecimal(2),reader.GetDecimal(3),reader.GetInt64(4))!=(opening,income,expense,closing,count))
                throw new Exception("Caja: saldos, centro, fechas o exclusión de bancos/revertidos incorrectos.");
            await reader.NextResultAsync();var sum=0m;while(await reader.ReadAsync())sum+=reader.GetDecimal(5);
            if(sum!=closing)throw new Exception("Caja: el detalle por cuenta no concilia con el total.");
            await reader.NextResultAsync();var rows=0;while(await reader.ReadAsync())rows++;
            if(rows!=count)throw new Exception("Caja: exportación incompleta o movimientos duplicados.");
        }
        command.Parameters["@Cuenta"].Value="";command.Parameters["@Centro"].Value="";command.Parameters["@Exportar"].Value=false;command.Parameters["@Pagina"].Value=2;
        await using(var reader=await command.ExecuteReaderAsync())
        {
            await reader.ReadAsync();if(reader.GetInt32(5)!=2||reader.GetInt32(6)!=3)throw new Exception("Caja: paginación incorrecta.");
            await reader.NextResultAsync();while(await reader.ReadAsync()){}await reader.NextResultAsync();
            await reader.ReadAsync();if(reader.GetString(3)!="0000000006"||reader.GetDecimal(15)!=1050m)throw new Exception("Caja: el saldo acumulado se reinició al cambiar de página.");
        }
        Console.WriteLine("Caja Zeus: saldos históricos, filtros, exportación y saldo paginado correctos.");
    }
}
