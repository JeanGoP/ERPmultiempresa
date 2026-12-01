using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Accounting;

internal static class BankReportChecks
{
    public static async Task RunAsync(SqlConnection connection)
    {
        BankReport.Validate(new(2026,9,1),new(2026,9,30),"07","111005001","",1);
        foreach(var account in new[]{"110505001","124505001","1110%"})
        {
            try{BankReport.Validate(new(2026,9,1),new(2026,9,30),"",account,"",1);throw new Exception("Cuenta no bancaria aceptada.");}catch(ArgumentException){}
        }
        await using var command=connection.CreateCommand();
        command.CommandText="""
            CREATE TABLE #BankMAECONT(CODICTA char(16),DESCCTA varchar(40),TIPOCTA char(1),IDBANCO char(3),CTACORRIENTE varchar(25),HABILITARCTA bit);
            CREATE TABLE #BankBANCOS(IDBANCO char(3) PRIMARY KEY,NOMBANCO varchar(40));
            CREATE TABLE #BankTRANSAC(ANOTRA varchar(7),IDFUENTE char(2),NUMDOCTRA char(10),CONSECUTRA int,FECHATRA char(10),CODICTA char(16),VALORTRA money,
              NITTRA varchar(25),IDCENCO char(16),DESCRITRA varchar(40),REFEFAC varchar(25),Voucher varchar(25),CONCILTRA char(6),BU varchar(25),IDUSUARIO varchar(15),STATUSTRA char(2),
              IDBANCO char(3) NULL,VALORMONEDA money DEFAULT 0,PRIMARY KEY(ANOTRA,IDFUENTE,NUMDOCTRA,CONSECUTRA));
            CREATE TABLE #BankFUENTES(IDFUENTE char(2) PRIMARY KEY,DESFUENTE varchar(40));
            CREATE TABLE #BankTERCEROS(IDTERCERO varchar(25) PRIMARY KEY,NOMBRETER varchar(250));
            CREATE TABLE #BankMAECCO(IDCENCO char(16) PRIMARY KEY,DESCENCO varchar(40));
            CREATE TABLE #BankDOCUMENT(ANODCTO varchar(7),FNTEDCTO char(2),NUMEDCTO char(10),CHEDCTO varchar(25),PRIMARY KEY(FNTEDCTO,NUMEDCTO));
            INSERT #BankBANCOS VALUES('07','BANCO A'),('01','BANCO B');
            INSERT #BankMAECONT VALUES('111005001','Corriente histórica','D','07','00123456789',0),('112005001','Ahorros','D','01','00987654321',1),
              ('111010001','Moneda extranjera','D','07','000123',1),('111505001','Otra bancaria configurada','D','01','001111',1),('111005009','Banco sin maestro','D',NULL,'001000',0),
              ('112005099','Cuenta con apunte cero','D','07','000099',1),('110505001','Caja','D','07','001234',1),('124505001','Inversión','D','07','005555',1),
              ('112515001','Fondo sin banco','D','','',1),('111005','Grupo','G','07','',1);
            INSERT #BankFUENTES VALUES('09','Notas'),('TR','Traslado');INSERT #BankTERCEROS VALUES('9001','Tercero prueba');INSERT #BankMAECCO VALUES('0101','PRINCIPAL'),('0102','OTRO');
            INSERT #BankDOCUMENT VALUES('202609','09','0000000001','TRX001'),('202609','TR','0000000002','REF-TR'),('202609','09','0000000003','CHE-001');
            INSERT #BankTRANSAC(ANOTRA,IDFUENTE,NUMDOCTRA,CONSECUTRA,FECHATRA,CODICTA,VALORTRA,NITTRA,IDCENCO,DESCRITRA,REFEFAC,Voucher,CONCILTRA,BU,IDUSUARIO,STATUSTRA) VALUES
              ('202501','09','0000010001',1,'2025/01/01','111005001',1000,'9001','0101','Histórico','',NULL,'','Local','USR','AC'),
              ('202501','09','0000010002',2,'2025/01/01','112005001',500,'9001','0101','Histórico','',NULL,'','Local','USR','AC'),
              ('202501','09','0000010003',3,'2025/01/01','111010001',100,'9001','0102','Histórico','',NULL,'','Local','USR','AC'),
              ('202501','09','0000010004',4,'2025/01/01','111505001',40,'9001','0101','Histórico','',NULL,'','Local','USR','AC'),
              ('202501','09','0000010005',5,'2025/01/01','111005009',20,'9001',NULL,'Sin banco','',NULL,'','Local','USR','AC'),
              ('202609','09','0000000001',6,'2026/09/01','111005001',200,'9001','0101','Ingreso','REF1','V001','Null','Local','USR','AC'),
              ('202609','TR','0000000002',7,'2026/09/02','111005001',-300,'9001','0101','Traslado origen','',NULL,NULL,'Local','USR','AC'),
              ('202609','TR','0000000002',8,'2026/09/02','112005001',300,'9001','0101','Traslado destino','',NULL,NULL,'Local','USR','AC'),
              ('202609','09','0000000003',9,'2026/09/03','111005001',-50,NULL,NULL,'Pago sin tercero','','CHE-001','NULL','Local','USR','AC'),
              ('202609','09','0000000004',10,'2026/09/04','111010001',20,'9001','0102','Valor local','',NULL,'','Local','USR','XA'),
              ('202609','09','0000000005',11,'2026/09/05','111505001',10,'9001','0101','Configurado','',NULL,'202609','Local','USR','AC'),
              ('202609','09','0000000006',12,'2026/09/06','112005099',0,'9001',NULL,'Apunte cero','',NULL,'','Local','USR','AC'),
              ('202609','09','0000000007',13,'2026/09/07','110505001',999,'9001','0101','Caja excluida','',NULL,'','Local','USR','AC'),
              ('202609','09','0000000008',14,'2026/09/08','124505001',999,'9001','0101','Inversión excluida','',NULL,'','Local','USR','AC'),
              ('202609','09','0000000009',15,'2026/09/09','112515001',999,'9001','0101','Fondo excluido','',NULL,'','Local','USR','AC'),
              ('202609','09','0000000010',16,'2026/09/10','111005001',-999,'9001','0101','Reemplazado','',NULL,'','Local','USR','RV'),
              ('202609','09','0000000011',17,'2026/09/11','111005',999,'9001','0101','Grupo excluido','',NULL,'','Local','USR','AC'),
              ('202610','09','0000000012',18,'2026/10/01','111005001',999,'9001','0101','Fuera de período','',NULL,'','Local','USR','AC');
            UPDATE #BankTRANSAC SET IDBANCO='01' WHERE CONSECUTRA=6;
            UPDATE #BankTRANSAC SET VALORMONEDA=10000 WHERE CONSECUTRA=10;
            """;
        await command.ExecuteNonQueryAsync();
        var sql=(string)typeof(BankReport).GetProperty("QuerySql",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
        command.CommandText=sql.Replace("dbo.TRANSAC","#BankTRANSAC",StringComparison.Ordinal).Replace("dbo.MAECONT","#BankMAECONT",StringComparison.Ordinal)
            .Replace("dbo.BANCOS","#BankBANCOS",StringComparison.Ordinal).Replace("dbo.FUENTES","#BankFUENTES",StringComparison.Ordinal).Replace("dbo.TERCEROS","#BankTERCEROS",StringComparison.Ordinal)
            .Replace("dbo.MAECCO","#BankMAECCO",StringComparison.Ordinal).Replace("dbo.DOCUMENT","#BankDOCUMENT",StringComparison.Ordinal);
        command.Parameters.AddWithValue("@Desde",new DateTime(2026,9,1));command.Parameters.AddWithValue("@Hasta",new DateTime(2026,9,30));
        command.Parameters.AddWithValue("@Banco","");command.Parameters.AddWithValue("@Cuenta","");command.Parameters.AddWithValue("@Centro","");
        command.Parameters.AddWithValue("@Pagina",1);command.Parameters.AddWithValue("@Tamano",2);command.Parameters.AddWithValue("@Exportar",true);command.Parameters.AddWithValue("@Limite",50000);
        async Task Check(decimal opening,decimal income,decimal expense,decimal closing,long rows)
        {
            await using var reader=await command.ExecuteReaderAsync();await reader.ReadAsync();
            if((reader.GetDecimal(0),reader.GetDecimal(1),reader.GetDecimal(2),reader.GetDecimal(3),reader.GetInt64(4))!=(opening,income,expense,closing,rows))throw new Exception("Bancos: saldos o filtros incorrectos.");
            await reader.NextResultAsync();var total=0m;while(await reader.ReadAsync())total+=reader.GetDecimal(8);if(total!=closing)throw new Exception("Bancos: cuentas no concilian con saldo total.");
            await reader.NextResultAsync();var count=0;while(await reader.ReadAsync())
            {
                count++;if(reader.GetInt32(5)==6&&(reader.GetString(8)!="07"||reader.GetString(17)!="V001 / TRX001"||reader.GetString(18)!=""))throw new Exception("Bancos: banco de la cuenta, soporte o conciliación incorrectos.");
                if(reader.GetInt32(5)==9&&(reader.GetString(11)!=""||reader.GetString(17)!="CHE-001"))throw new Exception("Bancos: tercero vacío o soporte duplicado.");
            }
            if(count!=rows)throw new Exception("Bancos: exportación incompleta o JOIN duplicado.");
        }
        await Check(1660,530,350,1840,7);
        command.Parameters["@Banco"].Value="07";await Check(1100,220,350,970,5);
        command.Parameters["@Banco"].Value="01";await Check(540,310,0,850,2);
        command.Parameters["@Banco"].Value="";command.Parameters["@Cuenta"].Value="111005001";await Check(1000,200,350,850,3);
        command.Parameters["@Cuenta"].Value="";command.Parameters["@Centro"].Value="0101";await Check(1540,510,300,1750,4);
        command.Parameters["@Centro"].Value="__SIN_CENTRO__";await Check(20,0,50,-30,2);
        command.Parameters["@Centro"].Value="";command.Parameters["@Exportar"].Value=false;command.Parameters["@Pagina"].Value=2;
        await using(var reader=await command.ExecuteReaderAsync())
        {
            await reader.ReadAsync();await reader.NextResultAsync();while(await reader.ReadAsync()){}await reader.NextResultAsync();
            await reader.ReadAsync();if(reader.GetInt32(5)!=8||reader.GetDecimal(23)!=800)throw new Exception("Bancos: saldo reiniciado o línea duplicada en paginación.");
        }
        command.Parameters["@Pagina"].Value=999;await using(var reader=await command.ExecuteReaderAsync()){await reader.ReadAsync();if(reader.GetInt32(5)!=4||reader.GetInt32(6)!=4)throw new Exception("Bancos: página final incorrecta.");}
        command.Parameters["@Exportar"].Value=true;command.Parameters["@Limite"].Value=1;
        await using(var reader=await command.ExecuteReaderAsync()){await reader.ReadAsync();await reader.NextResultAsync();while(await reader.ReadAsync()){}await reader.NextResultAsync();if(await reader.ReadAsync())throw new Exception("Bancos: exportación parcial sobre el límite.");}
        Console.WriteLine("Bancos Zeus: clasificación, historia, traslados, moneda local, soportes, saldos por página y exportación correctos.");
    }
}
