using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Accounting;
using NexoERP.Api.Inventory;

var count=0;
void Check(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("OK: "+message);count++;}
foreach(var invalid in new Action[]{
    ()=>WeeklyNexoReport.Validate(new(2026,4,1),new(2026,3,1),[]),
    ()=>WeeklyNexoReport.Validate(new(2024,1,1),new(2026,3,1),[]),
    ()=>WeeklyNexoReport.Validate(new(2026,3,1),new(2026,3,31),[new(2026,4,1)])})
{try{invalid();throw new Exception("Aceptó filtros inválidos.");}catch(ArgumentException){Check(true,"Período/corte no válido rechazado");}}
WeeklyNexoReport.Validate(new(2026,3,1),new(2026,3,31),[new(2026,3,1),new(2026,3,31)]);

var cs=Environment.GetEnvironmentVariable("NEXO_WEEKLY_TEST_CONNECTION")
    ?? @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True";
await using var connection=new SqlConnection(cs);await connection.OpenAsync();
await using(var setup=connection.CreateCommand())
{
    setup.CommandText="""
        CREATE TABLE #WNEmpresa(EmpresaId bigint,MonedaFuncional char(3));
        CREATE TABLE #WNSucursal(EmpresaId bigint,SucursalId bigint,Codigo nvarchar(30),Nombre nvarchar(120));
        CREATE TABLE #WNBodega(EmpresaId bigint,BodegaId bigint,SucursalId bigint NULL);
        CREATE TABLE #WNPunto(EmpresaId bigint,BodegaId bigint,SucursalId bigint,Codigo nvarchar(30),Nombre nvarchar(120));
        CREATE TABLE #WNArticulo(EmpresaId bigint,ArticuloId bigint,TipoInventario varchar(20),ManejaInventario bit);
        CREATE TABLE #WNMovimiento(EmpresaId bigint,MovimientoInventarioId bigint,FechaContable date,ArticuloId bigint,BodegaId bigint,
          CantidadEntrada decimal(20,6),CantidadSalida decimal(20,6),ValorTotalAnterior decimal(20,4),ValorTotalPosterior decimal(20,4),
          TipoDocumentoOrigen varchar(40),DocumentoOrigenId bigint,DocumentoLineaOrigenId bigint);
        CREATE TABLE #WNReversion(EmpresaId bigint,ReversionMovimientoInventarioId bigint,MovimientoOriginalId bigint,MovimientoReversionId bigint,Estado varchar(20));
        CREATE TABLE #WNFactura(EmpresaId bigint,FacturaVentaId bigint,SucursalId bigint,Total decimal(18,2),AnticipoAplicado decimal(18,2),SaldoPendiente decimal(18,2),Cuotas int);
        CREATE TABLE #WNFacturaLinea(EmpresaId bigint,FacturaVentaLineaId bigint,FacturaVentaId bigint,ArticuloId bigint,Cantidad decimal(20,6),Base decimal(18,2),Iva decimal(18,2));
        CREATE TABLE #WNRecepcion(EmpresaId bigint,RecepcionMercanciaId bigint,DocumentoProveedorId bigint,SucursalId bigint NULL,Estado varchar(20));
        CREATE TABLE #WNRecepcionLinea(EmpresaId bigint,RecepcionMercanciaLineaId bigint,RecepcionMercanciaId bigint,DocumentoProveedorLineaId bigint,ArticuloId bigint,CantidadDocumento decimal(20,6),CantidadBase decimal(20,6));
        CREATE TABLE #WNDocumento(EmpresaId bigint,DocumentoProveedorId bigint,CondicionPago varchar(12),Moneda char(3));
        CREATE TABLE #WNDocumentoLinea(EmpresaId bigint,DocumentoProveedorLineaId bigint,DocumentoProveedorId bigint,ArticuloId bigint,Clasificacion varchar(25),Cantidad decimal(20,6),TotalNeto decimal(20,4),Impuesto decimal(20,4));
        CREATE TABLE #WNDevolucionVenta(EmpresaId bigint,DevolucionVentaLineaId bigint,DevolucionVentaId bigint,ArticuloId bigint,MovimientoSalidaOriginalId bigint);
        CREATE TABLE #WNDevolucionCompra(EmpresaId bigint,DevolucionProveedorLineaId bigint,DevolucionProveedorId bigint,ArticuloId bigint,RecepcionMercanciaLineaId bigint);
        INSERT #WNEmpresa VALUES(1,'COP'),(2,'USD');
        INSERT #WNSucursal VALUES(1,11,'01',N'Sucursal factura histórica'),(1,12,'02',N'Sucursal bodega actual'),(1,13,'03',N'Destino traslado'),(2,11,'99',N'Otra empresa');
        INSERT #WNBodega VALUES(1,101,12),(1,102,13),(1,103,NULL),(2,101,11);
        INSERT #WNPunto VALUES(2,101,11,N'Z-01',N'Otra empresa');
        INSERT #WNArticulo VALUES(1,1,'MOTO',1),(1,2,'ELECTRO',1),(1,3,'SIN_CLASIFICAR',1),(1,4,'OTRO',0),(2,1,'MOTO',1);
        INSERT #WNFactura VALUES(1,501,11,1190,1190,999,12),(1,502,11,595,0,0,1),(2,501,11,99999,0,0,12);
        INSERT #WNFacturaLinea VALUES(1,601,501,2,2,1000,190),(1,602,502,1,1,500,95),(2,601,501,1,1,99999,0);
        INSERT #WNRecepcion VALUES(1,201,101,11,'REVERTIDA'),(2,201,101,11,'CONTABILIZADA');
        INSERT #WNRecepcionLinea VALUES(1,301,201,401,1,2,2),(2,301,201,401,1,1,1);
        INSERT #WNDocumento VALUES(1,101,'CREDITO','COP'),(2,101,'CREDITO','USD');
        INSERT #WNDocumentoLinea VALUES(1,401,101,1,'INVENTARIO',2,200,38),(2,401,101,1,'INVENTARIO',1,88888,0);
        INSERT #WNDevolucionVenta VALUES(1,801,701,2,4);
        INSERT #WNDevolucionCompra VALUES(1,802,702,1,301);
        INSERT #WNMovimiento VALUES
          (1,1,'20260101',1,101,10,0,0,1000,'AJUSTE_MANUAL',1,1),
          (1,2,'20260101',2,101,4,0,0,2000,'AJUSTE_MANUAL',2,2),
          (1,3,'20260301',1,101,2,0,1000,1200,'RECEPCION_MERCANCIA',201,301),
          (1,4,'20260302',2,101,0,2,2000,1000,'FACTURA_VENTA',501,601),
          (1,5,'20260303',1,101,0,1,1200,1100,'FACTURA_VENTA',502,602),
          (1,6,'20260304',2,101,1,0,1000,1500,'DEVOLUCION_VENTA',701,801),
          (1,7,'20260305',1,101,0,1,1100,1000,'DEVOLUCION_PROVEEDOR',702,802),
          (1,8,'20260306',1,101,0,2,1000,800,'REVERSA_MOVIMIENTO',901,NULL),
          (1,9,'20260307',1,101,0,1,800,700,'TRASLADO',10,10),
          (1,10,'20260307',1,102,1,0,0,100,'TRASLADO',10,10),
          (1,11,'20260308',1,101,0,0,700,750,'COSTO_ADICIONAL',11,11),
          (1,12,'20260401',1,101,0,3,750,450,'FACTURA_VENTA',502,602),
          (1,13,'20260309',3,103,1,0,0,0,'RECEPCION_MERCANCIA',999,999),
          (1,14,'20260310',2,101,0,1,1500,1000,'SALIDA_MANUAL',14,14),
          (1,15,'20260311',3,103,0,1,0,0,'FACTURA_VENTA',999,999),
          (2,3,'20260301',1,101,1,0,0,88888,'RECEPCION_MERCANCIA',201,301);
        INSERT #WNReversion VALUES(1,901,3,8,'CONTABILIZADA');
        """;
    await setup.ExecuteNonQueryAsync();
}
var sql=(string)typeof(WeeklyNexoReport).GetField("QuerySql",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!;
foreach(var pair in new Dictionary<string,string>{
    ["inv.ReversionMovimientoInventario"]="#WNReversion",["inv.MovimientoInventario"]="#WNMovimiento",
    ["inv.DevolucionVentaLinea"]="#WNDevolucionVenta",["inv.DevolucionProveedorLinea"]="#WNDevolucionCompra",
    ["ven.FacturaVentaLinea"]="#WNFacturaLinea",["ven.FacturaVenta"]="#WNFactura",
    ["inv.RecepcionMercanciaLinea"]="#WNRecepcionLinea",["inv.RecepcionMercancia"]="#WNRecepcion",
    ["comp.DocumentoProveedorLinea"]="#WNDocumentoLinea",["comp.DocumentoProveedor"]="#WNDocumento",
    ["inv.Articulo"]="#WNArticulo",["inv.Bodega"]="#WNBodega",["inv.vPuntoVentaBodega"]="#WNPunto",
    ["core.Sucursal"]="#WNSucursal",["core.Empresa"]="#WNEmpresa"})
    sql=sql.Replace(pair.Key,pair.Value,StringComparison.Ordinal);
DataSet Query(long company=1)
{
    using var command=connection.CreateCommand();command.CommandText=sql;
    command.Parameters.Add("@E",SqlDbType.BigInt).Value=company;
    command.Parameters.Add("@Desde",SqlDbType.Date).Value=new DateTime(2026,3,1);
    command.Parameters.Add("@Hasta",SqlDbType.Date).Value=new DateTime(2026,3,31);
    command.Parameters.Add("@Cortes",SqlDbType.NVarChar,-1).Value="[\"2026-03-01\",\"2026-03-31\"]";
    using var adapter=new SqlDataAdapter(command);var result=new DataSet();adapter.Fill(result);return result;
}
var result=Query();
var flows=result.Tables[1].Rows.Cast<DataRow>().ToArray();
var stock=result.Tables[2].Rows.Cast<DataRow>().ToArray();
DataRow Flow(string type,string category)=>flows.Single(row=>(string)row[6]==type&&(string)row[4]==category);
DataRow Stock(int day,long branch,string category)=>stock.Single(row=>((DateTime)row[0]).Day==day&&(long)row[1]==branch&&(string)row[4]==category);
Check(result.Tables[0].Rows[0][0].ToString()=="COP","Moneda funcional de la empresa");
var purchase=Flow("COMPRA","MOTO");
Check((long)purchase[1]==11L&&(decimal)purchase[7]==2&&(decimal)purchase[8]==200&&(decimal)purchase[9]==238,
    "Compra sin vínculo conserva punto histórico, unidades y valores incluso con recepción revertida hoy");
Check(((DateTime)purchase[0]).DayOfWeek==DayOfWeek.Sunday,"Domingos conservados para que el agregador aplique su calendario");
var cash=Flow("VENTA","ELECTRO");
Check((string)cash[5]=="CONTADO"&&(long)cash[1]==11L&&(decimal)cash[7]==2&&(decimal)cash[8]==1000&&(decimal)cash[9]==1190,
    "Venta electro usa base e IVA persistidos y contado de origen sin mirar saldo ni cuotas actuales");
Check((string)Flow("VENTA","MOTO")[5]=="CREDITO","Venta ya pagada conserva crédito de origen");
Check((decimal)Flow("DEVOLUCION_VENTA","ELECTRO")[7]==1&&(decimal)Flow("DEVOLUCION_VENTA","ELECTRO")[8]==500
    &&(decimal)Flow("VENTA","ELECTRO")[7]==2,"Devolución usa fecha propia y valores proporcionales sin borrar o netear la venta");
Check((decimal)Flow("DEVOLUCION_COMPRA","MOTO")[8]==100&&(decimal)Flow("REVERSION_COMPRA","MOTO")[7]==2
    &&(decimal)purchase[7]==2,"Devolución y reversión de compra se conservan como eventos separados");
Check((decimal)Stock(1,12,"MOTO")[5]==12&&(decimal)Stock(1,12,"MOTO")[6]==1200,
    "Corte pasado reconstruye entradas previas y del día sin salidas posteriores");
Check((decimal)Stock(31,12,"MOTO")[5]==7&&(decimal)Stock(31,12,"MOTO")[6]==750
    &&(decimal)Stock(31,13,"MOTO")[5]==1&&(decimal)Stock(31,13,"MOTO")[6]==100,
    "Stock final incluye traslado y ajuste de costo sin cantidades, excluyendo venta futura");
Check((decimal)Stock(31,12,"ELECTRO")[5]==2&&(decimal)Stock(31,12,"ELECTRO")[6]==1000,
    "Stock respeta salida manual y devolución física además de ventas");
Check(Flow("COMPRA","SIN_CLASIFICAR")[8] is DBNull&&Flow("VENTA","SIN_CLASIFICAR")[9] is DBNull,
    "Origen no enlazado conserva unidades y reporta importe desconocido sin inventar cero");
Check((long)result.Tables[3].Rows[0][0]==2L&&(long)result.Tables[3].Rows[0][1]==2L&&(long)result.Tables[3].Rows[0][2]==2L,
    "Calidad identifica valores faltantes, ausencia de sucursal y categoría sin clasificar");
Check(flows.All(row=>(string)row[3]!="Otra empresa")&&flows.All(row=>(decimal)row[7]<100),"Aislamiento por empresa con IDs coincidentes");
var other=Query(2);
Check(other.Tables[1].Rows.Count==1&&(decimal)other.Tables[1].Rows[0][8]==88888,"Otra empresa conserva únicamente sus movimientos y moneda");
await using(var mapped=connection.CreateCommand())
{
    mapped.CommandText="""
        INSERT #WNPunto VALUES(1,101,12,N'Z-01',N'Bodega Norte'),(1,102,13,N'Z-02',N'Bodega Sur');
        UPDATE #WNMovimiento SET CantidadEntrada=1,ValorTotalPosterior=1100 WHERE EmpresaId=1 AND MovimientoInventarioId=3;
        INSERT #WNMovimiento VALUES(1,16,'20260301',1,102,1,0,0,100,'RECEPCION_MERCANCIA',201,301);
        """;
    await mapped.ExecuteNonQueryAsync();
}
using var linked=Query();
var purchases=linked.Tables[1].Rows.Cast<DataRow>().Where(row=>(string)row[6]=="COMPRA"&&(string)row[4]=="MOTO").ToArray();
Check(purchases.Select(row=>(string)row[2]).Order().SequenceEqual(["Z-01","Z-02"])&&purchases.All(row=>(decimal)row[7]==1&&(decimal)row[8]==100),
    "Compra con cabecera única asigna las unidades y el valor de cada movimiento a su propia bodega");
Check(linked.Tables[1].Rows.Cast<DataRow>().Any(row=>(string)row[6]=="VENTA"&&(string)row[3]=="Bodega Norte")&&
    linked.Tables[2].Rows.Cast<DataRow>().Any(row=>(string)row[3]=="Bodega Sur"),"Ventas y existencias muestran nombres externos");
await using(var setup=connection.CreateCommand())
{
    setup.CommandText="""
        ALTER TABLE #WNFactura ADD FechaContable date;
        ALTER TABLE #WNRecepcion ADD FechaContable date;
        ALTER TABLE #WNPunto ADD Activa bit NOT NULL DEFAULT 1;
        CREATE TABLE #WNConfig(EmpresaId bigint,Correspondencias nvarchar(max));
        CREATE TABLE #WNPeriodo(EmpresaId bigint,Tipo char(1),Fecha date,Domingos bit,Valores nvarchar(max));
        INSERT #WNSucursal VALUES (1,14,N'04',N'Centro'),(1,15,N'05',N'Meta'),(1,16,N'06',N'Captura'),
            (1,17,N'07',N'Sin uso'),(1,18,N'08',N'Nueva');
        INSERT #WNConfig VALUES (1,N'{"centros":[{"codigo":"CC1","puntoId":14}]}'),(2,N'{"centros":[{"codigo":"CC2","puntoId":17}]}');
        INSERT #WNPeriodo VALUES (1,'M','20260301',1,N'[{"puntoId":15}]'),(1,'C','20260331',1,N'[{"puntoId":16}]'),
            (1,'C','20260330',1,N'[{"puntoId":17}]');
        """;
    await setup.ExecuteNonQueryAsync();
    setup.CommandText="""
        UPDATE #WNPunto SET Activa=0 WHERE EmpresaId=1 AND BodegaId=102;
        INSERT #WNPunto VALUES (1,108,18,N'Z-08',N'Nueva de Zeus',1);
        """;
    await setup.ExecuteNonQueryAsync();
}
await using(var points=connection.CreateCommand())
{
    var pointSql=(string)typeof(WeeklyReportConfiguration).GetField("PointsSql",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!;
    foreach(var pair in new Dictionary<string,string>{
        ["core.InformeSemanalEmpresa"]="#WNConfig",["core.InformeSemanalPeriodo"]="#WNPeriodo",
        ["core.Sucursal"]="#WNSucursal",["inv.vPuntoVentaBodega"]="#WNPunto",["inv.MovimientoInventario"]="#WNMovimiento",
        ["inv.Bodega"]="#WNBodega",["inv.RecepcionMercancia"]="#WNRecepcion",["ven.FacturaVenta"]="#WNFactura"})
        pointSql=pointSql.Replace(pair.Key,pair.Value,StringComparison.Ordinal);
    points.CommandText=pointSql;
    points.Parameters.AddWithValue("@EmpresaId",1L);
    points.Parameters.AddWithValue("@Domingos",true);
    points.Parameters.Add("@Mes",SqlDbType.Date).Value=new DateTime(2026,3,1);
    points.Parameters.Add("@Corte",SqlDbType.Date).Value=new DateTime(2026,3,31);
    await using var reader=await points.ExecuteReaderAsync();
    var names=new Dictionary<long,string>();
    while(await reader.ReadAsync())names.Add(reader.GetInt64(0),reader.GetString(2));
    Check(names.Keys.Order().SequenceEqual([12L,13L,14L,15L,16L,18L])&&names[18]=="Nueva de Zeus"&&names[13].Contains("histórico"),
        "Configuración conserva centros, metas, capturas y movimientos históricos, incluye bodegas activas y omite puntos sin uso");
}
Console.WriteLine($"{count} comprobaciones semanales Nexo correctas.");
