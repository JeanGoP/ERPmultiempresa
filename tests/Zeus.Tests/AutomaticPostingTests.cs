using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NexoERP.Api.Data;
using NexoERP.Api.Purchasing;
using NexoERP.Api.Zeus;

static class AutomaticPostingTests
{
    private const string Xml="""
        <Invoice xmlns="urn:test"><InvoiceLine><ID>1</ID><TaxTotal><TaxSubtotal><TaxableAmount>100</TaxableAmount><TaxAmount>19</TaxAmount><TaxCategory><Percent>19</Percent><TaxScheme><ID>01</ID><Name>IVA</Name></TaxScheme></TaxCategory></TaxSubtotal></TaxTotal></InvoiceLine><WithholdingTaxTotal><TaxSubtotal><TaxableAmount>100</TaxableAmount><TaxAmount>2.5</TaxAmount><TaxCategory><Percent>2.5</Percent><TaxScheme><ID>06</ID><Name>Retefuente</Name></TaxScheme></TaxCategory></TaxSubtotal></WithholdingTaxTotal></Invoice>
        """;
    private static string FreightInvoice(decimal taxBase=44300500m,decimal tax=8417095m)
    {
        static XElement Taxes(decimal basis,decimal amount)=>new("TaxTotal",new XElement("TaxSubtotal",
            new XElement("TaxableAmount",basis),new XElement("TaxAmount",amount),
            new XElement("TaxCategory",new XElement("Percent",19),new XElement("TaxScheme",new XElement("ID","01")))));
        return new XElement("Invoice",Taxes(taxBase,tax),Enumerable.Range(1,6).Select(number=>
            new XElement("InvoiceLine",new XElement("ID",number),number==6?Taxes(438620,83338):Taxes(8772378,1666752))))
            .ToString(SaveOptions.DisableFormatting);
    }

