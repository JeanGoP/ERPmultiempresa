using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NexoERP.Api.Data;
using NexoERP.Api.Purchasing;
using NexoERP.Api.Inventory;
using NexoERP.Api.Zeus;

internal static class GeneralEntrySourceTests
{
    internal static async Task RunAsync(Action<bool, string> check, bool pointsOnly=false)
    {
        const string server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True";
        var database = "NexoEntrySourceQa_" + Guid.NewGuid().ToString("N");
        await using var master = new SqlConnection(server + ";Database=master");
        await master.OpenAsync();
        await using var setup = master.CreateCommand();
        setup.CommandText = $"CREATE DATABASE [{database}]";
        await setup.ExecuteNonQueryAsync();
        try
        {
            var connectionString = server + ";Database=" + database;
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
            await using var sql = connection.CreateCommand();
            sql.CommandTimeout = 180;
            foreach (var file in Directory.GetFiles("database/migrations", "*.sql").Order())
            {
                if(pointsOnly && Path.GetFileName(file).StartsWith("108_"))
                {
                    await WarehousePointTests.RunAsync(connection, connectionString, file, check);
                    return;
                }
                foreach (var batch in Regex.Split(await File.ReadAllTextAsync(file), @"(?im)^\s*GO\s*$").Where(batch => !string.IsNullOrWhiteSpace(batch)))
                {
                    sql.CommandText = batch;
                    await sql.ExecuteNonQueryAsync();
                }
            }
            if(pointsOnly) throw new Exception("No se encontró la migración de puntos por bodega.");
            sql.CommandText = """
                EXEC sys.sp_set_session_context @key=N'BypassRls', @value=1;
                INSERT core.Empresa(Codigo,Nit,RazonSocial) VALUES('QA','800100200',N'Empresa de prueba');
                INSERT seg.Usuario(Correo,NombreCompleto,EsSuperAdministrador) VALUES('qa@example.invalid',N'Usuario de prueba',1);
                INSERT core.Sucursal(EmpresaId,Codigo,Nombre) VALUES(1,'N',N'Norte'),(1,'S',N'Sur');
                INSERT ter.Tercero(EmpresaId,NumeroIdentificacion,RazonSocial,EsProveedor) VALUES(1,'901000001',N'Proveedor de prueba',1);
                INSERT inv.UnidadMedida(EmpresaId,Codigo,Nombre,Simbolo) VALUES(1,'UND',N'Unidad','und');
                INSERT inv.Articulo(EmpresaId,Codigo,Descripcion,Tipo,ManejaInventario,UnidadBaseId) VALUES(1,'A',N'Artículo','INVENTARIO',1,1);
                INSERT core.ZeusConexion(EmpresaId,Servidor,BaseDatos,BaseDatosInventario,UsuarioSql,PasswordProtegido,ConfiarCertificado,ActualizadoPor)
                    VALUES(1,'qa','contabilidad','inventario','qa','prueba',1,1);
                INSERT inv.Bodega(EmpresaId,Codigo,Nombre,SucursalId,ServidorInventarioExterno,BaseInventarioExterno,CodigoInventarioExterno)
                    VALUES(1,'N1',N'Bodega Norte',1,'qa','inventario','N1'),(1,'S1',N'Bodega Sur',2,'qa','inventario','S1');
                INSERT core.PeriodoInventario(EmpresaId,Codigo,FechaInicio,FechaFin,Estado) VALUES(1,'2026-09','20260901','20260930','ABIERTO');
                INSERT comp.DocumentoProveedor(EmpresaId,TerceroId,TipoDocumento,NumeroDocumento,FechaDocumento,Estado,Fuente,TotalPagar,XmlOriginal)
                    VALUES(1,1,'FACTURA','F1','20260901','CONTABILIZADO','MANUAL',100,'<Invoice><InvoiceLine><ID>1</ID></InvoiceLine></Invoice>'),
                          (1,1,'FACTURA','F2','20260901','CONTABILIZADO','MANUAL',100,'<Invoice><InvoiceLine><ID>1</ID></InvoiceLine></Invoice>');
                INSERT comp.DocumentoProveedorLinea(EmpresaId,DocumentoProveedorId,NumeroLinea,ArticuloId,Descripcion,Clasificacion,Cantidad,UnidadMedidaId,PrecioUnitario,SubtotalBruto,TotalNeto)
                    SELECT 1,DocumentoProveedorId,1,1,N'Artículo','INVENTARIO',1,1,100,100,100 FROM comp.DocumentoProveedor;
                INSERT inv.RecepcionMercancia(EmpresaId,Numero,DocumentoProveedorId,TerceroId,BodegaId,FechaRecepcion,FechaContable,PeriodoInventarioId,Estado,SucursalId)
                    VALUES(1,'ENT1',1,1,1,'20260901','20260901',1,'CONTABILIZADA',NULL),
                          (1,'ENT2',2,1,2,'20260901','20260901',1,'CONTABILIZADA',NULL);
                INSERT inv.RecepcionMercanciaLinea(EmpresaId,RecepcionMercanciaId,DocumentoProveedorLineaId,NumeroLinea,ArticuloId,UnidadMedidaId,CantidadDocumento,FactorAUnidadBase,CantidadBase,CostoUnitarioDocumento,CostoTotalCapitalizable,BodegaId)
                    SELECT 1,r.RecepcionMercanciaId,l.DocumentoProveedorLineaId,1,1,1,1,1,1,100,100,r.BodegaId
                    FROM inv.RecepcionMercancia r JOIN comp.DocumentoProveedorLinea l ON l.DocumentoProveedorId=r.DocumentoProveedorId;
                """;
            await sql.ExecuteNonQueryAsync();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:NexoErp"] = connectionString
            }).Build();
            var repository = new ZeusRepository(new TenantConnectionFactory(config));
            var source = new ZeusEntrySource("18", "07", "CENTRAL", "FC");
            var settings = new ZeusSettings(true, connection.DataSource, database, "", "", "", "qa", "",
                [new("PROVEEDOR", "2205")], [], [new("Norte", ZeusRouting.PurchaseEntryMovement, "13", "01", [], 1, "NORTE", "FA")], FuenteEntradaGeneral: source);
            await repository.SaveSettingsAsync(1, 1, new(0, settings), default);
            check((await repository.SettingsAsync(1, default))?.Configuracion.FuenteEntradaGeneral == source,
                "Guarda la fuente general y la recupera desde la configuración de empresa");
            var warehouse = new ZeusWarehouseAccounts("1435", "2408", "2408", "2408", "1435", "1435", "1435");
            sql.CommandText = "INSERT core.ZeusBodegaCuenta(EmpresaId,BodegaId,Configuracion,Servidor,BaseDatos,ActualizadoPor) VALUES(1,1,@North,@Server,@Database,1),(1,2,@South,@Server,@Database,1)";
            sql.Parameters.AddWithValue("@North", JsonSerializer.Serialize(warehouse));
            sql.Parameters.AddWithValue("@South", JsonSerializer.Serialize(warehouse with { Inventario = "1436" }));
            sql.Parameters.AddWithValue("@Server", connection.DataSource);
            sql.Parameters.AddWithValue("@Database", database);
            await sql.ExecuteNonQueryAsync();

