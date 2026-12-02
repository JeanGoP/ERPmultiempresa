using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Accounting;

internal static class WeeklyZeusChecks
{
    public static async Task RunAsync(SqlConnection connection)
    {
        await using var setup=connection.CreateCommand();setup.CommandText="""
            CREATE TABLE #WZAccounts(CODICTA char(16) PRIMARY KEY,DESCCTA varchar(40),TIPOCTA char(1),INDCPICTA int,IDBANCO char(3));
            CREATE TABLE #WZSources(IDFUENTE char(2) PRIMARY KEY,IDTIPDOC char(3));
            CREATE TABLE #WZSuppliers(IDPROVE char(10) PRIMARY KEY,IDTERCERO varchar(25),RAZONCIAL varchar(250));
            CREATE TABLE #WZThirds(IDTERCERO varchar(25) PRIMARY KEY,NOMBRETER varchar(250));
            CREATE TABLE #WZCenters(IDCENCO char(16) PRIMARY KEY,DESCENCO varchar(40));
            CREATE TABLE #WZTransactions(ANOTRA varchar(7),IDFUENTE char(2),NUMDOCTRA char(10),FECHATRA char(10),CODICTA char(16),
              INDCPITRA char(1),NITTRA varchar(25),CLIPRV char(10),TIPOFAC char(3),NUMEFAC varchar(15),VENCEFAC char(10),REFEFAC varchar(25),
              BU varchar(25),IDCENCO char(16),VALORTRA money,STATUSTRA char(2));
            INSERT #WZAccounts VALUES('110505001','Caja','D',6,''),('111005001','Banco','D',1,'07'),('112005001','Ahorros','D',1,'01'),
              ('124505001','Inversion excluida','D',1,'07'),('111005','Grupo no bancario','G',1,'07'),('112515001','Fondo sin banco','D',1,''),
              ('130505001','Clientes','D',2,''),('135515001','Retenciones','D',1,''),('281505001','Anticipo','D',5,''),
              ('220505001','Proveedores','D',3,''),('233505001','Servicios por pagar','D',3,'');
            INSERT #WZSources VALUES('FC','006'),('NC','004'),('EG','003'),('RC','001'),('09','002');
            INSERT #WZSuppliers VALUES('P1','9001','Proveedor A'),('P2','9002','Proveedor B'),('P3','9003','Proveedor futuro');
            INSERT #WZThirds VALUES('9001','Proveedor A'),('9002','Proveedor B'),('9003','Proveedor futuro');
            INSERT #WZCenters VALUES('CC1','Origen unico'),('CC2','Origen dos'),('CC3','Centro contradictorio'),('CC0','Apunte cero');
            INSERT #WZTransactions VALUES
              ('202602','09','OPEN-C','2026/02/28','110505001','6','','','','','','','Local','',100,'AC'),
              ('202602','09','OPEN-B','2026/02/28','111005001','1','','','','','','','Local','',1000,'AC'),
              ('202602','09','OPEN-A','2026/02/28','112005001','1','','','','','','','Local','',500,'AC'),
              ('202602','09','OPEN-I','2026/02/28','124505001','1','','','','','','','Local','',9999,'AC'),
              ('202602','09','OPEN-G','2026/02/28','111005','1','','','','','','','Local','',8888,'AC'),
              ('202602','09','OPEN-F','2026/02/28','112515001','1','','','','','','','Local','',7777,'AC'),
              ('202603','EG','MOVE-C','2026/03/10','110505001','6','','','','','','','Local','',-30,'AC'),
              ('202603','EG','MOVE-B','2026/03/10','111005001','1','','','','','','','Local','',30,'AC'),
              ('202603','EG','BANK-PAY','2026/03/11','111005001','1','','','','','','','Local','',-200,'AC'),
              ('202603','RC','BANK-IN','2026/03/12','111005001','1','','','','','','','Local','',75,'XA'),
              ('202603','RC','LAST-DAY','2026/03/15','110505001','6','','','','','','','Local','',10,'AC'),
              ('202603','EG','FUTURE-B','2026/03/16','111005001','1','','','','','','','Local','',-999,'AC'),
              ('202603','09','BAD-DATE','not-date','110505001','6','','','','','','','Local','',1000000,'AC'),
              ('202603','FC','P1-F1','2026/03/01','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',-1000,'AC'),
              ('202603','EG','P1-PAY','2026/03/10','220505001','3','','P1','FA','F1','2026/03/10','','Local','',100,'AC'),
              ('202603','EG','P1-PAY','2026/03/10','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',200,'AC'),
              ('202603','NC','P1-NOTE','2026/03/11','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',200,'AC'),
              ('202603','09','P1-BANK','2026/03/11','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',70,'AC'),
              ('202603','09','P1-BANK','2026/03/11','111005001','1','','','','','','','Local','',-70,'AC'),
              ('202603','09','P1-RETURN','2026/03/14','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',-15,'AC'),
              ('202603','09','P1-RETURN','2026/03/14','111005001','1','','','','','','','Local','',15,'AC'),
              ('202603','EG','P1-AFTER','2026/03/20','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',700,'AC'),
              ('202603','FC','P1-F2','2026/03/09','220505001','3','9001','P1','FA','F2','2026/03/25','','Local','',-500,'AC'),
              ('202603','EG','P1-PAY2','2026/03/12','220505001','3','9001','P1','FA','F2','2026/03/25','','Local','',50,'AC'),
              ('202603','EG','P1-REPAIR','2026/03/13','220505001','3','9001','P1','FA','F2','2026/03/25','','Local','',-10,'AC'),
              ('202602','FC','P1-F3','2026/02/28','220505001','3','9001','P1','FA','F3','2026/03/25','','Local','',-100,'AC'),
              ('202603','FC','P1-NODUE','2026/03/01','220505001','3','9001','P1','FA','F4','invalid','','Local','',-75,'AC'),
              ('202603','09','P1-NODOC','2026/03/01','220505001','3','9001','P1','FA','','','','Local','',-25,'AC'),
              ('202603','EG','P1-CREDIT','2026/03/10','220505001','3','9001','P1','FA','CREDIT','2026/03/25','','Local','',40,'AC'),
              ('202602','FC','P2-F1','2026/02/28','233505001','3','9002','P2','FA','S1','2026/03/01','','Local','',-200,'AC'),
              ('202603','EG','P2-PAY','2026/03/12','233505001','3','9002','P2','FA','S1','2026/03/01','','Local','',50,'AC'),
              ('202603','FC','P3-F1','2026/03/21','220505001','3','9003','P3','FA','FUTURE','2026/04/01','','Local','',-999,'AC'),
              ('202603','EG','UNKNOWN','2026/03/11','220505001','3','','','FA','U1','2026/03/25','','Local','',20,'AC'),
              ('202603','EG','REVERTED','2026/03/10','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',900,'RV'),
              ('202603','EG','REVERTED','2026/03/10','220505001','3','9001','P1','FA','F1','2026/03/10','','Local','',-900,'RV'),
              ('202603','FC','C1-F1','2026/03/01','130505001','2','C1','C1','FA','C1-F1','2026/03/25','','Local','CC1',1000,'AC'),
              ('202603','RC','C1-PAY','2026/03/10','130505001','2','C1','C1','FA','C1-F1','2026/03/25','','Local','',-100,'AC'),
              ('202603','RC','C1-PAY2','2026/03/12','130505001','2','C1','C1','FA','C1-F1','2026/03/25','','Local','CC1',-50,'AC'),
              ('202603','RC','C1-RETURN','2026/03/14','130505001','2','C1','C1','FA','C1-F1','2026/03/25','','Local','CC1',10,'AC'),
              ('202603','NC','C1-NOTE','2026/03/11','130505001','2','C1','C1','FA','C1-F1','2026/03/25','','Local','CC1',-20,'AC'),
              ('202603','09','C1-ZERO','2026/03/11','130505001','2','C1','C1','FA','C1-F1','2026/03/25','','Local','CC0',0,'AC'),
              ('202603','FC','C2-F1','2026/03/01','130505001','2','C2','C2','FA','C2-F1','2026/03/25','','Local','CC2',500,'AC'),
              ('202603','RC','C2-PAY','2026/03/11','130505001','2','C2','C2','FA','C2-F1','2026/03/25','','Local','CC3',-200,'AC'),
              ('202603','FC','C3-F1','2026/03/11','130505001','2','C3','C3','FA','C3-F1','2026/03/25','','Local','',400,'AC'),
              ('202603','RC','C3-PAY','2026/03/13','130505001','2','C3','C3','FA','C3-F1','2026/03/25','','Local','',-10,'AC'),
              ('202603','RC','C3-NODOC','2026/03/13','130505001','2','C3','C3','FA','','','','Local','CC1',-5,'AC'),
              ('202603','RC','RETENTION','2026/03/12','135515001','1','C1','','','','','','Local','CC1',777,'AC'),
              ('202603','RC','ADVANCE','2026/03/12','281505001','5','C1','','','','','','Local','CC1',-123,'AC');
            """;
        await setup.ExecuteNonQueryAsync();
        var sql=((string)typeof(WeeklyZeusReport).GetProperty("QuerySql",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!)
            .Replace("dbo.MAECONT","#WZAccounts",StringComparison.Ordinal).Replace("dbo.TRANSAC","#WZTransactions",StringComparison.Ordinal)
            .Replace("dbo.FUENTES","#WZSources",StringComparison.Ordinal).Replace("dbo.PROVEEDORES","#WZSuppliers",StringComparison.Ordinal)
            .Replace("dbo.TERCEROS","#WZThirds",StringComparison.Ordinal).Replace("dbo.MAECCO","#WZCenters",StringComparison.Ordinal);
        using var command=connection.CreateCommand();command.CommandText=sql;
        command.Parameters.Add("@Desde",SqlDbType.Date).Value=new DateTime(2026,3,9);command.Parameters.Add("@Hasta",SqlDbType.Date).Value=new DateTime(2026,3,15);
        command.Parameters.AddWithValue("@Limite",WeeklyZeusReport.MaxRowsPerSection);
        using var adapter=new SqlDataAdapter(command);using var data=new DataSet();adapter.Fill(data);
        if(data.Tables.Count!=7)throw new Exception("El proveedor semanal no devuelve sus siete secciones.");
        var payments=data.Tables[1].Rows.Cast<DataRow>().ToArray();
        if(payments.Sum(r=>(decimal)r[6])!=505m||payments.Any(r=>((DateTime)r[0]).Date>new DateTime(2026,3,15))
            || (decimal)payments.Single(r=>(string)r[1]=="P1"&&((DateTime)r[0]).Day==11)[6]!=70m
            || (decimal)payments.Single(r=>(string)r[1]=="P1"&&((DateTime)r[0]).Day==14)[6]!=-15m)
            throw new Exception("Los pagos semanales no separan correctamente las notas sin tesorería, los pagos con banco, las devoluciones y los movimientos futuros.");
        var firstPayment=payments.Single(r=>(string)r[1]=="P1"&&((DateTime)r[0]).Day==10);
        if((decimal)firstPayment[4]!=340m||(long)firstPayment[7]!=2)
            throw new Exception("El pago por proveedor no consolida sus aplicaciones/documentos del mismo día.");
        var debts=data.Tables[2].Rows.Cast<DataRow>().ToArray();var p1=debts.Single(r=>(string)r[0]=="P1");var p2=debts.Single(r=>(string)r[0]=="P2");
        if((decimal)p1[3]!=1105m||(decimal)p1[4]!=445m||((DateTime)p1[5]).Date!=new DateTime(2026,3,25)
            ||(decimal)p1[6]!=560m||(long)p1[7]!=4||(decimal)p1[8]!=25m||(decimal)p1[9]!=100m)
            throw new Exception("La deuda histórica usa saldo actual/futuro, compensa otras facturas o inventa vencimientos.");
        if((decimal)p2[3]!=150m||(decimal)p2[4]!=150m||!p2.IsNull(5)||!p2.IsNull(6)||debts.Any(r=>(string)r[0]=="P3"))
            throw new Exception("Proveedor vencido sin fecha futura o factura posterior al corte se informó incorrectamente.");
        var liquidity=data.Tables[3].Rows.Cast<DataRow>().ToArray();
        if(liquidity.Length!=3||liquidity.Single(r=>(string)r[0]=="CAJA")[4] is not decimal cash||cash!=80m
            ||liquidity.Where(r=>(string)r[0]=="BANCO").Sum(r=>(decimal)r[3])!=1500m
            ||liquidity.Where(r=>(string)r[0]=="BANCO").Sum(r=>(decimal)r[4])!=1350m)
            throw new Exception("La liquidez mezcla caja, inversiones, grupos o movimientos futuros.");
        var daily=data.Tables[4].Rows.Cast<DataRow>().ToArray();
        foreach(var account in liquidity)
            if((decimal)account[3]+daily.Where(r=>(string)r[1]==(string)account[0]&&(string)r[2]==(string)account[1]).Sum(r=>(decimal)r[3])!=(decimal)account[4])
                throw new Exception("La serie diaria no reconstruye el saldo semanal desde su apertura.");
        var collections=data.Tables[5].Rows.Cast<DataRow>().ToArray();
        if(collections.Sum(r=>(decimal)r[7])!=355m||collections.Where(r=>(bool)r[4]).Sum(r=>(decimal)r[7])!=140m
            ||collections.Where(r=>!(bool)r[4]).Sum(r=>(decimal)r[7])!=215m)
            throw new Exception("El recaudo incluyó mora/retenciones/anticipos o atribuyó centros contradictorios.");
        var portfolios=data.Tables[6].Rows.Cast<DataRow>().ToArray();var cc1=portfolios.Single(r=>(string)r[1]=="CC1");var unknown=portfolios.Single(r=>(string)r[1]=="");
        if((decimal)cc1[4]!=1000m||(decimal)cc1[5]!=840m||!(bool)cc1[3]||(decimal)unknown[4]!=500m||(decimal)unknown[5]!=690m||(bool)unknown[3])
            throw new Exception("La cartera inicial pierde origen, imputa cobros sin centro o netea obligaciones deudoras/acreedora ajenas.");
        var quality=data.Tables[0].Rows[0];
        if((long)quality[0]!=1||(long)quality[1]!=1||(decimal)quality[2]!=25m||(long)quality[3]!=2
            ||(long)quality[4]!=3||(decimal)quality[5]!=500m||(long)quality[6]!=1)
            throw new Exception("La calidad no declara información sin fecha, proveedor, documento o centro atribuible.");
        Console.WriteLine("Zeus semanal: aplicaciones oficiales, deuda histórica/vencimientos, caja/bancos, serie diaria, cartera de origen y centros no atribuibles correctos.");
    }
}