    private static void FreightUnit(Action<bool,string> check)
    {
        var settings=new ZeusSettings(true,"serv-test","cont-test","12","02","LOCAL","nexo-qa","FC",
            [new("PROVEEDOR","2205")],[new(10,"891410137","891410137")]);
        var source=new ZeusSource(69,10,"191107716",new(2026,10,7),new(2026,10,7),new(2026,11,6),
            52717605,8417095,0,Enumerable.Range(1,5).Select(_=>new ZeusSourceLine(50,8772378,22,"143501001","2408")).ToArray(),
            Flete:438620);
        var lines=Enumerable.Range(1,6).ToDictionary(number=>number,
            number=>number==6?(438620m,83338m,(long?)null):(8772378m,1666752m,(long?)22));
        var preview=ZeusXmlTaxes.ParseFreightReceipt(FreightInvoice(),lines,source.Impuestos,0);
        check(preview.Impuestos.Single()==new ZeusTax("IVA",19,44300500,8417095),
            "El XML de la factura 191107716 demuestra el redondeo de tres pesos sin ajustar el IVA declarado");
        var journal=ZeusJournal.Build(settings,source,preview);
        var xml=XElement.Parse(ZeusXml.Build(journal,Guid.NewGuid()));
        check(journal.Movimientos.Count(m=>m.Regla.Concepto=="INVENTARIO")==5
            &&journal.Movimientos.Single(m=>m.Regla.Concepto=="FLETE") is {Regla.Cuenta:"143501001",Valor:438620,BodegaId:22}
            &&journal.Movimientos.Count(m=>m.Regla.Concepto=="PROVEEDOR")==1
            &&journal.Movimientos.Sum(m=>m.Valor)==0&&journal.Movimientos[^1].Valor==-52717605
            &&xml.Name=="ZEUS_SQL",
            "La factura genera un solo comprobante por el total original con el flete como mayor valor de inventario");
        var inventory=new ZeusAccount("INVENTARIO","143501001",ArticuloId:50,CentroCosto:"CC1",Auxiliar:"A1",Item:"I1");
        var withDimensions=ZeusJournal.Build(settings with{Cuentas=[..settings.Cuentas,inventory,new("FLETE","514599")]},
            source with{Lineas=source.Lineas.Select(line=>line with{CuentaInventario=null}).ToArray()},preview);
        check(withDimensions.Movimientos.Single(m=>m.Regla.Concepto=="FLETE").Regla
            ==inventory with{Concepto="FLETE",ArticuloId=null},
            "El flete conserva las dimensiones de inventario en presencia de una regla de flete histórica");
        var shipped=JsonSerializer.Deserialize<ZeusSnapshot>(JsonSerializer.Serialize(journal))!;
        check(ZeusRepository.Fingerprint(shipped)==ZeusRepository.Fingerprint(journal)
            &&!JsonSerializer.SerializeToElement(source with{Flete=0}).TryGetProperty("Flete",out _),
            "El flete persiste en la huella de aprobación sin modificar el contrato de comprobantes anteriores");
        foreach(var action in new Action[]{
            ()=>ZeusXmlTaxes.ParseFreightReceipt(FreightInvoice(44300495,8417094),lines,8417094,0),
            ()=>ZeusXmlTaxes.ParseFreightReceipt(FreightInvoice(),lines.Where(pair=>pair.Key!=1).ToDictionary(),8417095,0),
            ()=>ZeusJournal.Build(settings,source with{Lineas=[..source.Lineas[..4],source.Lineas[^1] with{CuentaInventario="143501002"}]},preview),
            ()=>ZeusJournal.Build(settings,source with{Lineas=[..source.Lineas[..4],source.Lineas[^1] with{BodegaId=23,CuentaIvaCompras="240899"}]},preview)})
        {
            try{action();throw new InvalidOperationException("Aceptó contabilizar un flete sin soporte inequívoco.");}
            catch(ArgumentException){check(true,"El flete o el ajuste fiscal sin soporte contable suficiente queda por revisar");}
        }
    }
    public static void Unit(Action<bool,string> check)
    {
        var map=new Dictionary<string,long?>{{"1",2}};
        var parsed=ZeusXmlTaxes.Parse(Xml,map,2.5m);
        check(parsed.Impuestos.Single()==new ZeusTax("IVA",19,100,19,2),"Impuesto XML conserva concepto, tarifa, base, valor y bodega de línea");
        check(parsed.Retenciones.Single()==new ZeusTax("RETEFUENTE",2.5m,100,2.5m),"Retención XML se obtiene sin recaptura");
        check(ZeusXmlTaxes.Parse("<AttachedDocument><Attachment><ExternalReference><Description><![CDATA["+Xml+"]]></Description></ExternalReference></Attachment></AttachedDocument>",map,2.5m).Impuestos.Single().Valor==19,"Contenedor AttachedDocument usa factura embebida");
        check(ZeusXmlTaxes.Parse(Xml.Replace("<Percent>19</Percent>",""),map,2.5m).Impuestos.Single().Tarifa==19,"Tarifa ausente se deriva de base y valor XML");
        check(ZeusXmlTaxes.Parse(Xml.Replace("Retefuente","Autorretención"),map,0).Retenciones.Length==0,"No envía autorretenciones XML a Zeus");
        check(ZeusXmlTaxes.Parse(Xml,map,0).Retenciones.Length==0,"Retención anulada en ERP no se reaplica desde XML");
        foreach(var action in new Action[]{()=>ZeusXmlTaxes.Parse(Xml,new Dictionary<string,long?>(),2.5m),()=>ZeusXmlTaxes.Parse(Xml,map,3),()=>ZeusXmlTaxes.Parse("<!DOCTYPE Invoice [<!ENTITY x SYSTEM 'file:///secret'>]><Invoice>&x;</Invoice>",map,0)})
        {try{action();throw new Exception("Aceptó desglose inseguro");}catch(ArgumentException){check(true,"Rechaza XML incoherente, retención ajustada sin desglose o entidades externas");}}
        FreightUnit(check);
    }
    public static async Task Sql(string cs,ZeusSettings settings,Action<bool,string> check)
    {
        await using var c=new SqlConnection(cs);await c.OpenAsync();await using var q=c.CreateCommand();
        q.CommandText="EXEC sys.sp_set_session_context @key=N'EmpresaId',@value=1;DELETE core.ZeusEnvio;UPDATE core.ZeusConfiguracion SET Configuracion=@J WHERE EmpresaId=1;UPDATE comp.DocumentoProveedor SET XmlOriginal=@Xml WHERE EmpresaId=1 AND DocumentoProveedorId=100;UPDATE inv.RecepcionMercancia SET Estado='VALIDADA' WHERE EmpresaId=1 AND RecepcionMercanciaId=20";
        q.Parameters.AddWithValue("@J",JsonSerializer.Serialize(settings));q.Parameters.AddWithValue("@Xml",Xml);await q.ExecuteNonQueryAsync();q.Parameters.Clear();
        q.CommandText="""
            CREATE PROCEDURE inv.usp_ContabilizarRecepcion @EmpresaId bigint,@RecepcionMercanciaId bigint,@UsuarioId bigint,@CorrelationId uniqueidentifier=NULL,@BodegasJson nvarchar(max)=NULL,@FechaContableSolicitada date=NULL AS
            BEGIN
              SET NOCOUNT ON; SET XACT_ABORT ON; BEGIN TRANSACTION;
              DECLARE @Existing bit=0;
              IF EXISTS(SELECT 1 FROM inv.RecepcionMercancia WHERE EmpresaId=@EmpresaId AND RecepcionMercanciaId=@RecepcionMercanciaId AND Estado='CONTABILIZADA') SET @Existing=1;
              UPDATE inv.RecepcionMercancia SET Estado='CONTABILIZADA' WHERE EmpresaId=@EmpresaId AND RecepcionMercanciaId=@RecepcionMercanciaId;
              COMMIT; SELECT @RecepcionMercanciaId,CONVERT(varchar(15),'CONTABILIZADA'),1,@Existing;
            END
            """;await q.ExecuteNonQueryAsync();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:NexoErp",cs}}).Build();
        var factory=new TenantConnectionFactory(config);var purchasing=new PurchasingRepository(factory,
            new ZeusInventoryArticleWriter(new ZeusConnectionStore(factory,config,new EphemeralDataProtectionProvider()),
                new ZeusInventoryArticleTrackingRepository(factory), NullLogger<ZeusInventoryArticleWriter>.Instance));var repo=new ZeusRepository(factory);
        var result=await purchasing.PostReceiptAsync(1,20,new(1,null),default);
        check(result.Zeus?.Estado=="PENDIENTE","Contabilizar ERP encola automáticamente Zeus en la misma acción");
        q.CommandText="SELECT Snapshot FROM core.ZeusEnvio WHERE EmpresaId=1 AND RecepcionMercanciaId=20";
        var snapshot=JsonSerializer.Deserialize<ZeusSnapshot>((string)(await q.ExecuteScalarAsync())!)!;
        check(snapshot.Movimientos.Sum(m=>m.Valor)==0&&snapshot.Movimientos.Any(m=>m.Regla.Concepto=="IVA"&&m.Valor==19),"Comprobante automático cuadra con impuestos XML");
        q.CommandText="DELETE core.ZeusEnvio;UPDATE core.ZeusConfiguracion SET Configuracion=@Routes WHERE EmpresaId=1";
        var routed=settings with{FuentesAutomaticas=[new("Norte","ENTRADA_MERCANCIA","13","01",[1],UnidadNegocio:"NORTE",TipoFactura:"FC")]};
        q.Parameters.AddWithValue("@Routes",JsonSerializer.Serialize(routed));await q.ExecuteNonQueryAsync();q.Parameters.Clear();
        check((await repo.RetryAutomaticAsync(1,20,1,default)).Estado=="PENDIENTE","Entrada usa fuente automática de su sucursal");
        q.CommandText="SELECT Snapshot FROM core.ZeusEnvio WHERE EmpresaId=1 AND RecepcionMercanciaId=20";
        var routedSnapshot=JsonSerializer.Deserialize<ZeusSnapshot>((string)(await q.ExecuteScalarAsync())!)!;
        check(routedSnapshot.Configuracion.Fuente=="13"&&routedSnapshot.Configuracion.Serie=="01"&&routedSnapshot.Configuracion.SucursalOperacion=="Norte","Fuente, serie y sucursal quedan guardadas en el comprobante");
        check(await repo.EligibleAsync(1,routedSnapshot,default),"Worker sin sesión de usuario valida la fuente congelada");
        q.CommandText="UPDATE core.ZeusEnvio SET Estado='RECHAZADO';UPDATE core.ZeusConfiguracion SET Configuracion=@Routes WHERE EmpresaId=1";
        q.Parameters.AddWithValue("@Routes",JsonSerializer.Serialize(settings));await q.ExecuteNonQueryAsync();q.Parameters.Clear();
        check((await repo.RetryAutomaticAsync(1,20,2,default)).Estado=="PENDIENTE","Otro operador puede recuperar sin cambiar la fuente original");
        q.CommandText="SELECT Snapshot FROM core.ZeusEnvio WHERE EmpresaId=1 AND RecepcionMercanciaId=20";
        var retried=JsonSerializer.Deserialize<ZeusSnapshot>((string)(await q.ExecuteScalarAsync())!)!;
        check(retried.Configuracion.Fuente=="13"&&retried.Configuracion.Serie=="01","Cambiar configuración no redirige comprobantes ya preparados");
        check(retried.Configuracion.UnidadNegocio=="NORTE"&&retried.Configuracion.TipoFactura=="FC","Reintento conserva unidad de negocio y tipo originales pese a cambios generales");
        check(await repo.EligibleAsync(1,retried,default),"Reintento con fuente original sigue siendo elegible");
        try{await repo.SaveSettingsAsync(1,1,new(1,settings with{FuentesAutomaticas=[new("Ajena","ENTRADA_MERCANCIA","14","00",[999999])]}),default);throw new Exception("Aceptó usuario ajeno");}
        catch(ArgumentException){check(true,"Configuración rechaza sucursal inexistente antes de guardar");}
        check((await purchasing.PostReceiptAsync(1,20,new(1,null),default)).YaExistia,"Repetición de botón no duplica contabilización ERP");
        q.CommandText="SELECT COUNT(*) FROM core.ZeusEnvio WHERE EmpresaId=1 AND RecepcionMercanciaId=20";check(Convert.ToInt32(await q.ExecuteScalarAsync())==1,"Una sola cola Zeus por entrada");
        q.CommandText="UPDATE core.ZeusEnvio SET Estado='INCIERTO'";await q.ExecuteNonQueryAsync();
        check((await repo.RetryAutomaticAsync(1,20,1,default)).Estado=="INCIERTO","Recuperación automática no reenvía resultados inciertos");
        try{await repo.RetryAutomaticAsync(2,20,1,default);throw new Exception("Aceptó empresa ajena");}catch(ArgumentException){check(true,"Recuperación no cruza empresas");}
        q.CommandText="UPDATE core.ZeusEnvio SET Estado='RECHAZADO';UPDATE comp.DocumentoProveedor SET XmlOriginal=NULL WHERE EmpresaId=1 AND DocumentoProveedorId=100";await q.ExecuteNonQueryAsync();
        check((await repo.RetryAutomaticAsync(1,20,1,default)).Estado=="REQUIERE_REVISION","Falta de XML queda visible sin inventar impuestos ni repetir ERP");
        q.CommandText="DELETE core.ZeusEnvio;UPDATE inv.RecepcionMercancia SET Estado='VALIDADA';UPDATE comp.DocumentoProveedor SET XmlOriginal=@Xml WHERE EmpresaId=1 AND DocumentoProveedorId=100";q.Parameters.AddWithValue("@Xml",Xml);await q.ExecuteNonQueryAsync();q.Parameters.Clear();
        try{await repo.RetryAutomaticAsync(1,20,1,default);throw new Exception("Envió borrador");}catch(ArgumentException){check(true,"Guardar borrador no genera envío contable Zeus");}
        q.CommandText="CREATE TRIGGER core.TestRejectAutomatic ON core.ZeusEnvio AFTER UPDATE AS BEGIN IF EXISTS(SELECT 1 FROM inserted WHERE Estado='PENDIENTE') THROW 51995,'Fallo de cola simulado',1; END";await q.ExecuteNonQueryAsync();
        try{await purchasing.PostReceiptAsync(1,20,new(1,null),default);throw new Exception("Confirmó cola fallida");}catch(SqlException e)when(e.Number==51995){check(true,"Fallo SQL al guardar cola revierte contabilización ERP");}
        q.CommandText="SELECT COUNT(*) FROM core.ZeusEnvio";check(Convert.ToInt32(await q.ExecuteScalarAsync())==0,"Rollback no deja trabajo Zeus huérfano");
        q.CommandText="SELECT Estado FROM inv.RecepcionMercancia WHERE RecepcionMercanciaId=20";check((string)(await q.ExecuteScalarAsync())! == "VALIDADA","Rollback conserva entrada sin contabilizar");
    }

