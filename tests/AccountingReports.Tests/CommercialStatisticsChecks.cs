using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Inventory;

internal static class CommercialStatisticsChecks
{
    public static async Task RunAsync(SqlConnection connection)
    {
        await using var setup=connection.CreateCommand();
        setup.CommandText="""
            CREATE TABLE #CSEmpresa(EmpresaId bigint PRIMARY KEY,MonedaFuncional char(3));
            CREATE TABLE #CSSucursal(EmpresaId bigint,SucursalId bigint,Codigo nvarchar(30),Nombre nvarchar(120));
            CREATE TABLE #CSBodega(EmpresaId bigint,BodegaId bigint,SucursalId bigint NULL);
            CREATE TABLE #CSPunto(EmpresaId bigint,BodegaId bigint,SucursalId bigint,Codigo nvarchar(30),Nombre nvarchar(120));
            CREATE TABLE #CSUnidad(EmpresaId bigint,UnidadMedidaId bigint,Codigo nvarchar(20));
            CREATE TABLE #CSMarca(EmpresaId bigint,MarcaId bigint,Nombre nvarchar(100));
            CREATE TABLE #CSReconocida(EmpresaId bigint,Codigo nvarchar(50),Descripcion nvarchar(300),Marca nvarchar(100));
            CREATE TABLE #CSArticulo(EmpresaId bigint,ArticuloId bigint,Codigo nvarchar(50),Descripcion nvarchar(300),TipoInventario varchar(20),MarcaId bigint NULL,UnidadBaseId bigint,ManejaInventario bit);
            CREATE TABLE #CSDocumento(EmpresaId bigint,DocumentoProveedorId bigint,CondicionPago varchar(12),Estado varchar(15),TipoDocumento varchar(20),Moneda char(3));
            CREATE TABLE #CSDocumentoLinea(EmpresaId bigint,DocumentoProveedorLineaId bigint,DocumentoProveedorId bigint,ArticuloId bigint,Clasificacion varchar(25),Cantidad decimal(20,6),TotalNeto decimal(20,4),SubtotalBruto decimal(20,4),Descuento decimal(20,4),Cargo decimal(20,4),Impuesto decimal(20,4));
            CREATE TABLE #CSRecepcion(EmpresaId bigint,RecepcionMercanciaId bigint,DocumentoProveedorId bigint NULL,BodegaId bigint,SucursalId bigint NULL,Estado varchar(15),FechaContable date);
            CREATE TABLE #CSRecepcionLinea(EmpresaId bigint,RecepcionMercanciaLineaId bigint,RecepcionMercanciaId bigint,DocumentoProveedorLineaId bigint NULL,ArticuloId bigint,BodegaId bigint NULL,CantidadDocumento decimal(20,6),CantidadBase decimal(20,6));
            CREATE TABLE #CSFactura(EmpresaId bigint,FacturaVentaId bigint,SucursalId bigint,FechaContable date,Total decimal(18,2),AnticipoAplicado decimal(18,2),Cuotas int,SaldoPendiente decimal(18,2),Vencimiento date,ZeusEstado varchar(20));
            CREATE TABLE #CSFacturaLinea(EmpresaId bigint,FacturaVentaLineaId bigint,FacturaVentaId bigint,ArticuloId bigint,BodegaId bigint,Cantidad decimal(20,6),Base decimal(18,2),Costo decimal(18,2),PrecioConIva decimal(18,2),UnidadesJson nvarchar(max));
            CREATE TABLE #CSMovimiento(EmpresaId bigint,MovimientoInventarioId bigint,TipoDocumentoOrigen varchar(40),DocumentoLineaOrigenId bigint,DocumentoOrigenId bigint,BodegaId bigint);
            CREATE TABLE #CSDevolucion(EmpresaId bigint,DevolucionVentaId bigint,Estado varchar(15),FechaContable date);
            CREATE TABLE #CSDevolucionLinea(EmpresaId bigint,DevolucionVentaLineaId bigint,DevolucionVentaId bigint,MovimientoSalidaOriginalId bigint,ArticuloId bigint,CantidadBase decimal(20,6));
            INSERT #CSEmpresa VALUES(1,'COP'),(2,'COP');
            INSERT #CSSucursal VALUES(1,11,'01',N'Punto histórico'),(1,12,'02',N'Punto bodega'),(1,13,'03',N'Tercer punto'),(2,201,'01',N'Otra empresa');
            INSERT #CSBodega VALUES(1,101,12),(1,102,11),(1,103,NULL),(1,104,13),(2,201,201);
            INSERT #CSUnidad VALUES(1,1,'UND'),(2,201,'UND');
            INSERT #CSMarca VALUES(1,1,N'Honda'),(1,2,N'Samsung'),(2,201,N'Honda');
            INSERT #CSArticulo VALUES(1,1,'REF-1',N'Moto prueba','MOTO',1,1,1),(1,2,'REF-2',N'Nevera prueba','ELECTRO',NULL,1,1),
              (1,3,'SERV',N'Servicio excluido','OTRO',NULL,1,0),(1,4,'REP',N'Repuesto costo cero','REPUESTO',NULL,1,1),
              (1,5,'USD',N'Mercancía otra moneda','OTRO',NULL,1,1),(1,6,'SIN-PUNTO',N'Artículo sin sucursal','SIN_CLASIFICAR',NULL,1,1),
              (2,201,'REF-1',N'Artículo otra empresa','MOTO',201,201,1);
            INSERT #CSReconocida VALUES(1,'REF-2',N'Nevera prueba',N'Samsung');
            INSERT #CSDocumento VALUES(1,1,'CREDITO','CONTABILIZADO','FACTURA','COP'),(1,2,'CONTADO','CONTABILIZADO','DOCUMENTO_SOPORTE','COP'),
              (1,3,'CREDITO','REVERTIDO','FACTURA','COP'),(1,4,'CREDITO','CONTABILIZADO','FACTURA','USD'),
              (1,5,'CONTADO','CONTABILIZADO','FACTURA','COP'),(1,6,'CONTADO','VALIDADO','FACTURA','COP'),
              (2,201,'CREDITO','CONTABILIZADO','FACTURA','COP');
            INSERT #CSDocumentoLinea VALUES(1,201,1,1,'INVENTARIO',2,200,210,0,0,38),
              (1,202,1,3,'SERVICIO_GASTO',1,777,777,0,0,0),(1,203,2,2,'INVENTARIO',3,33.3333,30,0,0,6.3333),
              (1,204,3,1,'INVENTARIO',5,500,500,0,0,95),(1,205,4,5,'INVENTARIO',2,50,50,0,0,0),
              (1,206,5,6,'INVENTARIO',1,7,7,0,0,1.33),(1,207,6,2,'INVENTARIO',1,999,999,0,0,0),
              (2,201,201,201,'INVENTARIO',1,777,777,0,0,0);
            INSERT #CSRecepcion VALUES(1,401,1,101,11,'CONTABILIZADA','2026-03-01'),(1,402,2,102,NULL,'CONTABILIZADA','2026-03-02'),
              (1,403,3,101,11,'REVERTIDA','2026-03-03'),(1,404,4,102,11,'CONTABILIZADA','2026-03-04'),
              (1,405,5,103,NULL,'CONTABILIZADA','2026-03-05'),(1,406,6,102,11,'CONTABILIZADA','2026-03-06'),
              (1,407,NULL,102,11,'CONTABILIZADA','2026-03-07'),(2,201,201,201,201,'CONTABILIZADA','2026-03-01');
            INSERT #CSRecepcionLinea VALUES(1,301,401,201,1,NULL,2,20),(1,303,402,203,2,NULL,3,3),(1,304,403,204,1,NULL,5,50),
              (1,305,404,205,5,NULL,2,2),(1,306,405,206,6,NULL,1,1),(1,307,406,207,2,NULL,1,1),
              (1,308,407,NULL,2,NULL,2,2),(2,201,201,201,201,NULL,1,1);
            -- Las cuotas/vencimiento actuales contradicen la modalidad de origen y no deben gobernarla.
            INSERT #CSFactura VALUES(1,501,11,'2026-03-01',1000,1000,12,0,'2027-03-01','CONTABILIZADO'),
              (1,502,11,'2026-03-02',900,0,1,0,'2026-03-02','RECHAZADO'),
              (1,503,12,'2026-02-01',400,0,1,400,'2026-02-01','CONTABILIZADO'),
              (1,504,11,'2026-03-04',500,0,1,500,'2026-03-04','CONTABILIZADO'),
              (1,505,11,'2026-03-05',10,0,1,10,'2026-03-05','PENDIENTE'),
              (2,201,201,'2026-03-01',900,900,1,0,'2026-03-01','CONTABILIZADO');
            INSERT #CSFacturaLinea VALUES(1,101,501,1,101,2,300,120,178.50,N'[11,12]'),
              (1,102,502,1,101,1,90,60,107.10,N'[13]'),(1,103,503,2,102,4,400,200,119,N'[21,22,23,24]'),
              (1,104,504,3,102,5,500,0,100,NULL),(1,105,505,4,102,1,10,0,10,NULL),
              (2,201,201,201,201,9,900,450,100,NULL);
            INSERT #CSMovimiento VALUES(1,601,'FACTURA_VENTA',101,501,101),(1,602,'FACTURA_VENTA',103,503,102),(1,603,'SALIDA_MANUAL',999,999,103);
            INSERT #CSDevolucion VALUES(1,701,'CONTABILIZADA','2026-03-10'),(1,702,'CONTABILIZADA','2026-03-11'),
              (1,703,'CONTABILIZADA','2026-03-12'),(1,704,'CANCELADA','2026-03-13'),(1,705,'CONTABILIZADA','2026-02-20');
            INSERT #CSDevolucionLinea VALUES(1,801,701,601,1,1),(1,802,702,602,2,2),(1,803,703,603,4,1),
              (1,804,704,601,1,10),(1,805,705,602,2,1);
            """;
        await setup.ExecuteNonQueryAsync();
        var sql=((string)typeof(CommercialStatisticsReport).GetField("QuerySql",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!)
            .Replace("inv.fn_MarcaPorReferenciaDescripcion(@E,a.Codigo,a.Descripcion)","(SELECT Marca FROM #CSReconocida WHERE EmpresaId=@E AND Codigo=a.Codigo AND Descripcion=a.Descripcion)",StringComparison.Ordinal)
            .Replace("comp.DocumentoProveedorLinea","#CSDocumentoLinea",StringComparison.Ordinal).Replace("comp.DocumentoProveedor","#CSDocumento",StringComparison.Ordinal)
            .Replace("inv.RecepcionMercanciaLinea","#CSRecepcionLinea",StringComparison.Ordinal).Replace("inv.RecepcionMercancia","#CSRecepcion",StringComparison.Ordinal)
            .Replace("ven.FacturaVentaLinea","#CSFacturaLinea",StringComparison.Ordinal).Replace("ven.FacturaVenta","#CSFactura",StringComparison.Ordinal)
            .Replace("inv.DevolucionVentaLinea","#CSDevolucionLinea",StringComparison.Ordinal).Replace("inv.DevolucionVenta","#CSDevolucion",StringComparison.Ordinal)
            .Replace("inv.MovimientoInventario","#CSMovimiento",StringComparison.Ordinal).Replace("inv.Articulo","#CSArticulo",StringComparison.Ordinal)
            .Replace("inv.UnidadMedida","#CSUnidad",StringComparison.Ordinal).Replace("inv.Bodega","#CSBodega",StringComparison.Ordinal)
            .Replace("inv.vPuntoVentaBodega","#CSPunto",StringComparison.Ordinal)
            .Replace("inv.Marca","#CSMarca",StringComparison.Ordinal).Replace("core.Sucursal","#CSSucursal",StringComparison.Ordinal).Replace("core.Empresa","#CSEmpresa",StringComparison.Ordinal);
        DataSet Query(long company=1,long? point=null,string type="",long? brand=null,string payment="",string search="",int page=1,int size=50,bool export=true)
        {
            using var command=connection.CreateCommand();command.CommandText=sql;
            command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;command.Parameters.Add("@Desde",SqlDbType.Date).Value=new DateTime(2026,3,1);command.Parameters.Add("@Hasta",SqlDbType.Date).Value=new DateTime(2026,3,31);
            command.Parameters.Add("@Sucursal",SqlDbType.BigInt).Value=(object?)point??DBNull.Value;command.Parameters.Add("@Marca",SqlDbType.BigInt).Value=(object?)brand??DBNull.Value;
            command.Parameters.Add("@Tipo",SqlDbType.VarChar,20).Value=type;command.Parameters.Add("@Modalidad",SqlDbType.VarChar,12).Value=payment;
            command.Parameters.Add("@Q",SqlDbType.NVarChar,400).Value=search.Replace("[","[[]",StringComparison.Ordinal).Replace("%","[%]",StringComparison.Ordinal).Replace("_","[_]",StringComparison.Ordinal);
            command.Parameters.Add("@Pagina",SqlDbType.Int).Value=page;command.Parameters.Add("@Tamano",SqlDbType.Int).Value=size;command.Parameters.Add("@Exportar",SqlDbType.Bit).Value=export;command.Parameters.Add("@Limite",SqlDbType.Int).Value=50000;
            using var adapter=new SqlDataAdapter(command);var data=new DataSet();adapter.Fill(data);return data;
        }
        static IEnumerable<DataRow> Rows(DataSet data)=>data.Tables[3].Rows.Cast<DataRow>();
        static void Summary(DataSet data,decimal buyUnits,decimal purchases,decimal saleUnits,decimal sales,decimal cost,decimal returns)
        {
            var expected=new[]{buyUnits,purchases,saleUnits,sales,cost,returns};var summary=data.Tables[0].Rows[0];
            foreach(var i in Enumerable.Range(0,6))
            {
                if((decimal)summary[i]!=expected[i]||Rows(data).Sum(r=>(decimal)r[10+i])!=expected[i]
                    ||data.Tables[1].Rows.Cast<DataRow>().Sum(r=>(decimal)r[3+i])!=expected[i]
                    ||data.Tables[2].Rows.Cast<DataRow>().Sum(r=>(decimal)r[1+i])!=expected[i])
                    throw new Exception("El estadístico comercial no conserva importes/unidades entre detalle, modalidades y puntos de venta.");
            }
        }
        using var whole=Query();Summary(whole,24m,240.3333m,4m,400m,180m,4m);
        var quality=whole.Tables[0].Rows[0];
        if(Convert.ToInt64(quality[6])!=1||Convert.ToInt64(quality[7])!=3||Convert.ToInt64(quality[8])!=1||Convert.ToInt64(quality[9])!=2)
            throw new Exception("El estadístico no informa costo cero, compras incompletas, devoluciones sin factura o ausencia de punto.");
        if(Rows(whole).Any(r=>(long)r[3]==3))throw new Exception("El documento mixto incorporó servicios o sus cantidades como mercancía.");
        using(var item=Query(search:"REF-1"))
        {
            Summary(item,20m,200m,3m,390m,180m,1m);
            if(Rows(item).Any(r=>(long)r[0]!=11))throw new Exception("Se perdió el punto histórico de una bodega sin vínculo con Zeus.");
            var measures=new CommercialMeasures(20m,200m,3m,390m,180m,1m);
            if(measures.PrecioCompraSinIva!=10m||measures.PrecioVentaSinIva!=130m||measures.Utilidad!=210m||measures.Margen!=53.8462m||measures.Rentabilidad!=116.6667m)
                throw new Exception("Precios, margen o rentabilidad promedian porcentajes en vez de ponderar sus importes.");
        }
        using(var cash=Query(payment:"CONTADO"))Summary(cash,4m,40.3333m,2m,300m,120m,1m);
        using(var credit=Query(payment:"CREDITO"))Summary(credit,20m,200m,2m,100m,60m,2m);
        using(var undefined=Query(payment:"SIN_DEFINIR"))Summary(undefined,0m,0m,0m,0m,0m,1m);
        using(var point=Query(point:12))Summary(point,0m,0m,0m,0m,0m,2m);
        using(var missing=Query(point:-1))Summary(missing,1m,7m,0m,0m,0m,1m);
        using(var brand=Query(brand:2))Summary(brand,3m,33.3333m,0m,0m,0m,2m);
        using(var typed=Query(type:"REPUESTO"))Summary(typed,0m,0m,1m,10m,0m,1m);
        using(var other=Query(company:2))Summary(other,1m,777m,9m,900m,450m,0m);
        using(var foreignPoint=Query(point:201))Summary(foreignPoint,0m,0m,0m,0m,0m,0m);
        using(var foreignBrand=Query(brand:201))Summary(foreignBrand,0m,0m,0m,0m,0m,0m);
        using var first=Query(page:1,size:2,export:false);using var second=Query(page:2,size:2,export:false);using var last=Query(page:999,size:2,export:false);
        if(Rows(first).Count()!=2||Rows(second).Count()!=2||Rows(last).Count()!=1||Convert.ToInt32(last.Tables[0].Rows[0][11])!=4)
            throw new Exception("La paginación del estadístico no respeta la última página.");
        if(Rows(first).Concat(Rows(second)).Select(r=>$"{r[0]}|{r[3]}|{r[9]}").Distinct().Count()!=4)
            throw new Exception("Las páginas del estadístico se superponen.");
        setup.CommandText="""
            INSERT #CSPunto VALUES(1,101,12,N'Z-01',N'Bodega Norte'),(1,102,11,N'Z-02',N'Bodega Sur'),
              (1,104,13,N'Z-04',N'Bodega Centro'),(2,101,201,N'Z-01',N'Otra empresa');
            INSERT #CSArticulo VALUES(1,7,'RESIDUO',N'Reparto en tres puntos','OTRO',NULL,1,1);
            INSERT #CSDocumento VALUES(1,7,'CONTADO','CONTABILIZADO','FACTURA','COP');
            INSERT #CSDocumentoLinea VALUES(1,208,7,7,'INVENTARIO',3,1,1,0,0,0);
            INSERT #CSRecepcion VALUES(1,408,7,101,11,'CONTABILIZADA','2026-03-20');
            INSERT #CSRecepcionLinea VALUES(1,309,408,208,7,101,1,1),(1,310,408,208,7,102,1,1),(1,311,408,208,7,104,1,1);
            """;
        await setup.ExecuteNonQueryAsync();
        using(var mapped=Query(point:12,search:"REF-1"))
        {
            Summary(mapped,20m,200m,3m,390m,180m,1m);
            if(Rows(mapped).Any(row=>(string)row[1]!="Z-01"||(string)row[2]!="Bodega Norte"))
                throw new Exception("Compras, ventas y devoluciones no usan la bodega de Zeus de la línea.");
        }
        using(var previous=Query(point:11,search:"REF-1"))Summary(previous,0m,0m,0m,0m,0m,0m);
        using(var allocation=Query(search:"RESIDUO"))
        {
            Summary(allocation,3m,1m,0m,0m,0m,0m);
            if(Rows(allocation).Count()!=3||Rows(allocation).Sum(r=>(decimal)r[11])!=1m)
                throw new Exception("La división de una línea comprada entre tres puntos perdió el residuo.");
        }
        using(var allocationPoint=Query(point:12,search:"RESIDUO"))Summary(allocationPoint,1m,0.3334m,0m,0m,0m,0m);
        using(var allocationPoint=Query(point:11,search:"RESIDUO"))Summary(allocationPoint,1m,0.3333m,0m,0m,0m,0m);
        using(var allocationPoint=Query(point:13,search:"RESIDUO"))Summary(allocationPoint,1m,0.3333m,0m,0m,0m,0m);
        Console.WriteLine("Estadístico Nexo: costo histórico, contado/crédito original, devoluciones separadas, TotalNeto, conversión, prorrateo por bodega, ponderaciones, filtros y tenant correctos.");
    }
}
