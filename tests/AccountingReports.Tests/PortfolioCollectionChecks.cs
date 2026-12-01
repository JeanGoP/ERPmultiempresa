using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Accounting;

internal static class PortfolioCollectionChecks
{
    public static async Task RunAsync(SqlConnection connection)
    {
        PortfolioCollectionReport.Validate(new(2026,3,1),new(2026,3,31),"13","","","","","",1);
        foreach(var (account,movement,page) in new[]{("1105","",1),("13%","",1),("13","INVALIDO",1),("13","",0)})
        {
            try{PortfolioCollectionReport.Validate(new(2026,3,1),new(2026,3,31),account,"","","",movement,"",page);throw new Exception("Filtro inválido aceptado.");}catch(ArgumentException){}
        }
        await using var command=connection.CreateCommand();
        command.CommandText="""
            CREATE TABLE #ColTRANSAC(ANOTRA varchar(7),IDFUENTE char(2),NUMDOCTRA char(10),CONSECUTRA int,FECHATRA char(10),CODICTA char(16),
              VALORTRA money,REFEFAC varchar(25),DESCRITRA varchar(40),IDCENCO char(16),NITTRA varchar(25),STATUSTRA char(2),BU varchar(25),IDUSUARIO varchar(15),CLIPRV char(10),INDCPITRA char(1),TIPOFAC char(3),NUMEFAC varchar(15),VENCEFAC char(10));
            CREATE TABLE #ColMAECONT(CODICTA char(16),DESCCTA varchar(40),INDCPICTA int);
            CREATE TABLE #ColFUENTES(IDFUENTE char(2),DESFUENTE varchar(40),IDTIPDOC char(3),Deshabilitado bit);
            CREATE TABLE #ColTERCEROS(IDTERCERO varchar(25),NOMBRETER nvarchar(250));
            CREATE TABLE #ColCLIENTES(IDCLIENTE char(10),IDTERCERO varchar(25),RAZONCIAL nvarchar(250),CODICTA char(16));
            CREATE TABLE #ColMAECCO(IDCENCO char(16),DESCENCO varchar(40));
            INSERT #ColMAECONT VALUES('130505','Cartera',2),('130510','Cartera anterior',2),('135515','Retenciones',1),('110505','Caja',1),('281505','Anticipo',2);
            INSERT #ColFUENTES VALUES('36','Recibo caja','001',0),('RB','Banco histórico','001',1),('39','Recibo otra sede','001',0),('09','Nota contable','002',0),('NC','Nota crédito','004',0),('FV','Factura','006',0);
            INSERT #ColTERCEROS VALUES('9001',N'FÁBRICA UNO'),('90012',N'CLIENTE CON NIT PARECIDO'),('9002',N'CLIENTE DOS');
            INSERT #ColCLIENTES VALUES('C1','9001','Cliente uno','130505'),('C2','9002','Cliente dos','130505');
            INSERT #ColMAECCO VALUES('0101','PRINCIPAL'),('0102','OTRA SEDE');
            INSERT #ColTRANSAC VALUES
              ('202603','36','0000000001',1,'2026/03/01','130505',-100,'','Primera cuota','0101','9001','AC','Local','USR','C1','2','FA','F-1','2026/03/05'),
              ('202603','36','0000000001',2,'2026/03/01','130505',-200,'','Segunda cuota','0101','9001','AC','Local','USR','C1','2','FA','F-2','2026/04/05'),
              ('202603','36','0000000001',3,'2026/03/01','110505',300,'','Caja','0101','9001','AC','Local','USR','C1','1','','',''),
              ('202603','36','0000000001',4,'2026/03/01','135515',-999,'','Retención excluida','0101','9001','AC','Local','USR','C1','1','FA','F-1','2026/03/05'),
              ('202603','RB','0000000002',5,'2026/03/02','130505',40,'','Reversión','0101','9001','AC','Local','USR','C1','2','FA','F-1','2026/03/05'),
              ('202603','39','0000000003',6,'2026/03/03','130510',-50,'','Cuenta histórica','0102','9001','AC','Local','USR','C1','2','FA','F-3','2026/03/05'),
              ('202603','36','0000000004',7,'2026/03/04','130505',-60,'','Cliente en aplicación','0101','90012','AC','Local','USR','C1','2','FA','F-4','2026/03/05'),
              ('202603','36','0000000005',8,'2026/03/05','130505',-30,'','NIT desde cliente',NULL,NULL,'AC','Local','USR','C2','2','FA','F-5','2026/03/05'),
              ('202603','36','0000000006',9,'2026/03/06','130505',-20,'','Descuento sin caja','0101','9001','AC','Local','USR','C1','2','FA','F-6','2026/03/05'),
              ('202603','36','0000000007',10,'2026/03/31','130505',-25,'','Vigente XA','0101','9001','XA','Local','USR','C1','2','FA','F-7','2026/03/05'),
              ('202603','09','0000000008',11,'2026/03/07','130505',-999,'','Nota no recaudo','0101','9001','AC','Local','USR','C1','2','FA','F-8','2026/03/05'),
              ('202603','NC','0000000009',12,'2026/03/07','130505',-999,'','Refinanciación','0101','9001','AC','Local','USR','C1','2','FA','F-8','2026/03/05'),
              ('202603','FV','0000000010',13,'2026/03/07','130505',777,'','Venta','0101','9001','AC','Local','USR','C1','2','FA','F-8','2026/03/05'),
              ('202603','36','0000000011',14,'2026/03/07','281505',-999,'','Anticipo excluido','0101','9001','AC','Local','USR','C1','2','','',''),
              ('202603','36','0000000012',15,'2026/03/07','130505',-999,'','Versión reemplazada','0101','9001','RV','Local','USR','C1','2','FA','F-8','2026/03/05'),
              ('202603','36','0000000013',16,'2026/03/07','130505',-999,'','Indicador incompatible','0101','9001','AC','Local','USR','C1','1','FA','F-8','2026/03/05'),
              ('202603','36','0000000014',17,'2026/03/07','130505',0,'','Sin importe','0101','9001','AC','Local','USR','C1','2','FA','F-8','2026/03/05'),
              ('202602','36','0000000001',18,'2026/02/28','130505',-10,'','Otro período mismo número','0101','9001','AC','Local','USR','C1','2','FA','F-9','2026/03/05'),
              ('202604','36','0000000015',19,'2026/04/01','130505',-999,'','Fuera del corte','0101','9001','AC','Local','USR','C1','2','FA','F-8','2026/03/05');
            """;
        await command.ExecuteNonQueryAsync();
        var sql=(string)typeof(PortfolioCollectionReport).GetField("QuerySql",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!;
        command.CommandText=sql.Replace("dbo.TRANSAC","#ColTRANSAC",StringComparison.Ordinal).Replace("dbo.MAECONT","#ColMAECONT",StringComparison.Ordinal)
            .Replace("dbo.FUENTES","#ColFUENTES",StringComparison.Ordinal).Replace("dbo.TERCEROS","#ColTERCEROS",StringComparison.Ordinal)
            .Replace("dbo.CLIENTES","#ColCLIENTES",StringComparison.Ordinal).Replace("dbo.MAECCO","#ColMAECCO",StringComparison.Ordinal);
        command.Parameters.AddWithValue("@Desde",new DateTime(2026,3,1));command.Parameters.AddWithValue("@Hasta",new DateTime(2026,3,31));
        command.Parameters.AddWithValue("@Cuenta","");command.Parameters.AddWithValue("@Tercero","");command.Parameters.AddWithValue("@TerceroPatron","%%");
        command.Parameters.AddWithValue("@TerceroExacto",true);command.Parameters.AddWithValue("@Centro","");command.Parameters.AddWithValue("@Fuente","");
        command.Parameters.AddWithValue("@Movimiento","");command.Parameters.AddWithValue("@Busqueda","%%");command.Parameters.AddWithValue("@Pagina",1);
        command.Parameters.AddWithValue("@Tamano",2);command.Parameters.AddWithValue("@Exportar",true);command.Parameters.AddWithValue("@Limite",50000);
        async Task Check(decimal abonos,decimal debitos,long lines,long documents,long? clients=null)
        {
            await using var reader=await command.ExecuteReaderAsync();await reader.ReadAsync();
            if((reader.GetDecimal(0),reader.GetDecimal(1),reader.GetDecimal(2),reader.GetInt64(3),reader.GetInt64(4))!=(abonos,debitos,abonos-debitos,lines,documents))
                throw new Exception("Recaudo: agregados no conciliados, duplicación, clasificación o filtros incorrectos.");
            if(clients is not null&&reader.GetInt64(5)!=clients)throw new Exception("Recaudo: clientes atribuidos a la cabecera y no a la aplicación.");
            await reader.NextResultAsync();var sourceTotal=0m;while(await reader.ReadAsync())sourceTotal+=reader.GetDecimal(6);
            if(sourceTotal!=abonos-debitos)throw new Exception("Recaudo: fuentes no concilian con total.");
            await reader.NextResultAsync();var count=0;var total=0m;while(await reader.ReadAsync()){count++;total+=reader.GetDecimal(22);}
            if(count!=lines||total!=abonos-debitos)throw new Exception("Recaudo: exportación incompleta.");
        }
        await Check(485,40,8,7,3);
        command.Parameters["@Tercero"].Value="9001";await Check(395,40,6,5,1);
        command.Parameters["@Tercero"].Value="";command.Parameters["@Cuenta"].Value="130510";await Check(50,0,1,1);
        command.Parameters["@Cuenta"].Value="";command.Parameters["@Centro"].Value="0101";await Check(405,40,6,5);
        command.Parameters["@Centro"].Value="";command.Parameters["@Fuente"].Value="RB";await Check(0,40,1,1);
        command.Parameters["@Fuente"].Value="";command.Parameters["@Movimiento"].Value="ABONO";await Check(485,0,7,6);
        command.Parameters["@Movimiento"].Value="DEBITO";await Check(0,40,1,1);
        command.Parameters["@Movimiento"].Value="";command.Parameters["@Busqueda"].Value="%F-2%";await Check(200,0,1,1);
        command.Parameters["@Busqueda"].Value="%%";command.Parameters["@Desde"].Value=new DateTime(2026,2,1);await Check(495,40,9,8);
        command.Parameters["@Desde"].Value=new DateTime(2026,3,1);command.Parameters["@Exportar"].Value=false;command.Parameters["@Pagina"].Value=999;
        await using(var reader=await command.ExecuteReaderAsync())
        {
            await reader.ReadAsync();if(reader.GetInt32(6)!=4||reader.GetInt32(7)!=4||reader.GetInt64(3)!=8)throw new Exception("Recaudo: paginación no conserva totales.");
            await reader.NextResultAsync();while(await reader.ReadAsync()){}await reader.NextResultAsync();var rows=0;while(await reader.ReadAsync())rows++;
            if(rows!=2)throw new Exception("Recaudo: última página incorrecta.");
        }
        command.Parameters["@Exportar"].Value=true;command.Parameters["@Limite"].Value=1;
        await using(var reader=await command.ExecuteReaderAsync())
        {
            await reader.ReadAsync();await reader.NextResultAsync();while(await reader.ReadAsync()){}await reader.NextResultAsync();
            if(await reader.ReadAsync())throw new Exception("Recaudo: no debe entregar una exportación parcial sobre el límite.");
        }
        Console.WriteLine("Recaudo Zeus: fuentes, cartera, descuentos, débitos, clientes, cuotas, filtros, páginas y exportación sin duplicación correctos.");
    }
}
