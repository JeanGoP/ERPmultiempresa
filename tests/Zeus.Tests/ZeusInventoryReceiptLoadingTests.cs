using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

internal static class ZeusInventoryReceiptLoadingTests
{
    internal static async Task RunAsync(SqlConnection connection, string cs, string root, Action<bool,string> check)
    {
        await using var command=connection.CreateCommand();
        command.CommandText="""
            EXEC('CREATE SCHEMA comp');
            ALTER TABLE core.Sucursal ADD Nombre nvarchar(80) NOT NULL DEFAULT N'Sucursal QA';
            ALTER TABLE ter.Tercero ADD NumeroIdentificacion nvarchar(30) NOT NULL DEFAULT '000123456';
            IF NOT EXISTS(SELECT 1 FROM ter.Tercero WHERE EmpresaId=3 AND TerceroId=333)
                INSERT ter.Tercero(EmpresaId,TerceroId,RazonSocial) VALUES(3,333,'Proveedor QA');
            ALTER TABLE core.ZeusEnvio ADD ZeusEnvioId bigint IDENTITY,RecepcionMercanciaId bigint NULL,
                Snapshot nvarchar(max),Intentos int NOT NULL DEFAULT 0,AprobadoPor bigint,Error nvarchar(2000),
                Clave uniqueidentifier NOT NULL DEFAULT NEWID(),ActualizadoEnUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                Fuente varchar(2),Documento varchar(10);
            ALTER TABLE core.ZeusEnvio ADD DEFAULT 'REQUIERE_REVISION' FOR Estado;
            CREATE TABLE inv.RecepcionMercancia(EmpresaId bigint,RecepcionMercanciaId bigint,TerceroId bigint,DocumentoProveedorId bigint,
                Numero nvarchar(50),FechaContable date,SucursalId bigint,BodegaId bigint,Estado varchar(20));
            CREATE TABLE comp.DocumentoProveedor(EmpresaId bigint,DocumentoProveedorId bigint,NumeroDocumento nvarchar(50),
                FechaDocumento date, FechaVencimiento date,CondicionPago varchar(10),DiasCredito int,Moneda char(3),TotalPagar decimal(20,4),
                ImpuestoTotal decimal(20,4),CargoTotal decimal(20,4),XmlOriginal nvarchar(max),TipoDocumento varchar(20),Estado varchar(20));
            CREATE TABLE comp.DocumentoProveedorLinea(EmpresaId bigint,DocumentoProveedorId bigint,DocumentoProveedorLineaId bigint,
                NumeroLinea int,Clasificacion varchar(25),ArticuloId bigint,Cantidad decimal(20,6),PrecioUnitario decimal(20,8),
                SubtotalBruto decimal(20,4),Descuento decimal(20,4),Impuesto decimal(20,4),Cargo decimal(20,4),Retencion decimal(20,4),
                TotalNeto decimal(20,4),Descripcion nvarchar(300) NOT NULL DEFAULT 'Compra QA');
            CREATE TABLE inv.Articulo(EmpresaId bigint,ArticuloId bigint,Codigo nvarchar(50),Descripcion nvarchar(300),ManejaSerial bit,
                ManejaLote bit,RequiereVencimiento bit,Activo bit,ManejaInventario bit);
            CREATE TABLE inv.RecepcionMercanciaLinea(EmpresaId bigint,RecepcionMercanciaId bigint,RecepcionMercanciaLineaId bigint,
                DocumentoProveedorLineaId bigint,ArticuloId bigint,BodegaId bigint,LoteId bigint,UbicacionId bigint,CantidadDocumento decimal(20,6),
                CantidadBase decimal(20,6),FactorAUnidadBase decimal(20,10),CostoTotalCapitalizable decimal(20,4));
            CREATE TABLE inv.RecepcionMercanciaUnidad(EmpresaId bigint,RecepcionMercanciaLineaId bigint,NumeroUnidad int,
                Chasis nvarchar(120),Vin nvarchar(120),Motor nvarchar(120),Modelo nvarchar(80),Color nvarchar(80));
            """;
        await command.ExecuteNonQueryAsync();
        var migration = await File.ReadAllTextAsync(Path.Combine(root,"database/migrations/102_zeus_inventory_receipt_posting.sql"));
        for (var pass=0;pass<2;pass++)
        foreach (var batch in Regex.Split(migration,@"(?im)^\s*GO\s*$"))
        {
            if (string.IsNullOrWhiteSpace(batch)) continue;
            command.CommandText=batch;
            await command.ExecuteNonQueryAsync();
        }
        var settings = new ZeusSettings(true,"servidor-test","base-test","12","01","Local","zeus-qa","FA",[],[],
            [new("Sucursal QA","ENTRADA_MERCANCIA","15","02",[],301,"Local","FC")],
            PlantillaArticuloInventario:"PLANT-01",EntradasDesdeInventario:true,ConceptoFleteInventario:"021");
        command.CommandText="""
            UPDATE core.ZeusConfiguracion SET Configuracion=@Config WHERE EmpresaId=3;
            UPDATE inv.Bodega SET UsaUbicaciones=0 WHERE EmpresaId=3 AND CodigoInventarioExterno='01';
            DECLARE @Bodega bigint=(SELECT BodegaId FROM inv.Bodega WHERE EmpresaId=3 AND CodigoInventarioExterno='01');
            INSERT inv.RecepcionMercancia VALUES
              (3,1001,333,1001,'ENT-COMPRA-1','20261203',301,@Bodega,'CONTABILIZADA'),
              (3,1002,333,1002,'ENT-COMPRA-2','20261203',301,@Bodega,'CONTABILIZADA'),
              (3,1003,333,1003,'ENT-COMPRA-3','20261203',301,@Bodega,'CONTABILIZADA'),
              (3,1004,333,1004,'ENT-HISTORICA','20261203',301,@Bodega,'CONTABILIZADA'),
              (3,1005,333,1005,'ENT-COMPRA-5','20261203',301,@Bodega,'CONTABILIZADA'),
              (3,1006,333,1006,'ENT-COMPRA-6','20261203',301,@Bodega,'CONTABILIZADA');
            INSERT comp.DocumentoProveedor
              SELECT 3,Id,Numero,'20261202','20270101','CREDITO',30,'COP',321.30,51.30,0,NULL,'FACTURA','CONTABILIZADO'
              FROM (VALUES(1001,'COMPRA-1'),(1002,'COMPRA-2'),(1003,'COMPRA-3'),(1005,'COMPRA-5')) t(Id,Numero);
            INSERT inv.Articulo VALUES(3,1,'0001','Articulo QA',0,0,0,1,1),(3,2,'0002','Articulo seriado',1,0,0,1,1);
            INSERT comp.DocumentoProveedorLinea VALUES
              (3,1001,1001,1,'INVENTARIO',1,2,150,300,30,51.30,0,0,270,DEFAULT),
              (3,1002,1002,1,'INVENTARIO',2,2,150,300,30,51.30,0,0,270,DEFAULT),
              (3,1003,1003,1,'SERVICIO_GASTO',NULL,2,150,300,30,51.30,0,0,270,DEFAULT),
              (3,1005,1005,1,'INVENTARIO',2,2,150,300,30,51.30,0,0,270,DEFAULT),
              (3,1006,1066,6,'COSTO_ADQUISICION',NULL,1,438620,438620,0,83338,0,0,438620,'Manejo de Transporte');
            INSERT comp.DocumentoProveedorLinea
              SELECT 3,1006,1060+Linea,Linea,'INVENTARIO',1,1,8772378,8772378,0,1666752,0,0,8772378,'Moto QA'
              FROM (VALUES(1),(2),(3),(4),(5)) t(Linea);
            INSERT comp.DocumentoProveedor VALUES
              (3,1006,'COMPRA-6','20261202','20270101','CREDITO',30,'COP',52717605,8417095,0,@Xml,'FACTURA','CONTABILIZADO');
            INSERT inv.RecepcionMercanciaLinea VALUES
              (3,1001,1001,1001,1,NULL,NULL,NULL,2,6,3,270),
              (3,1002,1002,1002,2,NULL,NULL,NULL,2,2,1,270),
              (3,1005,1005,1005,2,NULL,NULL,NULL,2,2,1,270);
            INSERT inv.RecepcionMercanciaLinea
              SELECT 3,1006,1060+Linea,1060+Linea,1,NULL,NULL,NULL,1,1,1,8772378
              FROM (VALUES(1),(2),(3),(4),(5)) t(Linea);
            INSERT inv.RecepcionMercanciaUnidad VALUES
              (3,1002,1,'9FL4444J09A889532',NULL,NULL,'2027','Negra'),
              (3,1002,2,'9FL4444J09A889533',NULL,'MJ-32157','2027','Negra'),
              (3,1005,2,NULL,'9FL4444J09A889541','MJ-32156','2027','Negra'),
              (3,1005,1,'9FL4444J09A889540','9FL4444J09A889540','MJ-32155','2027','Negra');
            INSERT core.ZeusEnvio(EmpresaId,RecepcionMercanciaId,Estado,Fuente,Documento,Snapshot,Intentos)
              VALUES(3,1004,'CONTABILIZADO','12','0000000001',N'{}',1);
            """;
        command.Parameters.Add("@Config",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(settings);
        static string Tax(string basis,string amount)=>$"""
            <TaxTotal><TaxAmount>{amount}</TaxAmount><TaxSubtotal><TaxableAmount>{basis}</TaxableAmount>
            <TaxAmount>{amount}</TaxAmount><TaxCategory><Percent>19</Percent><TaxScheme><ID>01</ID></TaxScheme></TaxCategory></TaxSubtotal></TaxTotal>
            """;
        var xmlLines=string.Concat(Enumerable.Range(1,5).Select(number=>$"<InvoiceLine><ID>{number}</ID>{Tax("8772378","1666752")}</InvoiceLine>"));
        command.Parameters.Add("@Xml",SqlDbType.NVarChar,-1).Value=
            $"<Invoice>{Tax("44300500","8417095")}{xmlLines}<InvoiceLine><ID>6</ID>{Tax("438620","83338")}</InvoiceLine></Invoice>";
        await command.ExecuteNonQueryAsync();

        var configuration=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {["ConnectionStrings:NexoErp"]=cs}).Build();
        var repository=new ZeusRepository(new TenantConnectionFactory(configuration));
        await using (var transaction=(SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            var snapshot=await ZeusRepository.BuildInventoryReceiptAsync(connection,transaction,3,1001,default);
            var line=snapshot.Lineas.Single();
            check(snapshot.Fuente=="15"&&snapshot.Serie=="02"&&snapshot.TipoFactura=="FC"
                &&snapshot.BaseInventario=="Inventario Primera"&&snapshot.Proveedor=="000123456"
                &&snapshot.TotalComprobante==321.30m&&snapshot.PlantillaArticulo=="PLANT-01"
                &&line.Bodega=="01"&&line.Cantidad==6m&&line.PrecioUnitario==50m&&line.DescuentoPct==10m&&line.IvaPct==19m,
                "La entrada de inventario conserva fuente de sucursal, bodega externa, unidades convertidas y valores de la factura");
            await transaction.CommitAsync();
        }
        check((await repository.RetryAutomaticAsync(3,1001,1,default)).Estado=="PENDIENTE"
            &&(await repository.RetryAutomaticAsync(3,1001,1,default)).Estado=="PENDIENTE",
            "Confirmar dos veces conserva la misma entrada de inventario en cola");
        var job=await repository.ClaimAsync(default);
        check(job?.Inventory?.Factura=="COMPRA-1"&&job.Accounting is null,
            "El trabajador recibe una sola ruta de inventario sin un envío contable independiente");
        try
        {
            await repository.ApproveAsync(3,1001,1,new([],[],""),default);
            throw new Exception("La ruta manual intentó duplicar el envío a contabilidad");
        }
        catch(ArgumentException error)when(error.Message.Contains("envío desde inventario"))
        {
            check(true,"La aprobación contable manual rechaza una entrada enrutada a inventario");
        }
        if (job is null) throw new Exception("No se encontró el envío de inventario");
        await repository.FinishAsync(3,job.Id,"CONTABILIZADO","15","0200000001",null,default,91);
        check((await repository.RetryAutomaticAsync(3,1001,1,default)).Estado=="CONTABILIZADO"
            &&await repository.ClaimAsync(default) is null,
            "Reintentar después de la confirmación conserva los consecutivos y no reenvía");

        var serial=await repository.RetryAutomaticAsync(3,1002,1,default);
        var mixed=await repository.RetryAutomaticAsync(3,1003,1,default);
        check(serial.Estado=="REQUIERE_REVISION"&&serial.Mensaje.Contains("seriales")
            &&mixed.Estado=="REQUIERE_REVISION"&&mixed.Mensaje.Contains("concepto de compra homologado"),
            "Un motor faltante o una línea de servicios quedan visibles para revisión antes de una escritura externa");
        check((await repository.RetryAutomaticAsync(3,1005,1,default)).Estado=="PENDIENTE",
            "La recepción con todas las unidades seriadas se envía por la ruta de inventario");
        var motorcycles=await repository.ClaimAsync(default);
        var motorcyclesLine=motorcycles?.Inventory?.Lineas.Single();
        check(motorcyclesLine is { RequiereSerial:true, PresentacionNueva:"MOD 2027 Negra", Series:not null }
            &&motorcyclesLine.Series.SequenceEqual(["9FL4444J09A889540 MJ-32155","9FL4444J09A889541 MJ-32156"]),
            "Las unidades conservan chasis o VIN y motor, se ordenan por captura y proponen presentación por modelo y color");
        check((await repository.RetryAutomaticAsync(3,1004,1,default)).Estado=="CONTABILIZADO",
            "Habilitar inventario mantiene la contabilización anterior sin reenviarla");
        await using(var transaction=(SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            var rounded=await ZeusRepository.BuildInventoryReceiptAsync(connection,transaction,3,1006,default);
            check(rounded.AjusteAlPeso==-3&&rounded.IvaFletes==83335&&rounded.Productos.Count()==5
                &&rounded.Fletes.Single() is {ConceptoFlete:"021", IvaPct:19m,IvaDeclarado:83338m},
                "La entrada combina cinco artículos y un flete, conserva el IVA por línea y concilia el IVA total del XML");
            await transaction.RollbackAsync();
        }
        command.CommandText="""
            SELECT COUNT(*) FROM core.ZeusEnvio WHERE EmpresaId=3 AND
                ((RecepcionMercanciaId=1001 AND InventarioNativo=1 AND Snapshot IS NULL AND ConsecutivoInventario=91 AND Documento='0200000001')
                 OR (RecepcionMercanciaId IN (1002,1003) AND Estado='REQUIERE_REVISION' AND Snapshot IS NULL AND SnapshotInventario IS NULL)
                 OR (RecepcionMercanciaId=1004 AND InventarioNativo=0 AND Estado='CONTABILIZADO' AND Documento='0000000001'));
            """;
        check(Convert.ToInt32(await command.ExecuteScalarAsync())==4,
            "Se conservan el comprobante histórico y el consecutivo nativo sin envíos parciales ni duplicados");
    }
}
