using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Accounting;

internal static class AccountingLookupChecks
{
    public static async Task RunAsync(SqlConnection connection)
    {
        await using var command=connection.CreateCommand();
        command.CommandText="""
            CREATE TABLE #LookupMAECONT(CODICTA varchar(16),DESCCTA nvarchar(100),INDCPICTA int NOT NULL DEFAULT 1,TIPOCTA char(1) NOT NULL DEFAULT 'D',IDBANCO char(3) NULL,CTACORRIENTE varchar(25) NULL);
            CREATE TABLE #LookupTERCEROS(IDTERCERO varchar(25),NOMBRETER nvarchar(250));
            CREATE TABLE #LookupMAECCO(IDCENCO varchar(16),DESCENCO nvarchar(100),TIPOCENCO char(1));
            CREATE TABLE #LookupFUENTES(IDFUENTE char(2),DESFUENTE nvarchar(100),IDTIPDOC char(3));
            CREATE TABLE #LookupBANCOS(IDBANCO char(3),NOMBANCO nvarchar(40));
            INSERT #LookupMAECONT(CODICTA,DESCCTA) VALUES('110505001',N'CAJA PRINCIPAL'),('110505',N'CAJAS'),('130505',N'CLIENTES'),('135515',N'RETENCIONES'),
              ('A_1',N'CUENTA_ESPECIAL'),('AA1',N'CUENTA ALTERNA'),('P%1',N'100% DESCUENTO'),('P12',N'100X DESCUENTO');
            UPDATE #LookupMAECONT SET INDCPICTA=2 WHERE CODICTA='130505';
            INSERT #LookupBANCOS VALUES('07',N'BANCO COLOMBIA');
            INSERT #LookupMAECONT(CODICTA,DESCCTA,IDBANCO,CTACORRIENTE) VALUES('111005001',N'Corriente','07','000123'),('112005001',N'Ahorros','07','000456'),('124505001',N'Inversión','07','000789');
            INSERT #LookupFUENTES VALUES('36',N'RECIBO CAJA','001'),('09',N'RECIBO EN NOMBRE PERO NOTA','002');
            INSERT #LookupTERCEROS VALUES('001234',N'FÁBRICA MOTO S.A.'),('9001',N'MOTOS NÉCHI'),('9002',N'FÁBRICA DE ELECTRO');
            INSERT #LookupMAECCO VALUES('0101',N'MONTELÍBANO PRINCIPAL','D'),('01',N'MONTELÍBANO','G');
            INSERT #LookupMAECONT(CODICTA,DESCCTA) SELECT CONVERT(varchar(16),ROW_NUMBER() OVER(ORDER BY a.object_id)+20000),N'PRUEBA LÍMITE'
              FROM (SELECT TOP(20) object_id FROM sys.all_objects) a;
            """;
        await command.ExecuteNonQueryAsync();
        var sql=typeof(AccountingReports).GetMethod("LookupSql",BindingFlags.Static|BindingFlags.NonPublic)!;
        var escape=typeof(AccountingReports).GetMethod("EscapeLookupTerm",BindingFlags.Static|BindingFlags.NonPublic)!;
        foreach(var (kind,query,expected) in new[]{
            ("cuenta","110505001",new[]{"110505001"}),("cuenta","principal caja",new[]{"110505001"}),
            ("cuenta","A_",new[]{"A_1"}),("cuenta","100%",new[]{"P%1"}),
            ("tercero","fabrica moto",new[]{"001234"}),("tercero","0012",new[]{"001234"}),
            ("tercero","nechi",new[]{"9001"}),("centro","montelibano",new[]{"0101"}),
            ("cartera","13",new[]{"130505"}),("fuenteRecibo","recibo",new[]{"36"}),
            ("banco","colombia",new[]{"07"}),("cuentaBanco","000123",new[]{"111005001"}),("cuentaBanco","ahorros",new[]{"112005001"}),
            ("tercero","% OR 1=1",Array.Empty<string>())})
        {
            var terms=query.Split(' ');command.Parameters.Clear();
            command.CommandText=((string)sql.Invoke(null,[kind,terms.Length])!).Replace("dbo.MAECONT","#LookupMAECONT",StringComparison.Ordinal)
                .Replace("dbo.TERCEROS","#LookupTERCEROS",StringComparison.Ordinal).Replace("dbo.MAECCO","#LookupMAECCO",StringComparison.Ordinal).Replace("dbo.FUENTES","#LookupFUENTES",StringComparison.Ordinal).Replace("dbo.BANCOS","#LookupBANCOS",StringComparison.Ordinal);
            for(var i=0;i<terms.Length;i++)command.Parameters.Add($"@Term{i}",SqlDbType.NVarChar,210).Value="%"+escape.Invoke(null,[terms[i]])+"%";
            command.Parameters.Add("@Exact",SqlDbType.NVarChar,100).Value=query;
            command.Parameters.Add("@Prefix",SqlDbType.NVarChar,210).Value=escape.Invoke(null,[query])+"%";
            var found=new List<string>();await using(var reader=await command.ExecuteReaderAsync())while(await reader.ReadAsync())found.Add(reader.GetString(0));
            if(!found.SequenceEqual(expected))throw new Exception($"Autocompletado contable: coincidencias incorrectas en {kind} ({query}).");
        }
        command.Parameters.Clear();command.CommandText=((string)sql.Invoke(null,["cuenta",1])!).Replace("dbo.MAECONT","#LookupMAECONT",StringComparison.Ordinal);
        command.Parameters.AddWithValue("@Term0","%prueba%");command.Parameters.AddWithValue("@Exact","prueba");command.Parameters.AddWithValue("@Prefix","prueba%");
        var count=0;await using(var reader=await command.ExecuteReaderAsync())while(await reader.ReadAsync())count++;
        if(count!=12)throw new Exception("La búsqueda devolvió el catálogo completo en lugar de limitar las sugerencias.");
        command.CommandText="""
            INSERT #TERCEROS VALUES('90012','Tercero con NIT parecido');
            INSERT #TRANSAC VALUES('21','0000000004','2026-06-03','110505',10,'','NIT parecido','01','90012','AC');
            INSERT #CLIENTES VALUES('C2','90012','Cliente con NIT parecido');
            INSERT #FACTURAS_BU VALUES('Local','130505','','C2','FA','F2','2026/11/03','','2026/11',100);
            """;
        await command.ExecuteNonQueryAsync();command.Parameters.Clear();
        command.Parameters.AddWithValue("@Desde",new DateTime(2026,1,1));command.Parameters.AddWithValue("@Hasta",new DateTime(2026,12,31));
        command.Parameters.AddWithValue("@Cuenta","");command.Parameters.AddWithValue("@Centro","");command.Parameters.AddWithValue("@Tercero","9001");
        command.Parameters.Add("@TerceroExacto",SqlDbType.Bit).Value=true;
        var type=typeof(AccountingReports);
        var ledger=(string)type.GetField("BaseSql",BindingFlags.Static|BindingFlags.NonPublic)!.GetRawConstantValue()!
            +(string)type.GetField("DetailSql",BindingFlags.Static|BindingFlags.NonPublic)!.GetRawConstantValue()!;
        var portfolio=(string)type.GetMethod("PortfolioSql",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[false])!;
        foreach(var source in new[]{ledger,portfolio})
        {
            command.CommandText=source.Replace("dbo.TRANSAC","#TRANSAC",StringComparison.Ordinal).Replace("dbo.MAECONT","#MAECONT",StringComparison.Ordinal)
                .Replace("dbo.TERCEROS","#TERCEROS",StringComparison.Ordinal).Replace("dbo.FUENTES","#FUENTES",StringComparison.Ordinal)
                .Replace("dbo.CLIENTES","#CLIENTES",StringComparison.Ordinal).Replace("dbo.FACTURAS_BU","#FACTURAS_BU",StringComparison.Ordinal);
            foreach(var (exact,expected) in new[]{(true,2),(false,3)})
            {
                command.Parameters["@TerceroExacto"].Value=exact;var found=0;
                await using(var reader=await command.ExecuteReaderAsync())while(await reader.ReadAsync())found++;
                if(found!=expected)throw new Exception("El tercero seleccionado se mezcló con NIT que comparten su prefijo.");
            }
        }
        Console.WriteLine("Buscadores Zeus: código, NIT, nombres sin tildes, varias palabras, caracteres literales y límite de sugerencias correctos.");
    }
}