    internal static async Task FreightSql(SqlConnection connection,string cs,Action<bool,string> check)
    {
        await using var q=connection.CreateCommand();
        var withFreight=new ZeusSettings(true,"serv-test","cont-test","12","02","LOCAL","nexo-qa","FC",
            [new("PROVEEDOR","2205")],[new(10,"891410137","891410137")]);
        var warehouse=new ZeusWarehouseAccounts("143501001","2408","2408","2408","143501001","143501001","143501001");
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:NexoErp",cs}}).Build();
        var repo=new ZeusRepository(new TenantConnectionFactory(config));
        q.CommandText="""
            EXEC('CREATE SCHEMA comp');
            ALTER TABLE core.ZeusEnvio ADD AprobadoPor bigint NULL;
            ALTER TABLE ter.Tercero ADD NumeroIdentificacion nvarchar(30),DivisionPoliticaZeus varchar(7);
            CREATE TABLE comp.DocumentoProveedor(DocumentoProveedorId bigint,EmpresaId bigint,NumeroDocumento nvarchar(50),
                FechaDocumento date,FechaVencimiento date,TotalPagar decimal(20,4),ImpuestoTotal decimal(20,4),Moneda char(3),
                CargoTotal decimal(20,4),Estado varchar(20),XmlOriginal nvarchar(max));
            CREATE TABLE comp.DocumentoProveedorLinea(DocumentoProveedorLineaId bigint,EmpresaId bigint,DocumentoProveedorId bigint,
                NumeroLinea int,ArticuloId bigint,TotalNeto decimal(20,4),Retencion decimal(20,4),Clasificacion varchar(25),
                Cargo decimal(20,4),SubtotalBruto decimal(20,4),Descuento decimal(20,4),
                Descripcion nvarchar(300),Impuesto decimal(20,4));
            CREATE TABLE inv.RecepcionMercancia(RecepcionMercanciaId bigint,EmpresaId bigint,Estado varchar(20),
                TerceroId bigint,DocumentoProveedorId bigint,FechaContable date,BodegaId bigint);
            CREATE TABLE inv.RecepcionMercanciaLinea(EmpresaId bigint,RecepcionMercanciaId bigint,DocumentoProveedorLineaId bigint,BodegaId bigint);
            CREATE TABLE core.ZeusBodegaCuenta(EmpresaId bigint,BodegaId bigint,Configuracion nvarchar(max),Servidor nvarchar(150),BaseDatos nvarchar(128));
            """;
        await q.ExecuteNonQueryAsync();
        var originalKey=Guid.NewGuid();
        q.CommandText="""
            UPDATE core.ZeusConfiguracion SET Configuracion=@Settings WHERE EmpresaId=3;
            INSERT ter.Tercero(EmpresaId,TerceroId,RazonSocial,NumeroIdentificacion,DivisionPoliticaZeus)
            VALUES(3,10,'Proveedor QA','891410137',NULL);
            INSERT core.ZeusBodegaCuenta VALUES(3,22,@Warehouse,'serv-test','cont-test');
            INSERT comp.DocumentoProveedor(DocumentoProveedorId,EmpresaId,NumeroDocumento,FechaDocumento,FechaVencimiento,
                TotalPagar,ImpuestoTotal,Moneda,CargoTotal,Estado,XmlOriginal)
            VALUES(84,3,'191107716','20261007','20261106',52717605,8417095,'COP',0,'CONTABILIZADO',@Invoice);
            INSERT inv.RecepcionMercancia(RecepcionMercanciaId,EmpresaId,Estado,TerceroId,DocumentoProveedorId,FechaContable,BodegaId)
            VALUES(69,3,'CONTABILIZADA',10,84,'20261007',22);
            INSERT comp.DocumentoProveedorLinea(DocumentoProveedorLineaId,EmpresaId,DocumentoProveedorId,NumeroLinea,ArticuloId,
                TotalNeto,Retencion,Clasificacion,Cargo,SubtotalBruto,Descuento,Descripcion,Impuesto)
            SELECT 2000+n,3,84,n,50,8772378,0,'INVENTARIO',0,8772378,0,'DR150 FI ABS',1666752
            FROM (VALUES(1),(2),(3),(4),(5)) v(n)
            UNION ALL SELECT 2006,3,84,6,NULL,438620,0,'COSTO_ADQUISICION',0,438620,0,'Manejo de Transporte',83338;
            INSERT inv.RecepcionMercanciaLinea(EmpresaId,RecepcionMercanciaId,DocumentoProveedorLineaId,BodegaId)
            SELECT 3,69,DocumentoProveedorLineaId,22
            FROM comp.DocumentoProveedorLinea WHERE EmpresaId=3 AND DocumentoProveedorId=84 AND Clasificacion='INVENTARIO';
            INSERT core.ZeusEnvio(EmpresaId,RecepcionMercanciaId,Estado,Clave,InventarioNativo)
            VALUES(3,69,'REQUIERE_REVISION',@Key,0);
            """;
        q.Parameters.AddWithValue("@Settings",JsonSerializer.Serialize(withFreight));
        q.Parameters.AddWithValue("@Invoice",FreightInvoice());
        q.Parameters.AddWithValue("@Warehouse",JsonSerializer.Serialize(warehouse));
        q.Parameters.AddWithValue("@Key",originalKey);
        await q.ExecuteNonQueryAsync();q.Parameters.Clear();
        var posting=await repo.RetryAutomaticAsync(3,69,1,default);
        check(posting.Estado=="PENDIENTE","Factura 191107716 encola un asiento con flete");
        q.CommandText="SELECT Snapshot FROM core.ZeusEnvio WHERE EmpresaId=3 AND RecepcionMercanciaId=69";
        var snapshot=JsonSerializer.Deserialize<ZeusSnapshot>((string)(await q.ExecuteScalarAsync())!)!;
        check(snapshot.Origen.Flete==438620&&snapshot.Movimientos.Sum(m=>m.Valor)==0
            &&snapshot.Movimientos.Single(line=>line.Regla.Concepto=="FLETE").Regla.Cuenta=="143501001"
            &&await repo.EligibleAsync(3,snapshot,default),
            "El worker reconstruye la factura con flete y valida la huella del asiento");
        q.CommandText="SELECT Clave FROM core.ZeusEnvio WHERE EmpresaId=3 AND RecepcionMercanciaId=69";
        check((await repo.RetryAutomaticAsync(3,69,1,default)).Estado=="PENDIENTE"&&(Guid)(await q.ExecuteScalarAsync())! == originalKey,
            "Reintentar una factura con flete conserva una sola clave de contabilización");
        q.CommandText="UPDATE comp.DocumentoProveedorLinea SET Impuesto=83337 WHERE DocumentoProveedorLineaId=2006";
        await q.ExecuteNonQueryAsync();
        check(!await repo.EligibleAsync(3,snapshot,default),"Cambiar el IVA guardado del flete invalida la aprobación anterior");
    }
}
