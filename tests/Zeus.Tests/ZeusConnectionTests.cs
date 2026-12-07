using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

internal static class ZeusConnectionTests
{
    public static async Task RunStandaloneAsync(string cs,string root,Action<bool,string> check)
    {
        await using var connection=new SqlConnection(cs);await connection.OpenAsync();
        await using var command=connection.CreateCommand();
        command.CommandText="""
            EXEC('CREATE SCHEMA core'); EXEC('CREATE SCHEMA seg'); EXEC('CREATE SCHEMA ter'); EXEC('CREATE SCHEMA audit');
            CREATE TABLE core.Empresa(EmpresaId bigint PRIMARY KEY,Codigo varchar(20),Nit varchar(20),RazonSocial nvarchar(200));
            CREATE TABLE core.SchemaMigration(MigrationId varchar(100) PRIMARY KEY,Descripcion nvarchar(250));
            CREATE TABLE seg.Usuario(UsuarioId bigint PRIMARY KEY); INSERT seg.Usuario VALUES(1);
            CREATE TABLE core.ZeusConfiguracion(EmpresaId bigint PRIMARY KEY,Version int NOT NULL DEFAULT 1,Configuracion nvarchar(max),ActualizadoPor bigint,ActualizadoEnUtc datetime2);
            CREATE TABLE core.ZeusEnvio(EmpresaId bigint,Estado varchar(20));
            CREATE TABLE core.ZeusProveedorEnvio(EmpresaId bigint,TerceroId bigint,SolicitadoPor bigint,Estado varchar(20));
            CREATE TABLE ter.Tercero(EmpresaId bigint,TerceroId bigint,RazonSocial nvarchar(200));
            CREATE TABLE audit.Evento(EmpresaId bigint,UsuarioId bigint,Operacion varchar(50),Entidad varchar(100),EntidadId nvarchar(100),AplicacionOrigen varchar(50),ValoresPosteriores nvarchar(max));
            CREATE TABLE core.Probe(EmpresaId bigint);
            EXEC(N'CREATE FUNCTION seg.fn_EmpresaAccess(@EmpresaId bigint) RETURNS TABLE WITH SCHEMABINDING AS
                RETURN SELECT 1 AS Permitido WHERE @EmpresaId=TRY_CONVERT(bigint,SESSION_CONTEXT(N''EmpresaId'')) OR TRY_CONVERT(bit,SESSION_CONTEXT(N''BypassRls''))=1;');
            """;
        await command.ExecuteNonQueryAsync();
        command.CommandText="CREATE SECURITY POLICY seg.EmpresaSecurityPolicy ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.Probe WITH(STATE=ON);";
        await command.ExecuteNonQueryAsync();
        await Run(cs,root,check);
        await CheckWarehouseCatalogAsync(connection,cs,root,check);
        await ZeusInventoryReceiptLoadingTests.RunAsync(connection,cs,root,check);
    }

