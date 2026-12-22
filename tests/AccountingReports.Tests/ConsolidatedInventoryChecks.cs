using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Inventory;

internal static class ConsolidatedInventoryChecks
{
    public static async Task RunAsync(SqlConnection connection)
    {
        await using var setup=connection.CreateCommand();
        setup.CommandText="""
            CREATE TABLE #CIArticulo(EmpresaId bigint,ArticuloId bigint,Codigo nvarchar(50),Descripcion nvarchar(300),TipoInventario varchar(20),MarcaId bigint NULL,PRIMARY KEY(EmpresaId,ArticuloId));
            CREATE TABLE #CIBodega(EmpresaId bigint,BodegaId bigint,Codigo nvarchar(30),Nombre nvarchar(120),PRIMARY KEY(EmpresaId,BodegaId));
            CREATE TABLE #CIMarca(EmpresaId bigint,MarcaId bigint,Nombre nvarchar(100),PRIMARY KEY(EmpresaId,MarcaId));
            CREATE TABLE #CIReconocida(EmpresaId bigint,Codigo nvarchar(50),Descripcion nvarchar(300),Marca nvarchar(100));
            CREATE TABLE #CISaldo(EmpresaId bigint,BodegaId bigint,ArticuloId bigint,Existencia decimal(20,6),ValorTotal decimal(20,4),PRIMARY KEY(EmpresaId,BodegaId,ArticuloId));
            CREATE TABLE #CIOrigen(EmpresaId bigint,OrigenInventarioId bigint,ArticuloId bigint,RecepcionMercanciaLineaId bigint NULL,PRIMARY KEY(EmpresaId,OrigenInventarioId));
            CREATE TABLE #CISaldoOrigen(EmpresaId bigint,BodegaId bigint,ArticuloId bigint,OrigenInventarioId bigint,CantidadDisponible decimal(20,6));
            CREATE TABLE #CIRecepcionLinea(EmpresaId bigint,RecepcionMercanciaLineaId bigint,RecepcionMercanciaId bigint,ArticuloId bigint,PRIMARY KEY(EmpresaId,RecepcionMercanciaLineaId));
            CREATE TABLE #CIRecepcion(EmpresaId bigint,RecepcionMercanciaId bigint,TerceroId bigint,BodegaId bigint,PRIMARY KEY(EmpresaId,RecepcionMercanciaId));
            CREATE TABLE #CITercero(EmpresaId bigint,TerceroId bigint,NumeroIdentificacion nvarchar(30),RazonSocial nvarchar(200),PRIMARY KEY(EmpresaId,TerceroId));
            INSERT #CIBodega VALUES(1,11,'01',N'Origen'),(1,12,'02',N'Destino'),(2,21,'01',N'Otra empresa');
            INSERT #CIMarca VALUES(1,1,N'Honda'),(1,2,N'Samsung'),(2,201,N'Honda');
            INSERT #CIArticulo VALUES
              (1,1,'REF-1',N'Moto de prueba','MOTO',1),(1,2,'REF-2',N'Nevera de prueba','ELECTRO',NULL),
              (1,3,'REP-1',N'Kit de repuesto','REPUESTO',1),(1,4,'VALOR',N'Saldo sólo valor','OTRO',NULL),
              (1,5,'RESIDUO',N'Residuo mínimo cuatro proveedores','SIN_CLASIFICAR',NULL),
              (1,6,'SIN-ORIGEN',N'Moto sin capas','MOTO',1),(1,7,'TV%_ [2]',N'Televisor parámetro literal','SIN_CLASIFICAR',NULL),
              (1,8,'TVX1',N'Televisor sin símbolos','ELECTRO',2),(2,201,'REF-1',N'Producto otra empresa','ELECTRO',201);
            INSERT #CIReconocida VALUES(1,'REF-2',N'Nevera de prueba',N'Samsung');
            INSERT #CISaldo VALUES(1,11,1,3,10),(1,12,1,1,3.3333),(1,11,2,7,14),(1,11,3,2,0),
              (1,11,4,0,1.25),(1,11,5,4,0.0002),(1,11,6,5,5),(1,11,7,1,2),(1,11,8,1,3),(2,21,201,9,900);
            INSERT #CITercero VALUES(1,101,'P1',N'Proveedor Alfa'),(1,102,'P2',N'Proveedor Beta'),
              (1,103,'P3',N'Proveedor Gamma'),(1,104,'P4',N'Proveedor Delta'),(2,201,'P-EXT',N'Proveedor exterior');
            INSERT #CIRecepcion VALUES(1,301,101,11),(1,302,102,11),(1,303,103,11),(1,304,104,11),(2,501,201,21);
            INSERT #CIRecepcionLinea VALUES(1,401,301,1),(1,402,302,1),(1,403,301,2),(1,404,301,5),
              (1,405,302,5),(1,406,303,5),(1,407,304,5),(1,408,301,7),(1,409,301,8),(2,601,501,201);
            INSERT #CIOrigen VALUES(1,1,1,401),(1,2,1,402),(1,3,2,403),(1,4,3,NULL),
              (1,5,5,404),(1,6,5,405),(1,7,5,406),(1,8,5,407),(1,9,7,408),(1,10,8,409),(2,201,201,601);
            -- Origen1 permanece proveedor Alfa al aparecer en la bodega destino; la recepción está en11.
            INSERT #CISaldoOrigen VALUES(1,11,1,1,1),(1,11,1,2,2),(1,12,1,1,1),
              (1,11,2,3,6),(1,11,3,4,2),(1,11,5,5,1),(1,11,5,6,1),(1,11,5,7,1),(1,11,5,8,1),
              (1,11,7,9,1),(1,11,8,10,1),(2,21,201,201,9);
            """;
        await setup.ExecuteNonQueryAsync();
        var raw=(string)typeof(ConsolidatedInventoryReport).GetField("QuerySql",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!;
        var sql=raw.Replace("inv.fn_MarcaPorReferenciaDescripcion(@E,a.Codigo,a.Descripcion)",
                "(SELECT Marca FROM #CIReconocida WHERE EmpresaId=@E AND Codigo=a.Codigo AND Descripcion=a.Descripcion)",StringComparison.Ordinal)
            .Replace("inv.RecepcionMercanciaLinea","#CIRecepcionLinea",StringComparison.Ordinal)
            .Replace("inv.RecepcionMercancia","#CIRecepcion",StringComparison.Ordinal)
            .Replace("inv.SaldoArticuloBodega","#CISaldo",StringComparison.Ordinal)
            .Replace("inv.SaldoOrigenBodega","#CISaldoOrigen",StringComparison.Ordinal)
            .Replace("inv.OrigenInventario","#CIOrigen",StringComparison.Ordinal)
            .Replace("inv.Articulo","#CIArticulo",StringComparison.Ordinal)
            .Replace("inv.Bodega","#CIBodega",StringComparison.Ordinal)
            .Replace("inv.vPuntoVentaBodega","(SELECT CONVERT(bigint,1) EmpresaId,CONVERT(bigint,12) BodegaId,N'Z-12' Codigo,N'Bodega destino' Nombre)",StringComparison.Ordinal)
            .Replace("inv.Marca","#CIMarca",StringComparison.Ordinal)
            .Replace("ter.Tercero","#CITercero",StringComparison.Ordinal);

        DataSet Query(long company=1,long? warehouse=null,string type="",long? brand=null,long? supplier=null,
            string search="",int page=1,int size=50,bool export=true)
        {
            using var command=connection.CreateCommand();command.CommandText=sql;
            command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;
            command.Parameters.Add("@Bodega",SqlDbType.BigInt).Value=(object?)warehouse??DBNull.Value;
            command.Parameters.Add("@Tipo",SqlDbType.VarChar,20).Value=type;
            command.Parameters.Add("@Marca",SqlDbType.BigInt).Value=(object?)brand??DBNull.Value;
            command.Parameters.Add("@Proveedor",SqlDbType.BigInt).Value=(object?)supplier??DBNull.Value;
            command.Parameters.Add("@Q",SqlDbType.NVarChar,400).Value=search.Replace("[","[[]",StringComparison.Ordinal).Replace("%","[%]",StringComparison.Ordinal).Replace("_","[_]",StringComparison.Ordinal);
            command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;command.Parameters.Add("@Tamano",SqlDbType.Int).Value=size;
            command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;command.Parameters.Add("@Limite",SqlDbType.Int).Value=50000;
            using var adapter=new SqlDataAdapter(command);var result=new DataSet();adapter.Fill(result);
            return result;
        }
        static IEnumerable<DataRow> Rows(DataSet data)=>data.Tables[2].Rows.Cast<DataRow>();
        static void Summary(DataSet data,decimal quantity,decimal value,long references,long warehouses,long rows)
        {
            var summary=data.Tables[0].Rows[0];
            if(Convert.ToInt64(summary[0])!=references||Convert.ToInt64(summary[1])!=warehouses
                ||(decimal)summary[2]!=quantity||(decimal)summary[3]!=value||Convert.ToInt64(summary[4])!=rows)
                throw new Exception("El inventario consolidado no concilia cantidad, valor o referencias con el saldo operativo.");
            if(Rows(data).Count()!=rows||Rows(data).Sum(r=>(decimal)r[12])!=quantity||Rows(data).Sum(r=>(decimal)r[13])!=value)
                throw new Exception("El detalle del consolidado no cuadra con su síntesis.");
            if(data.Tables[1].Rows.Cast<DataRow>().Sum(r=>(decimal)r[3])!=quantity||data.Tables[1].Rows.Cast<DataRow>().Sum(r=>(decimal)r[4])!=value)
                throw new Exception("El resumen por bodegas duplica o pierde inventario.");
        }
        using var whole=Query();Summary(whole,24m,38.5835m,8,2,13);
        if(Rows(whole).Any(r=>(decimal)r[13]<0))throw new Exception("El residuo de prorrateo produjo un valor negativo de proveedor.");
        if(Rows(whole).Select(r=>$"{r[0]}|{r[3]}|{r[8]}").Distinct().Count()!=13)
            throw new Exception("Las capas de origen multiplicaron un proveedor del mismo artículo y bodega.");
        var minimum=Rows(whole).Where(r=>(long)r[3]==5).ToArray();
        if(minimum.Length!=4||minimum.Sum(r=>(decimal)r[13])!=0.0002m||minimum.Sum(r=>(decimal)r[12])!=4m)
            throw new Exception("El reparto mínimo entre cuatro proveedores pierde cantidad o residuo.");
        var quality=whole.Tables[0].Rows[0];
        if(Convert.ToInt64(quality[5])!=2||Convert.ToInt64(quality[6])!=3||Convert.ToInt64(quality[7])!=3)
            throw new Exception("La calidad del consolidado no distingue clasificación, marca y origen pendiente.");
        var partial=Rows(whole).Single(r=>(long)r[3]==2);
        if((long)partial[8]!=-2||(decimal)partial[12]!=7m||(decimal)partial[13]!=14m||(string)partial[11]!="POR_REVISAR")
            throw new Exception("Un origen parcial se atribuyó a un proveedor en vez de conservar el total por revisar.");
        var noSupplier=Rows(whole).Single(r=>(long)r[3]==3);
        if((long)noSupplier[8]!=-1||(string)noSupplier[11]!="NO_IDENTIFICADO"||(decimal)noSupplier[12]!=2m||(decimal)noSupplier[13]!=0m)
            throw new Exception("El origen sin proveedor se confundió con un origen que no concilia o se perdió el costo cero.");
        var noQuantity=Rows(whole).Single(r=>(long)r[3]==4);
        if((long)noQuantity[8]!=-2||(decimal)noQuantity[12]!=0m||(decimal)noQuantity[13]!=1.25m)
            throw new Exception("Un saldo de sólo valor se perdió o provocó división por cero.");
        var noOrigin=Rows(whole).Single(r=>(long)r[3]==6);
        if((long)noOrigin[8]!=-2||(decimal)noOrigin[12]!=5m)throw new Exception("Se perdió inventario sin capas.");
        using(var destination=Query(warehouse:12))
        {
            Summary(destination,1m,3.3333m,1,1,1);
            if((string)Rows(destination).Single()[1]!="Z-12")throw new Exception("Se mostró el código interno en lugar del código de Zeus.");
            if((long)Rows(destination).Single()[8]!=101)throw new Exception("El traslado cambió el proveedor original o consultó la bodega de recepción.");
        }
        using(var other=Query(company:2))Summary(other,9m,900m,1,1,1);
        using(var crossWarehouse=Query(warehouse:21))Summary(crossWarehouse,0m,0m,0,0,0);
        using(var crossBrand=Query(brand:201))Summary(crossBrand,0m,0m,0,0,0);
        using(var crossSupplier=Query(supplier:201))Summary(crossSupplier,0m,0m,0,0,0);
        using(var typed=Query(type:"MOTO_ELECTRO"))Summary(typed,17m,35.3333m,4,2,6);
        using(var branded=Query(brand:2))Summary(branded,8m,17m,2,1,2);
        using(var noBrand=Query(brand:-1))Summary(noBrand,5m,3.2502m,3,1,6);
        using(var review=Query(supplier:-2))Summary(review,12m,20.25m,3,1,3);
        using(var unknown=Query(supplier:-1))Summary(unknown,2m,0m,1,1,1);
        var supplierRows=Rows(whole).Where(r=>(long)r[8]==101).ToArray();
        using(var supplier=Query(supplier:101))Summary(supplier,supplierRows.Sum(r=>(decimal)r[12]),supplierRows.Sum(r=>(decimal)r[13]),
            supplierRows.Select(r=>(long)r[3]).Distinct().LongCount(),supplierRows.Select(r=>(long)r[0]).Distinct().LongCount(),supplierRows.LongLength);
        using(var literal=Query(search:"TV%_"))Summary(literal,1m,2m,1,1,1);
        using(var tokens=Query(search:"televisor parámetro"))Summary(tokens,1m,2m,1,1,1);
        using var first=Query(page:1,size:2,export:false);using var second=Query(page:2,size:2,export:false);
        using var last=Query(page:999,size:2,export:false);
        if(first.Tables[2].Rows.Count!=2||second.Tables[2].Rows.Count!=2||last.Tables[2].Rows.Count!=1
            ||Convert.ToInt32(last.Tables[0].Rows[0][8])!=7||Convert.ToInt32(last.Tables[0].Rows[0][9])!=7)
            throw new Exception("La paginación del consolidado no conserva el tamaño o la última página.");
        var pageKeys=Rows(first).Concat(Rows(second)).Select(r=>$"{r[0]}|{r[3]}|{r[8]}").Distinct().Count();
        if(pageKeys!=4)throw new Exception("Las primeras páginas del consolidado se superponen.");
        setup.CommandText="""
            INSERT #CIArticulo VALUES(1,9,'PRECISION',N'Valor unitario mínimo','OTRO',NULL);
            INSERT #CISaldo VALUES(1,11,9,2000000,0.01);
            INSERT #CIRecepcionLinea VALUES(1,411,301,9),(1,412,302,9),(1,413,303,9),(1,414,304,9),(1,415,301,9);
            INSERT #CIOrigen VALUES(1,11,9,411),(1,12,9,412),(1,13,9,413),(1,14,9,414),(1,15,9,415);
            -- Cinco capas de cuatro proveedores: Alfa aporta dos capas y no debe duplicarse.
            INSERT #CISaldoOrigen VALUES(1,11,9,11,250000),(1,11,9,12,500000),(1,11,9,13,500000),
              (1,11,9,14,500000),(1,11,9,15,250000);
            """;
        await setup.ExecuteNonQueryAsync();
        using(var precision=Query(search:"PRECISION"))
        {
            Summary(precision,2000000m,0.01m,1,1,4);
            if(Rows(precision).Any(r=>(decimal)r[13]<0))
                throw new Exception("Dividir primero redondeó el costo unitario y produjo un residuo negativo.");
            if(Rows(precision).Any(r=>(decimal)r[12]!=500000m))
                throw new Exception("Varias capas del mismo proveedor no se consolidaron correctamente.");
        }
        Console.WriteLine("Consolidado Nexo: proveedor original, reparto y residuo no negativo, origen incompleto, cero cantidad/valor, marcas, filtros y aislamiento correctos.");
    }
}
