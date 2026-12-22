using System.Data;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Inventory;

internal static class SalesProfitabilityChecks
{
    private sealed record Line(long Article,decimal Quantity,decimal Base,decimal Iva,decimal Cost,decimal Price,
        decimal? Original,decimal? Percent,bool Metadata=true,Action<JsonObject>? Change=null,long? Warehouse=null);
    private sealed record Invoice(long Id,Line[] Lines,bool Cash=false,long Point=11,long Customer=501,long Company=1,bool ExtraJson=false,bool ObjectJson=false,bool OutsidePeriod=false);

    public static async Task RunAsync(SqlConnection connection)
    {
        await using var setup=connection.CreateCommand();setup.CommandText="""
            CREATE TABLE #SPEmpresa(EmpresaId bigint PRIMARY KEY,MonedaFuncional char(3));
            CREATE TABLE #SPSucursal(EmpresaId bigint,SucursalId bigint,Codigo nvarchar(30),Nombre nvarchar(120));
            CREATE TABLE #SPPunto(EmpresaId bigint,BodegaId bigint,SucursalId bigint,Codigo nvarchar(30),Nombre nvarchar(120));
            CREATE TABLE #SPTercero(EmpresaId bigint,TerceroId bigint,NumeroIdentificacion nvarchar(30),RazonSocial nvarchar(200));
            CREATE TABLE #SPArticulo(EmpresaId bigint,ArticuloId bigint,Codigo nvarchar(50),Descripcion nvarchar(300),ManejaInventario bit);
            CREATE TABLE #SPFactura(EmpresaId bigint,FacturaVentaId bigint,Numero nvarchar(30),FechaContable date,SucursalId bigint,ClienteId bigint,Total decimal(18,2),AnticipoAplicado decimal(18,2),Contenido nvarchar(max),Cuotas int,SaldoPendiente decimal(18,2),ZeusEstado varchar(20));
            CREATE TABLE #SPLinea(EmpresaId bigint,FacturaVentaLineaId bigint,FacturaVentaId bigint,ArticuloId bigint,BodegaId bigint,Cantidad decimal(20,6),PrecioConIva decimal(18,2),Base decimal(18,2),Iva decimal(18,2),Costo decimal(18,2),UnidadesJson nvarchar(max));
            INSERT #SPEmpresa VALUES(1,'COP'),(2,'COP');
            INSERT #SPSucursal VALUES(1,11,'01',N'Principal'),(1,12,'02',N'Otro punto'),(2,201,'01',N'Otra empresa');
            INSERT #SPPunto VALUES(1,101,11,N'Z-01',N'Bodega Norte'),(1,102,12,N'Z-02',N'Bodega Sur'),(2,101,201,N'Z-01',N'Otra empresa');
            INSERT #SPTercero VALUES(1,501,'900001',N'Cliente Álvarez'),(1,502,'900002',N'Cliente Beta'),(2,201,'900001',N'Cliente otra empresa');
            INSERT #SPArticulo VALUES(1,1,'MOTO-1',N'Moto Águila',1),(1,2,'MOTO-2',N'Moto segunda',1),
              (1,3,'RECORTADO',N'Producto recortado',1),(1,4,'GENERAL',N'Producto general',1),
              (1,5,'LARGO',REPLICATE(N'X',280),1),(1,99,'SERV',N'Servicio fuera del informe',0),
              (2,201,'MOTO-1',N'Moto otra empresa',1);
            """;
        await setup.ExecuteNonQueryAsync();
        var invoices=new[]{
            new Invoice(1,[new(1,2,200,38,0,119,119,0),new(2,1,100,19,270,119,119,0)],Cash:true),
            new Invoice(2,[new(3,1,10,1.90m,20,11.90m,11.90m,0),new(4,1,390,74.10m,200,464.10m,464.10m,0)],Customer:502),
            new Invoice(3,[new(1,1,100,19,95,119,132.22m,10),new(2,1,100,19,95,119,119,0,Warehouse:102)]),
            new Invoice(4,[new(1,1,100,19,80,119,null,null,Metadata:false)],Point:12),
            new Invoice(5,[new(1,1,100,19,95,119,132.22m,10),new(2,1,100,19,95,119,null,null,Metadata:false)]),
            new Invoice(6,[new(4,1,80,15.20m,84,95.20m,95.20m,0,Change:j=>j["ArticuloId"]=999)]),
            new Invoice(7,[new(4,1,100,19,90,119,119,0)],ExtraJson:true),
            new Invoice(8,[new(4,1,50,9.50m,49,59.50m,null,0)]),
            new Invoice(9,[new(4,1,100,19,90,119,120.49m,1.2345m)]),
            new Invoice(10,[new(4,1,100,19,90,119,119.001m,0)]),
            new Invoice(11,[new(4,1,100,19,90,119,119,0,Change:j=>j["PrecioUnitarioConIva"]=119.001m)]),
            new Invoice(12,[new(4,1,100,19,90,119,119,0,Change:j=>j["Cantidad"]=1.0000001m)]),
            new Invoice(13,[new(4,1,100,19,90,119,null,0,Change:j=>j["PrecioBaseConIva"]="no-numerico")]),
            new Invoice(14,[new(4,1,100,19,90,119,119,null)]),
            new Invoice(15,[new(99,1,500,95,0,595,null,null,Metadata:false),new(1,1,100,19,90,119,119,0)],Cash:true),
            new Invoice(16,[new(4,0.000001m,0,0,1,0.01m,0.01m,0)]),
            new Invoice(17,[new(4,1,1000000,190000,900000.01m,1190000,1190000,0)]),
            new Invoice(18,[new(4,1,1000000,190000,899999.99m,1190000,1190000,0)]),
            new Invoice(19,[new(99,1,500,95,0,595,595,0)]),
            // El descuento real es3.15-2.85=.30, no3.15*10%=.315=>.32.
            new Invoice(20,[new(4,3,2.39m,0.46m,2,0.95m,1.05m,10)]),
            new Invoice(21,[new(4,1,100,19,90,119,119,0)],ObjectJson:true),
            new Invoice(22,Enumerable.Range(0,30).Select(_=>new Line(5,1,100,19,90,119,119,0)).ToArray()),
            new Invoice(23,[new(4,1,100,19,90,119,119,0)],OutsidePeriod:true),
            new Invoice(201,[new(201,1,900,171,450,1071,1071,0)],Cash:true,Point:201,Customer:201,Company:2)
        };
        long lineId=1;
        foreach(var invoice in invoices)
        {
            var sources=new JsonArray();
            foreach(var line in invoice.Lines)
            {
                var item=new JsonObject{["ArticuloId"]=line.Article,["BodegaId"]=line.Warehouse??(invoice.Company==1?101:201),
                    ["Cantidad"]=line.Quantity,["PrecioUnitarioConIva"]=line.Price,["UnidadesSerializadas"]=new JsonArray(1,2)};
                if(line.Metadata){item["PrecioBaseConIva"]=line.Original;item["DescuentoPorcentaje"]=line.Percent;}
                line.Change?.Invoke(item);sources.Add(item);
            }
            if(invoice.ExtraJson)sources.Add(sources[0]!.DeepClone());
            JsonNode source=invoice.ObjectJson?new JsonObject{["0"]=sources[0]!.DeepClone()}:sources;
            var content=new JsonObject{["Lineas"]=source}.ToJsonString();
            var total=Math.Max(invoice.Lines.Sum(l=>l.Base+l.Iva),1m);
            await using var insert=connection.CreateCommand();insert.CommandText="""
                INSERT #SPFactura VALUES(@E,@Id,@N,@Date,@S,@C,@Total,@Advance,@Json,@Terms,0,@Zeus);
                """;
            insert.Parameters.AddWithValue("@E",invoice.Company);insert.Parameters.AddWithValue("@Id",invoice.Id);
            insert.Parameters.AddWithValue("@N",invoice.Id<=3?$"GRUPO-{invoice.Id:000}":$"FV-{invoice.Id:000}");
            insert.Parameters.AddWithValue("@Date",invoice.OutsidePeriod?new DateTime(2026,2,1):new DateTime(2026,3,1));
            insert.Parameters.AddWithValue("@S",invoice.Point);insert.Parameters.AddWithValue("@C",invoice.Customer);
            insert.Parameters.AddWithValue("@Total",total);insert.Parameters.AddWithValue("@Advance",invoice.Cash?total:0m);
            insert.Parameters.AddWithValue("@Json",content);insert.Parameters.AddWithValue("@Terms",invoice.Cash?12:1);
            insert.Parameters.AddWithValue("@Zeus",invoice.Id==2?"RECHAZADO":"CONTABILIZADO");await insert.ExecuteNonQueryAsync();
            foreach(var line in invoice.Lines)
            {
                await using var detail=connection.CreateCommand();detail.CommandText="INSERT #SPLinea VALUES(@E,@Line,@Invoice,@A,@B,@Q,@P,@Base,@Iva,@Cost,N'[1,2]')";
                detail.Parameters.AddWithValue("@E",invoice.Company);detail.Parameters.AddWithValue("@Line",lineId++);
                detail.Parameters.AddWithValue("@Invoice",invoice.Id);detail.Parameters.AddWithValue("@A",line.Article);
                detail.Parameters.AddWithValue("@B",line.Warehouse??(invoice.Company==1?101:201));detail.Parameters.AddWithValue("@Q",line.Quantity);
                detail.Parameters.AddWithValue("@P",line.Price);detail.Parameters.AddWithValue("@Base",line.Base);
                detail.Parameters.AddWithValue("@Iva",line.Iva);detail.Parameters.AddWithValue("@Cost",line.Cost);await detail.ExecuteNonQueryAsync();
            }
        }
        var sql=((string)typeof(SalesProfitabilityReport).GetField("QuerySql",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!)
            .Replace("ven.FacturaVentaLinea","#SPLinea",StringComparison.Ordinal).Replace("ven.FacturaVenta","#SPFactura",StringComparison.Ordinal)
            .Replace("inv.Articulo","#SPArticulo",StringComparison.Ordinal).Replace("core.Sucursal","#SPSucursal",StringComparison.Ordinal)
            .Replace("inv.vPuntoVentaBodega","#SPPunto",StringComparison.Ordinal)
            .Replace("core.Empresa","#SPEmpresa",StringComparison.Ordinal).Replace("ter.Tercero","#SPTercero",StringComparison.Ordinal);
        DataSet Query(long company=1,string view="TODAS",decimal threshold=10,string search="",long? point=null,string payment="",int page=1,int size=50,bool export=true)
        {
            using var command=connection.CreateCommand();command.CommandText=sql;
            command.Parameters.AddWithValue("@E",company);command.Parameters.AddWithValue("@Desde",new DateTime(2026,3,1));command.Parameters.AddWithValue("@Hasta",new DateTime(2026,3,31));
            command.Parameters.Add("@Sucursal",SqlDbType.BigInt).Value=(object?)point??DBNull.Value;command.Parameters.AddWithValue("@Modalidad",payment);
            command.Parameters.AddWithValue("@Q",search.Replace("[","[[]",StringComparison.Ordinal).Replace("%","[%]",StringComparison.Ordinal).Replace("_","[_]",StringComparison.Ordinal));
            command.Parameters.AddWithValue("@Vista",view);var margin=command.Parameters.Add("@Margen",SqlDbType.Decimal);margin.Precision=9;margin.Scale=4;margin.Value=threshold;
            command.Parameters.AddWithValue("@Pagina",page);command.Parameters.AddWithValue("@Tamano",size);command.Parameters.AddWithValue("@Exportar",export);command.Parameters.AddWithValue("@Limite",50000);
            using var adapter=new SqlDataAdapter(command);var data=new DataSet();adapter.Fill(data);return data;
        }
        static IEnumerable<DataRow> Rows(DataSet data)=>data.Tables[1].Rows.Cast<DataRow>();
        static DataRow InvoiceRow(DataSet data,long id)=>Rows(data).Single(r=>(long)r[0]==id);
        static void Reconcile(DataSet data)
        {
            var summary=data.Tables[0].Rows[0];
            foreach(var i in Enumerable.Range(0,5))if((decimal)summary[i]!=Rows(data).Sum(r=>(decimal)r[10+i]))throw new Exception("La síntesis de ventas no concilia con las facturas exportadas.");
            if((decimal)summary[7]!=Rows(data).Sum(r=>(decimal)r[17])||Convert.ToInt64(summary[8])!=Rows(data).Sum(r=>(long)r[18]))
                throw new Exception("El subtotal conocido y las líneas sin descuento no concilian.");
            if(Convert.ToInt64(summary[9])!=Rows(data).LongCount()||Rows(data).Select(r=>(long)r[0]).Distinct().LongCount()!=Rows(data).LongCount())
                throw new Exception("El informe duplica una factura por líneas, seriales o artículos.");
        }
        using var all=Query();Reconcile(all);
        var expected=invoices.Where(i=>i.Company==1&&!i.OutsidePeriod&&i.Lines.Any(l=>l.Article!=99)).ToArray();
        if(Rows(all).Count()!=21)throw new Exception("El alcance del informe incluyó servicios solos, otra empresa o otro período.");
        foreach(var invoice in expected)
        {
            var rows=invoice.Lines.Where(l=>l.Article!=99).ToArray();var actual=InvoiceRow(all,invoice.Id);
            if((decimal)actual[10]!=rows.Sum(l=>l.Quantity)||(decimal)actual[11]!=rows.Sum(l=>l.Base)
                ||(decimal)actual[12]!=rows.Sum(l=>l.Iva)||(decimal)actual[13]!=rows.Sum(l=>l.Base+l.Iva)||(decimal)actual[14]!=rows.Sum(l=>l.Cost))
                throw new Exception("Se recortaron líneas o importes de una factura completa.");
            var low=rows.Sum(l=>l.Base)>0&&(rows.Sum(l=>l.Base)-rows.Sum(l=>l.Cost))*100<10*rows.Sum(l=>l.Base);
            if((bool)actual[19]!=low)throw new Exception("BajaUtilidad usa el margen redondeado o margen de una sola línea.");
        }
        if((decimal)InvoiceRow(all,3)[15]!=251.22m||(decimal)InvoiceRow(all,3)[16]!=13.22m)
            throw new Exception("Descuento o bruto con IVA no se reconstruyeron al centavo.");
        if((string)InvoiceRow(all,3)[5]!="Varias bodegas")throw new Exception("Se atribuyó una factura mixta a una sola bodega.");
        using(var south=Query(point:12))
        {
            Reconcile(south);
            var invoice=InvoiceRow(south,3);
            if(Rows(south).Count()!=1||(string)invoice[4]!="Z-02"||(decimal)invoice[11]!=100m||(decimal)invoice[16]!=0m)
                throw new Exception("Filtrar por bodega perdió el ordinal del descuento o incluyó importes de otra bodega.");
        }
        if((decimal)InvoiceRow(all,20)[15]!=3.15m||(decimal)InvoiceRow(all,20)[16]!=0.30m)
            throw new Exception("El descuento se calculó con porcentaje nominal en vez de precio unitario final redondeado.");
        foreach(var id in new long[]{4,5,6,7,9,10,11,12,13,14,21})
        {
            var row=InvoiceRow(all,id);
            if(!row.IsNull(15)||!row.IsNull(16)||(long)row[18]!=1)throw new Exception("Metadata ausente, ambigua o inválida se presentó como descuento cero/completo.");
        }
        if((decimal)InvoiceRow(all,5)[17]!=13.22m)throw new Exception("Se perdió el descuento conocido de una factura parcialmente documentada.");
        foreach(var id in new long[]{8,15})if((decimal)InvoiceRow(all,id)[16]!=0||(long)InvoiceRow(all,id)[18]!=0)
            throw new Exception("El cero explícito sin preprecio o el ordinal posterior al servicio se perdió.");
        if(!all.Tables[0].Rows[0].IsNull(5)||!all.Tables[0].Rows[0].IsNull(6)||(decimal)all.Tables[0].Rows[0][7]!=26.74m||(long)all.Tables[0].Rows[0][8]!=11)
            throw new Exception("El total de descuentos inventa valores cuando existen líneas sin metadata.");
        if(((string)InvoiceRow(all,22)[9]).Length<=4000)throw new Exception("El resumen de productos largos se truncó.");
        using(var low=Query(view:"BAJA"))
        {
            Reconcile(low);
            if(!Rows(low).Select(r=>(long)r[0]).Order().SequenceEqual(new long[]{3,5,6,8,17}))
                throw new Exception("Umbral estricto10 no respeta facturas mixtas, céntimos o valores próximos al límite.");
        }
        using(var low=Query(view:"BAJA",threshold:20))if(Rows(low).Any(r=>(long)r[0]==4)||Rows(low).Count()!=18)
            throw new Exception("La igualdad con el umbral20 o la base cero se clasificó incorrectamente.");
        foreach(var q in new[]{"GRUPO-002","Cliente Beta","900002","Producto recortado"})
        {
            using var found=Query(search:q);Reconcile(found);
            if(Rows(found).Count()!=1||(decimal)InvoiceRow(found,2)[11]!=400||(decimal)InvoiceRow(found,2)[14]!=220)
                throw new Exception("Buscar cliente/NIT/producto seleccionó una línea y no la factura entera.");
        }
        using(var weighted=Query(search:"GRUPO"))
        {
            var r=weighted.Tables[0].Rows[0];var measures=new SalesProfitabilityValues((decimal)r[0],(decimal)r[1],(decimal)r[2],(decimal)r[3],(decimal)r[4],null,null,0,0);
            if(measures.VentaSinIva!=900||measures.Costo!=680||measures.Margen!=24.4444m)
                throw new Exception("El margen consolidado promedia porcentajes en vez de ponderar sus importes.");
        }
        using(var cash=Query(payment:"CONTADO"))if(!Rows(cash).Select(r=>(long)r[0]).Order().SequenceEqual(new long[]{1,15}))throw new Exception("La modalidad depende de cuotas o saldo actual.");
        using(var other=Query(company:2))if(Rows(other).Count()!=1||(decimal)InvoiceRow(other,201)[11]!=900)throw new Exception("El informe mezcló empresas.");
        using(var forbidden=Query(point:201))if(Rows(forbidden).Any())throw new Exception("Filtrar bodega ajena devuelve facturas de otra empresa.");
        using var first=Query(page:1,size:2,export:false);using var second=Query(page:2,size:2,export:false);using var last=Query(page:999,size:2,export:false);
        if(Rows(first).Count()!=2||Rows(second).Count()!=2||Rows(last).Count()!=1||Convert.ToInt32(last.Tables[0].Rows[0][14])!=11
            ||Rows(first).Concat(Rows(second)).Select(r=>(long)r[0]).Distinct().Count()!=4)
            throw new Exception("La paginación de facturas pierde registros o se superpone.");
        Console.WriteLine("Ventas/utilidad Nexo: factura completa, margen estricto sin redondeo, descuentos exactos/legado/metadata inválida, ponderaciones, ordinales, tenant y exportación correctos.");
    }
}