            foreach (var (receiptId, account) in new[] { (1, "1435"), (2, "1436") })
            {
                var result = await repository.RetryAutomaticAsync(1, receiptId, 1, default);
                check(result.Estado == "PENDIENTE", "Entrada encolada con fuente general: " + result.Mensaje);
                var snapshot = (await repository.ClaimAsync(default))!.Accounting!;
                check(snapshot.Configuracion.Fuente == source.Fuente && snapshot.Configuracion.Serie == source.Serie &&
                    snapshot.Origen.Lineas.Single().BodegaId == receiptId && snapshot.Movimientos.Any(line => line.Regla.Cuenta == account),
                    "El comprobante usa la fuente general y la cuenta de la bodega " + receiptId);
                check(await repository.EligibleAsync(1, snapshot, default), "El worker recupera el comprobante preparado de la bodega " + receiptId);
            }
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync())
            {
                var point=await ReceiptBranch.ResolveAsync(connection,tx,1,1,default);
                check(point?.Id==1 && point?.Name=="Bodega Norte","El destino único se obtiene de la bodega");
                await using var mixed=connection.CreateCommand();
                mixed.Transaction=tx;
                mixed.CommandText="""
                    INSERT comp.DocumentoProveedorLinea(EmpresaId,DocumentoProveedorId,NumeroLinea,ArticuloId,Descripcion,Clasificacion,Cantidad,UnidadMedidaId,PrecioUnitario,SubtotalBruto,TotalNeto)
                    VALUES(1,1,2,1,N'Artículo','INVENTARIO',1,1,100,100,100);
                    INSERT inv.RecepcionMercanciaLinea(EmpresaId,RecepcionMercanciaId,DocumentoProveedorLineaId,NumeroLinea,ArticuloId,UnidadMedidaId,CantidadDocumento,FactorAUnidadBase,CantidadBase,CostoUnitarioDocumento,CostoTotalCapitalizable,BodegaId)
                    VALUES(1,1,SCOPE_IDENTITY(),2,1,1,1,1,1,100,100,2);
                    """;
                await mixed.ExecuteNonQueryAsync();
                check(await ReceiptBranch.ResolveAsync(connection,tx,1,1,default) is null,"Una entrada mixta conserva la bodega por línea");
                mixed.CommandText="UPDATE inv.Bodega SET Activa=0 WHERE EmpresaId=1 AND BodegaId=2";
                await mixed.ExecuteNonQueryAsync();
                try { await ReceiptBranch.ResolveAsync(connection,tx,1,1,default); throw new Exception("Aceptó una bodega inactiva"); }
                catch(ArgumentException) { check(true,"Todas las bodegas de la entrada deben estar activas"); }
                mixed.CommandText="UPDATE inv.Bodega SET Activa=1 WHERE EmpresaId=1 AND BodegaId=2";
                await mixed.ExecuteNonQueryAsync();
                await tx.CommitAsync();
            }
            var inventory=new InventoryOperationsRepository(new TenantConnectionFactory(config));
            var returns=await inventory.GetSupplierReturnSourcesAsync(1,"ENT1",default);
            check(returns.Select(row=>row.BodegaId).Order().SequenceEqual(new long[]{1,2}),
                "La devolución al proveedor ofrece el destino real de cada línea de la entrada mixta");
            await inventory.ListTransfersAsync(1,"S1",1,10,default);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            setup.CommandText = $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]";
            await setup.ExecuteNonQueryAsync();
        }
    }
}