    public static async Task Run(string cs,string root,Action<bool,string> check)
    {
        await using var c=new SqlConnection(cs);await c.OpenAsync();await using var q=c.CreateCommand();
        // Este conjunto usa un esquema mínimo, no el ERP completo de Disbursement.Tests.
        q.CommandText="IF SCHEMA_ID('cxp') IS NULL EXEC('CREATE SCHEMA cxp'); IF OBJECT_ID('cxp.Egreso') IS NULL CREATE TABLE cxp.Egreso(EmpresaId bigint,ZeusEstado varchar(20));";await q.ExecuteNonQueryAsync();
        foreach(var file in new[]{"057_company_zeus_connection.sql","100_company_zeus_inventory_database.sql"})
        {
            var migration=await File.ReadAllTextAsync(Path.Combine(root,"database/migrations",file));
            for(int pass=0;pass<2;pass++)foreach(var batch in System.Text.RegularExpressions.Regex.Split(migration,@"(?im)^\s*GO\s*$")){if(string.IsNullOrWhiteSpace(batch))continue;q.CommandText=batch;await q.ExecuteNonQueryAsync();}
        }
        check(true,"Migraciones de conexión 057 y 100 idempotentes");
        q.CommandText="INSERT core.Empresa(EmpresaId,Codigo,Nit,RazonSocial) VALUES(3,'CON3','3','Conexión 3'),(4,'CON4','4','Conexión 4')";await q.ExecuteNonQueryAsync();
        var legacy=new SqlConnectionStringBuilder(cs){Password="legacy-test-secret"}.ConnectionString;
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["ConnectionStrings:NexoErp"]=cs,["Zeus:Companies:4:ConnectionString"]=legacy}).Build();
        var factory=new TenantConnectionFactory(config);var store=new ZeusConnectionStore(factory,config,new EphemeralDataProtectionProvider());
        async Task Save(long company,ZeusConnectionInput input,bool commit=true){await using var cc=await factory.OpenAsync(company,false,default);await using var tx=(SqlTransaction)await cc.BeginTransactionAsync(IsolationLevel.Serializable);await store.SaveAsync(cc,tx,company,1,input,default);if(commit)await tx.CommitAsync();else await tx.RollbackAsync();}
        const string password="solo-prueba-secreta-123";
        var input=new ZeusConnectionInput("servidor-test","base-test","usuario-sql",password,"usuario-contable");
        await Save(3,input,false);check((await store.GetAsync(3,default)).Origen=="SIN_CONFIGURAR","Rollback conserva empresa sin conexión parcial");
        await Save(3,input);
        var info=await store.GetAsync(3,default);var resolved=new SqlConnectionStringBuilder((await store.ResolveAsync(3,default))!);
        check(info.UsuarioSql=="usuario-sql"&&info.UsuarioContable=="usuario-contable"&&resolved.Password==password,"Usuarios SQL y contable separados; transporte resuelve contraseña protegida");
        check(!JsonSerializer.Serialize(info).Contains(password)&&info.TienePassword,"Lectura de empresa no devuelve contraseña");
        q.CommandText="EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;SELECT PasswordProtegido FROM core.ZeusConexion WHERE EmpresaId=3";var encrypted=(string)(await q.ExecuteScalarAsync())!;
        check(!encrypted.Contains(password),"Contraseña no se persiste en texto plano");
        try{store.Unprotect(4,encrypted);throw new Exception("Descifró credencial de otra empresa");}catch(ArgumentException){check(true,"Cifrado está vinculado a la empresa");}
        q.CommandText="SELECT COUNT(*) FROM audit.Evento WHERE ValoresPosteriores LIKE '%solo-prueba-secreta%'";check(Convert.ToInt32(await q.ExecuteScalarAsync())==0,"Auditoría no contiene secretos");
        await Save(3,input with{Password=null,Version=1,VersionConfiguracion=1});
        check(new SqlConnectionStringBuilder((await store.ResolveAsync(3,default))!).Password==password,"Contraseña vacía conserva la anterior");
        try{await Save(3,input);throw new Exception("Aceptó versión obsoleta");}catch(ArgumentException){check(true,"Versión obsoleta no sobrescribe conexión");}
        try{await Save(3,input with{Password=null,Servidor="otro",Version=2,VersionConfiguracion=2});throw new Exception("Reutilizó secreto en otro destino");}catch(ArgumentException){check(true,"Cambiar destino exige contraseña explícita");}
        q.CommandText="INSERT ter.Tercero(EmpresaId,TerceroId,RazonSocial) VALUES(3,333,'Proveedor prueba');INSERT core.ZeusProveedorEnvio(EmpresaId,TerceroId,SolicitadoPor,Estado) VALUES(3,333,1,'EN_COLA')";await q.ExecuteNonQueryAsync();
        foreach(var status in new[]{"EN_COLA","ENVIANDO","INCIERTO"}){
            q.CommandText="UPDATE core.ZeusProveedorEnvio SET Estado='"+status+"' WHERE EmpresaId=3";await q.ExecuteNonQueryAsync();
            try{await Save(3,input with{Version=2,VersionConfiguracion=2});throw new Exception("Aceptó cambios durante envío");}catch(SqlException e)when(e.Number==52041){check(true,"Bloquea conexión con proveedor "+status);}
        }
        check((await store.GetAsync(3,default)).Version==2,"Rechazo no deja conexión guardada parcialmente");
        q.CommandText="DELETE core.ZeusProveedorEnvio WHERE EmpresaId=3";await q.ExecuteNonQueryAsync();
        foreach(var status in new[]{"PENDIENTE","ENVIANDO","INCIERTO"}){
            q.CommandText="DELETE cxp.Egreso;INSERT cxp.Egreso(EmpresaId,ZeusEstado) VALUES(3,'"+status+"')";await q.ExecuteNonQueryAsync();
            try{await Save(3,input with{Version=2,VersionConfiguracion=2});throw new Exception("Cambió destino con egreso pendiente");}catch(SqlException e)when(e.Number==52041){check(true,"Bloquea conexión con egreso "+status);}
        }
        q.CommandText="DELETE cxp.Egreso";await q.ExecuteNonQueryAsync();
        check((await store.GetAsync(3,default)).BaseDatosInventario is null,"Conexión existente conserva inventario opcional");
        check(await store.ResolveInventoryAsync(3,default) is null&&await store.ResolveInventoryAsync(4,default) is null,
            "Una base de inventario ausente no cae en la conexión contable ni la heredada");
        q.CommandText="UPDATE core.ZeusConfiguracion SET Configuracion=JSON_MODIFY(Configuracion,'$.Habilitado',CONVERT(bit,1)) WHERE EmpresaId=3; INSERT cxp.Egreso(EmpresaId,ZeusEstado) VALUES(3,'PENDIENTE');";await q.ExecuteNonQueryAsync();
        var inventoryInput=input with{Password=null,Version=2,VersionConfiguracion=2,BaseDatosInventario="  Inventario Primera  "};
        await Save(3,inventoryInput);
        var inventoryInfo=await store.GetAsync(3,default);
        check(inventoryInfo.BaseDatosInventario=="Inventario Primera"&&inventoryInfo.BaseDatos==input.BaseDatos&&inventoryInfo.Version==3&&inventoryInfo.VersionConfiguracion==2,
            "Guardar solo inventario funciona con envíos pendientes y conserva la configuración contable");
        q.CommandText="SELECT JSON_VALUE(Configuracion,'$.Habilitado') FROM core.ZeusConfiguracion WHERE EmpresaId=3";
        check((string?)await q.ExecuteScalarAsync()=="true","Inventario no desactiva los envíos contables");
        check(new SqlConnectionStringBuilder((await store.ResolveAsync(3,default))!).InitialCatalog==input.BaseDatos,"Las operaciones contables siguen apuntando a la base contable");
        var inventoryConnection=new SqlConnectionStringBuilder((await store.ResolveInventoryAsync(3,default))!);
        check(inventoryConnection.InitialCatalog=="Inventario Primera"&&inventoryConnection.DataSource==input.Servidor&&inventoryConnection.Password==password,
            "El catálogo apunta únicamente a la base de inventario con las credenciales de la empresa");
        try{await Save(3,inventoryInput);throw new Exception("Aceptó versión de inventario obsoleta");}catch(ArgumentException){check(true,"Edición de inventario respeta versión de conexión");}
        try{await store.TestAsync(3,inventoryInput with{Servidor="otro"},default,inventory:true);throw new Exception("Reutilizó secreto para otro servidor");}
        catch(ArgumentException e){check(e.Message.Contains("nuevo destino"),"Prueba de inventario exige contraseña para otro servidor");}
        try{await store.TestAsync(3,inventoryInput with{BaseDatosInventario=""},default,inventory:true);throw new Exception("Probó destino de inventario vacío");}
        catch(ArgumentException e){check(e.Message.Contains("base de datos de inventario"),"Prueba de inventario exige una base explícita");}
        try{await Save(3,inventoryInput with{Version=3,BaseDatosInventario=new string('x',129)});throw new Exception("Guardó nombre de base demasiado largo");}
        catch(ArgumentException){check(true,"Rechaza nombre de inventario demasiado largo");}
        q.CommandText="DELETE cxp.Egreso";await q.ExecuteNonQueryAsync();
        await Save(3,input with{Password=null,Version=3,VersionConfiguracion=2});
        check((await store.GetAsync(3,default)).BaseDatosInventario=="Inventario Primera","Una edición antigua que omite inventario conserva su base");
        await Save(3,inventoryInput with{Version=4,VersionConfiguracion=3,BaseDatosInventario=""});
        check((await store.GetAsync(3,default)).BaseDatosInventario is null,"Vaciar el campo elimina solo la base de inventario");
        await using(var isolated=await factory.OpenAsync(4,false,default)){await using var read=isolated.CreateCommand();read.CommandText="SELECT COUNT(*) FROM core.ZeusConexion";check(Convert.ToInt32(await read.ExecuteScalarAsync())==0,"RLS oculta conexiones de otras empresas");}
        check((await store.GetAsync(4,default)).Origen=="SERVIDOR"&&await store.ResolveAsync(4,default)==legacy,"Conexión heredada del servidor sigue funcionando sin migrar secretos");
        check(await store.ResolveAsync(999,default) is null,"Sin conexión no reutiliza credenciales de otra empresa");
        var missingCatalog=await ZeusConnectionStore.ProbeInventoryAsync(c,default);
        check(missingCatalog.BaseDatos==c.Database&&!missingCatalog.CatalogoDisponible,"Distingue conexión SQL de acceso al catálogo de artículos");
        check(!missingCatalog.EntradaMercanciaDisponible,"Detecta que falta el procedimiento de entrada");
        check(!missingCatalog.AltaArticuloDisponible,"Detecta que falta el procedimiento de alta del artículo");
        await CheckCatalogAsync(c,check);
        q.CommandText="CREATE PROCEDURE dbo.spWSG_EntradaMercancia AS THROW 50000, 'La prueba de permisos no debe ejecutar el procedimiento.', 1;";
        await q.ExecuteNonQueryAsync();
        q.CommandText="CREATE PROCEDURE dbo.spWSG_Articulo AS THROW 50000, 'La prueba de permisos no debe ejecutar el procedimiento.', 1;";
        await q.ExecuteNonQueryAsync();
        q.CommandText="CREATE USER consulta_inventario WITHOUT LOGIN; GRANT VIEW DEFINITION ON OBJECT::dbo.Articulo TO consulta_inventario; EXECUTE AS USER='consulta_inventario';";
        await q.ExecuteNonQueryAsync();
        try { check(!(await ZeusConnectionStore.ProbeInventoryAsync(c,default)).CatalogoDisponible,"Detecta tabla visible sin permiso de lectura"); }
        finally { q.CommandText="REVERT;";await q.ExecuteNonQueryAsync(); }
        q.CommandText="GRANT SELECT ON OBJECT::dbo.Articulo TO consulta_inventario; EXECUTE AS USER='consulta_inventario';";
        await q.ExecuteNonQueryAsync();
        try
        {
            var readOnly=await ZeusConnectionStore.ProbeInventoryAsync(c,default);
            check(readOnly.CatalogoDisponible,"Reconoce el permiso de lectura sobre la tabla que consulta el catálogo");
            check(!readOnly.EntradaMercanciaDisponible,"El permiso de lectura no habilita entradas de mercancía");
            check(!readOnly.AltaArticuloDisponible,"El permiso de lectura no habilita altas de artículos");
        }
        finally { q.CommandText="REVERT;";await q.ExecuteNonQueryAsync(); }
        q.CommandText="GRANT EXECUTE ON OBJECT::dbo.spWSG_EntradaMercancia TO consulta_inventario; EXECUTE AS USER='consulta_inventario';";
        await q.ExecuteNonQueryAsync();
        try
        {
            var receiptOnly=await ZeusConnectionStore.ProbeInventoryAsync(c,default);
            check(receiptOnly.EntradaMercanciaDisponible&&!receiptOnly.AltaArticuloDisponible,"Reconoce el permiso de entrada independientemente del permiso de alta de artículos");
        }
        finally { q.CommandText="REVERT;";await q.ExecuteNonQueryAsync(); }
        q.CommandText="GRANT EXECUTE ON OBJECT::dbo.spWSG_Articulo TO consulta_inventario; EXECUTE AS USER='consulta_inventario';";
        await q.ExecuteNonQueryAsync();
        try { check((await ZeusConnectionStore.ProbeInventoryAsync(c,default)).AltaArticuloDisponible,"Comprueba el permiso de alta de artículos sin ejecutar el procedimiento"); }
        finally { q.CommandText="REVERT;";await q.ExecuteNonQueryAsync(); }
    }

    private static async Task CheckCatalogAsync(SqlConnection connection,Action<bool,string> check)
    {
        await using var command=connection.CreateCommand();
        command.CommandText="""
            CREATE TABLE dbo.Articulo(IdArticulo numeric(18,0) IDENTITY PRIMARY KEY,Codigo varchar(50) NOT NULL,
                Nombre varchar(100),Descripcion varchar(1000),CodigoBarra varchar(50),Presentacion varchar(150),DesHabilitado bit);
            INSERT dbo.Articulo VALUES ('0001','Árbol de prueba',NULL,'000123','UNIDAD',0),
                ('0001',NULL,'Kit alterno',NULL,'KIT',1),('0002',NULL,'100% literal','0099',NULL,NULL);
            WITH Filas AS (SELECT 3 AS N UNION ALL SELECT N+1 FROM Filas WHERE N<60)
            INSERT dbo.Articulo(Codigo,Nombre,DesHabilitado)
                SELECT RIGHT('0000'+CONVERT(varchar(4),N),4),'Artículo '+CONVERT(varchar(4),N),0 FROM Filas;
            """;
        await command.ExecuteNonQueryAsync();
        var first=await ZeusInventoryCatalog.ReadPageAsync(connection,"",1,default);
        var second=await ZeusInventoryCatalog.ReadPageAsync(connection,"",2,default);
        check(first.Items.Count==50&&first.HayMas&&second.Items.Count==11&&!second.HayMas&&first.Items[^1].Codigo!=second.Items[0].Codigo,
            "Consulta directa recorre todo el catálogo y avanza sin repetir filas");
        check(first.Items.Take(2).Select(a=>a.Codigo).All(code=>code=="0001")&&first.Items[1].Presentacion=="KIT"&&first.Items[1].Activo==false,
            "Conserva códigos con ceros, presentaciones distintas y artículos inactivos");
        var match=await ZeusInventoryCatalog.ReadPageAsync(connection,"arbol",1,default);
        check(match.Items.Single().Descripcion=="Árbol de prueba"&&match.Items.Single().CodigoBarras=="000123",
            "Busca por nombre sin exigir la tilde y conserva el código de barras");
        check((await ZeusInventoryCatalog.ReadPageAsync(connection,"000123",1,default)).Items.Single().Codigo=="0001",
            "Busca por código de barras");
        check((await ZeusInventoryCatalog.ReadPageAsync(connection,"%",1,default)).Items.Single().Codigo=="0002",
            "Busca caracteres especiales como texto literal");
    }

    private static async Task CheckWarehouseCatalogAsync(SqlConnection connection,string cs,string root,Action<bool,string> check)
    {
        await using var command=connection.CreateCommand();
        command.CommandText="""
            EXEC('CREATE SCHEMA inv');
            CREATE TABLE core.Sucursal(EmpresaId bigint,SucursalId bigint,Activa bit,PRIMARY KEY(EmpresaId,SucursalId));
            INSERT core.Sucursal VALUES(3,301,1),(3,302,0),(4,401,1);
            CREATE TABLE inv.Bodega(EmpresaId bigint,BodegaId bigint IDENTITY PRIMARY KEY,Codigo nvarchar(30),Nombre nvarchar(120),
                UsaUbicaciones bit NOT NULL DEFAULT 0,EsTransito bit NOT NULL DEFAULT 0,Activa bit NOT NULL DEFAULT 1,SucursalId bigint,
                UNIQUE(EmpresaId,Codigo));
            INSERT inv.Bodega(EmpresaId,Codigo,Nombre,SucursalId) VALUES(3,'01','Bodega local anterior',301);
            CREATE TABLE dbo.Bodega(Codigo varchar(30),Nombre varchar(100),Excluir bit);
            INSERT dbo.Bodega VALUES('01','Bodega externa',0),('02','Bodega excluida',1);
            EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;
            UPDATE core.ZeusConexion SET BaseDatosInventario='Inventario Primera' WHERE EmpresaId=3;
            """;
        await command.ExecuteNonQueryAsync();
        var migration=await File.ReadAllTextAsync(Path.Combine(root,"database/migrations/101_external_inventory_warehouses.sql"));
        for(var pass=0;pass<2;pass++)
        foreach(var batch in System.Text.RegularExpressions.Regex.Split(migration,@"(?im)^\s*GO\s*$"))
        {
            if(string.IsNullOrWhiteSpace(batch)) continue;
            command.CommandText=batch;
            await command.ExecuteNonQueryAsync();
        }
        var warehouseMigration=await File.ReadAllTextAsync(Path.Combine(root,"database/migrations/056_receipt_branch_routing.sql"));
        command.CommandText=System.Text.RegularExpressions.Regex.Split(warehouseMigration,@"(?im)^\s*GO\s*$")
            .Single(batch=>batch.TrimStart().StartsWith("CREATE OR ALTER PROCEDURE inv.usp_GuardarBodega"));
        await command.ExecuteNonQueryAsync();

        var rows=await ZeusInventoryWarehouseCatalog.ReadExternalAsync(connection,null,default);
        var remote=rows.Single(w=>w.Codigo=="01");
        check(rows.Count==2&&remote.Nombre=="Bodega externa"&&remote.Activa&&!rows.Single(w=>w.Codigo=="02").Activa,
            "Lee los códigos y nombres de inventario y distingue las bodegas excluidas");
        check((await ZeusInventoryWarehouseCatalog.ReadExternalAsync(connection,"01",default)).Single()==remote,
            "Busca el código exacto de la bodega y conserva los ceros");

        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {["ConnectionStrings:NexoErp"]=cs}).Build();
        var factory=new TenantConnectionFactory(config);
        var catalog=new ZeusInventoryWarehouseCatalog(factory,new ZeusConnectionStore(factory,config,new EphemeralDataProtectionProvider()));
        check((await catalog.ListAsync(4,default)).Estado=="SIN_CONFIGURAR","Sin base de inventario no se muestran bodegas locales");
        var input=new LinkExternalInventoryWarehouse("01",301,false,false);
        var linked=await catalog.LinkLocalAsync(3,1,input,remote,"servidor-test","Inventario Primera",default);
        var updated=await catalog.LinkLocalAsync(3,1,input with{UsaUbicaciones=true},remote,"servidor-test","Inventario Primera",default);
        check(linked.BodegaId==updated.BodegaId&&updated.UsaUbicaciones&&updated.Codigo=="01",
            "Repetir un vínculo de bodega actualiza la referencia sin duplicarla");
        command.CommandText="SELECT COUNT(*) FROM inv.Bodega WHERE EmpresaId=3 AND ((Codigo='01' AND Nombre='Bodega local anterior' AND CodigoInventarioExterno IS NULL) OR (Codigo LIKE 'EXT-%' AND CodigoInventarioExterno='01'));";
        check(Convert.ToInt32(await command.ExecuteScalarAsync())==2,"Un código coincidente no sobrescribe una bodega local anterior");
        try
        {
            await catalog.LinkLocalAsync(3,1,input,remote,"servidor-test","Inventario Anterior",default);
            throw new Exception("Vinculó una bodega de un destino anterior");
        }
        catch(SqlException error)when(error.Number==52160){check(true,"El vínculo exige el destino actual de inventario");}
        foreach(var invalidBranch in new long[]{302,401})
        {
            try
            {
                await catalog.LinkLocalAsync(3,1,input with{SucursalId=invalidBranch},remote,"servidor-test","Inventario Primera",default);
                throw new Exception("Guardó una sucursal inactiva o de otra empresa");
            }
            catch(SqlException error)when(error.Number==52030){check(true,"El vínculo exige una sucursal activa de la misma empresa");}
        }
        command.CommandText="SELECT SucursalId FROM inv.Bodega WHERE EmpresaId=3 AND CodigoInventarioExterno='01';";
        check((long)(await command.ExecuteScalarAsync())! == 301,"Un vínculo rechazado conserva la sucursal anterior");
    }
}
