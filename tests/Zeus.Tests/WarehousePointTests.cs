using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NexoERP.Api.Data;
using NexoERP.Api.MasterData;
using NexoERP.Api.Inventory;
using NexoERP.Api.Zeus;
using NexoERP.Api.Sales;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class WarehousePointTests
{
    internal static async Task RunAsync(SqlConnection db,string cs,string file,Action<bool,string> check)
    {
        await using var cmd=db.CreateCommand();
        async Task Run(string sql) { cmd.CommandText=sql; await cmd.ExecuteNonQueryAsync(); }
        async Task<int> Count(string sql) { cmd.CommandText=sql; return Convert.ToInt32(await cmd.ExecuteScalarAsync()); }
        await Run("""
            EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;
            INSERT core.Empresa(Codigo,Nit,RazonSocial) VALUES('A','123','Empresa A'),('B','456','Empresa B');
            INSERT seg.Usuario(Correo,NombreCompleto,EsSuperAdministrador) VALUES('test@invalid.test','Prueba',1);
            INSERT core.ZeusConexion(EmpresaId,Servidor,BaseDatos,BaseDatosInventario,UsuarioSql,PasswordProtegido,ConfiarCertificado,ActualizadoPor)
                VALUES(1,'qa','contabilidad','inventario','qa','prueba',1,1),(2,'qa','contabilidad','otro','qa','prueba',1,1);
            INSERT core.Sucursal(EmpresaId,Codigo,Nombre) VALUES(1,'01','Punto antiguo'),(1,'03','Otra'),(1,'04','Coincide'),(2,'01','Ajena');
            INSERT inv.Bodega(EmpresaId,Codigo,Nombre,SucursalId,ServidorInventarioExterno,BaseInventarioExterno,CodigoInventarioExterno)
                VALUES(1,'01','Centro',1,'qa','inventario','01'),(1,'02','Norte',1,'qa','inventario','02'),
                      (1,'03','Local',NULL,NULL,NULL,NULL),(2,'01','Ajena',4,'qa','otro','01');
            INSERT cxp.EgresoCuentaSucursal(EmpresaId,SucursalId,MedioPago,Cuenta,Nombre,Banco,MonedaZeus,Servidor,BaseDatos,ActualizadoPor)
                VALUES(1,1,'EFECTIVO','1105','Caja','','COP','qa','contabilidad',1);
            """);
        var settings=new ZeusSettings(true,"qa","contabilidad","","","Local","test","FA",[],[],
            [new("Punto antiguo","ENTRADA_MERCANCIA","12","00",[],1),new("Punto antiguo","EGRESO","01","00",[],1),
             new("Otra","EGRESO","03","00",[],2)]);
        cmd.Parameters.AddWithValue("@Json",JsonSerializer.Serialize(settings));
        await Run("INSERT core.ZeusConfiguracion(EmpresaId,Configuracion,ActualizadoPor) VALUES(1,@Json,1)");
        cmd.Parameters.Clear();
        for(int n=0;n<2;n++)
            foreach(var batch in Regex.Split(await File.ReadAllTextAsync(file),@"(?im)^\s*GO\s*$"))
                if(!string.IsNullOrWhiteSpace(batch))await Run(batch);

        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:NexoErp",cs}}).Build();
        var factory=new TenantConnectionFactory(config);
        var catalog=new BranchCatalogRepository(factory);
        var repository=new ZeusRepository(factory);
        var points=await catalog.ListAsync(1,default);
        var north=points.Single(p=>p.Codigo=="02");
        check(points.Count==2 && points[0].Id==1 && north.Id!=1 && north.BodegaId==2,"Dos bodegas de un punto antiguo son independientes");
        check((await catalog.ListAsync(2,default)).Single().Nombre=="Ajena","Códigos iguales de dos empresas quedan aislados");
        var saved=(await repository.SettingsAsync(1,default))!;
        check(saved.Configuracion.FuenteEntradaGeneral==new ZeusEntrySource("12","00","Local","FA"),"Convierte una única fuente anterior en general");
        check(ZeusRouting.Resolve(saved.Configuracion,north.Id,"EGRESO").Fuente=="01" &&
            await Count("SELECT COUNT(*) FROM cxp.EgresoCuentaSucursal WHERE EmpresaId=1 AND Cuenta='1105'")==2,
            "El punto separado conserva fuentes y caja sin duplicarlas al repetir la migración");
        await using var local=await factory.OpenAsync(1,false,default);
        ZeusInventoryWarehouseCatalog.Warehouse[] rows=[new("01","Centro",true),new("02","Norte",true),
            new("03","Norte",true),new("04","Coincide",true),new("05","Excluida",false)];
        async Task Sync(string database="inventario") =>
            await ZeusInventoryWarehouseCatalog.SyncLocalAsync(local,null,1,1,"qa",database,rows,true,default);
        await Sync();
        var version=(await repository.SettingsAsync(1,default))!.Version;
        try { await repository.SaveSettingsAsync(1,1,saved with{Configuracion=saved.Configuracion with{FuentesAutomaticas=[]}},default);
            throw new Exception("Aceptó una configuración anterior a la sincronización"); }
        catch(SqlException e) when(e.Number==51702) { check(true,"Una pantalla anterior no puede eliminar reglas recién vinculadas"); }
        await Sync();
        saved=(await repository.SettingsAsync(1,default))!;
        check(saved.Version==version,"Una sincronización sin cambios respeta la versión de configuración");
        points=await catalog.ListAsync(1,default);
        var third=points.Single(p=>p.Codigo=="03");
        check(points.Count==4 && points.Contains(north) && third.Id!=2 && third.BodegaId!=3 && points.Single(p=>p.Codigo=="04").Id==3,
            "Sincronizar conserva IDs, distingue la bodega local y solo recupera reglas anteriores por código y nombre");
        check(await Count("SELECT COUNT(*) FROM audit.Evento WHERE Operacion='PUNTO_VENTA_BODEGA'")==3,
            "La segunda sincronización no duplica vínculos ni auditorías");
        try { await Sync("anterior"); throw new Exception("Aceptó un catálogo anterior"); }
        catch(SqlException e) when(e.Number==52160) { check(true,"La sincronización valida la conexión dentro de la transacción"); }
        var rules=saved.Configuracion.FuentesAutomaticas!.Where(r=>r.SucursalId!=2).Append(new("Manipulado","EGRESO","07","00",[],third.Id)).ToArray();
        await repository.SaveSettingsAsync(1,1,saved with{Configuracion=saved.Configuracion with{FuentesAutomaticas=rules}},default);
        var updated=(await repository.SettingsAsync(1,default))!;
        check(ZeusRouting.Resolve(updated.Configuracion,third.Id,"EGRESO").Fuente=="07" &&
            ZeusRouting.Resolve(updated.Configuracion,north.Id,"EGRESO").Fuente=="01" &&
            updated.Configuracion.FuentesAutomaticas!.Single(r=>r.SucursalId==third.Id).Sucursal=="Norte",
            "Bodegas homónimas admiten fuentes diferentes, con el nombre real de catálogo");
        check(updated.Configuracion.FuentesAutomaticas!.Any(r=>r.SucursalId==2),"Se conservan las reglas anteriores sin bodega");
        try
        {
            await repository.SaveSettingsAsync(1,1,updated with{Configuracion=updated.Configuracion with{FuentesAutomaticas=[new("Ajena","EGRESO","07","00",[],4)]}},default);
            throw new Exception("Aceptó el punto de otra empresa");
        }
        catch(ArgumentException) { check(true,"Rechaza reglas de otra empresa"); }
        var inventory=new InventoryOperationsRepository(factory);
        foreach(var target in new[]{3L,4L})
        {
            try
            {
                await inventory.CreateTransferAsync(1,new("TR-QA",1,null,target,DateTime.Today,null,1,[]),default);
                throw new Exception("Aceptó un destino sin punto vigente en la empresa");
            }
            catch(ArgumentException ex) when(ex.Message.Contains("bodegas activas"))
            { check(true,"El traslado rechaza bodegas manuales o de otra empresa"); }
        }
        var sales=new SalesInvoiceRepository(factory,new ZeusTransport(config));
        foreach(var legacy in new[]{true,false})
        {
            var result=JsonSerializer.SerializeToElement(await sales.OptionsAsync(1,null,legacy,false,default));
            check(result.GetProperty("bodegas").GetArrayLength()==4 && result.GetProperty("sucursales").GetArrayLength()==4,
                "Facturación ofrece solo los cuatro puntos de bodega de esta conexión");
        }
        rows=[new("01","Centro nuevo",true),new("02","Norte",false)];
        await Sync();
        var remaining=(await catalog.ListAsync(1,default)).Single();
        check(remaining.Nombre=="Centro nuevo" && remaining.Id==1,"Cambios de nombre, exclusiones y bajas conservan la identidad histórica");
        await Run("UPDATE core.ZeusConexion SET BaseDatosInventario='nuevo' WHERE EmpresaId=1");
        check((await catalog.ListAsync(1,default)).Count==0,"Cambiar de conexión oculta todo el catálogo anterior");
    }
}
