using Microsoft.Data.SqlClient;
using NexoERP.Api.Security;
using NexoERP.Api.MasterData;
using NexoERP.Api.Data;
using System.Text.Json;

namespace NexoERP.Api.Zeus;

public static class ZeusModule
{
    public static void AddZeus(this IServiceCollection services)
    {
        services.AddScoped<ZeusRepository>();services.AddSingleton<ZeusTransport>();
        services.AddSingleton<ZeusConnectionStore>();
        services.AddScoped<ZeusInventoryCatalog>();
        services.AddScoped<ZeusInventoryArticleImport>();
        services.AddScoped<ZeusInventoryOpeningBalance>();
        services.AddScoped<ZeusInventoryOpeningJobs>();
        services.AddHostedService<ZeusInventoryOpeningWorker>();
        services.AddScoped<ZeusInventoryArticleTrackingRepository>();
        services.AddScoped<ZeusInventoryWarehouseCatalog>();
        services.AddScoped<ZeusInventoryReceiptTransport>();
        services.AddScoped<ZeusWarehouseRepository>();
        services.AddScoped<ZeusSupplierSync>();services.AddHostedService<ZeusSupplierWorker>();
        services.AddHostedService<ZeusWorker>();
        services.AddHostedService<ZeusTransferWorker>();
    }
    public static void MapZeus(this WebApplication app)
    {
        const string admin="SEGURIDAD.PERMISOS.ADMINISTRAR";
        const string posting="COMPRAS.RECEPCION.CONTABILIZAR";
        const string dispatchTransfer="INVENTARIO.TRASLADO.DESPACHAR";
        const string receiveTransfer="INVENTARIO.TRASLADO.RECIBIR";
        static async Task<bool> CanTrackTransfers(AuthRepository auth,long user,long company,CancellationToken ct) =>
            await auth.HasPermissionAsync(user,company,dispatchTransfer,ct) ||
            await auth.HasPermissionAsync(user,company,receiveTransfer,ct) ||
            await auth.HasPermissionAsync(user,company,admin,ct);
        var group=app.MapGroup("/api/v1/companies/{empresaId:long}/zeus");
        group.AddEndpointFilter(async(context,next)=>
        {
            try { return await next(context); }
            catch(ArgumentException e) { return Results.BadRequest(new {error=e.Message}); }
            catch(InvalidOperationException) { return Results.Conflict(new {error="El sistema contable no confirmó los datos esperados. Revisa la operación."}); }
        });
        group.MapGet("/routing-users",async(long empresaId,TenantConnectionFactory connections,CancellationToken ct)=>
        {
            await using var c=await connections.OpenAsync(empresaId,false,ct);
            await using var q=ZeusRepository.Command(c,"SELECT u.UsuarioId,u.NombreCompleto FROM seg.Usuario u WHERE u.Activo=1 AND (u.EsSuperAdministrador=1 OR EXISTS(SELECT 1 FROM seg.UsuarioEmpresaRol ur WHERE ur.EmpresaId=@E AND ur.UsuarioId=u.UsuarioId AND ur.Activo=1)) ORDER BY u.NombreCompleto",empresaId);
            await using var reader=await q.ExecuteReaderAsync(ct);var users=new List<object>();
            while(await reader.ReadAsync(ct))users.Add(new{usuarioId=reader.GetInt64(0),nombre=reader.GetString(1)});
            return Results.Ok(users);
        }).RequireErpPermission(admin);
        group.MapGet("/warehouses/{warehouseId:long}/accounts",async(long empresaId,long warehouseId,ZeusWarehouseRepository warehouses,ZeusRepository repo,ZeusTransport transport,CancellationToken ct)=>
        {
            var saved=await warehouses.GetAsync(empresaId,warehouseId,ct);
            var settings=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Configura primero el destino contable de esta empresa.");
            try{return Results.Ok(new{configuracion=saved,versionEmpresa=settings.Version,servidor=settings.Configuracion.ServidorEsperado,baseDatos=settings.Configuracion.BaseEsperada,cuentas=await transport.ChartAsync(empresaId,settings.Configuracion,ct),cuentasClientes=await transport.ChartAsync(empresaId,settings.Configuracion,ct,clients:true),centrosCosto=(await transport.AccountingDimensionsAsync(empresaId,settings.Configuracion,ct)).CentrosCosto});}
            catch(SqlException){return Results.Json(new{error="No fue posible consultar el plan de cuentas. Verifica la conexión privada y permiso EXECUTE sobre dbo.SpMae_Maecont."},statusCode:502);}
        }).RequireErpPermission(admin);
        group.MapPut("/warehouses/{warehouseId:long}/accounts",async(long empresaId,long warehouseId,ZeusWarehouseSave input,HttpContext http,ZeusWarehouseRepository warehouses,ZeusRepository repo,ZeusTransport transport,CancellationToken ct)=>
        {
            await warehouses.GetAsync(empresaId,warehouseId,ct);
            var settings=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Configura primero el destino contable de esta empresa.");
            if(input.Cuentas is null)throw new ArgumentException("Faltan las cuentas de la bodega.");
            try
            {
                input.Cuentas.Validate(await transport.ChartAsync(empresaId,settings.Configuracion,ct));
                if(!string.IsNullOrWhiteSpace(input.Cuentas.CarteraClientes))
                    input.Cuentas.ValidateClientReceivable(await transport.ChartAsync(empresaId,settings.Configuracion,ct,clients:true));
                var dimensions=await transport.AccountingDimensionsAsync(empresaId,settings.Configuracion,ct);
                var center=input.Cuentas.CentroCosto?.Trim();
                if(!string.IsNullOrEmpty(center)&&!dimensions.CentrosCosto.Any(x=>x.Codigo==center))
                    throw new ArgumentException("Selecciona un centro de costo contable habilitado y de detalle para la bodega.");
                if(string.IsNullOrEmpty(center)&&input.Cuentas.Codes().Append(input.Cuentas.CarteraClientes??"")
                    .Any(x=>dimensions.CuentasRequierenCentroCosto.Contains(x,StringComparer.OrdinalIgnoreCase)))
                    throw new ArgumentException("Una cuenta de esta bodega exige centro de costo en el sistema contable. Configúralo aquí antes de guardar.");
            }
            catch(SqlException){return Results.Json(new{error="No fue posible validar las cuentas en el sistema contable. No se guardaron cambios."},statusCode:502);}
            await warehouses.SaveAsync(empresaId,warehouseId,Convert.ToInt64(http.Items["UsuarioId"]),input,settings,ct);
            return Results.NoContent();
        }).RequireErpPermission(admin);
        group.MapGet("/suppliers/{supplierId:long}/preview",async(long empresaId,long supplierId,ZeusRepository repo,MasterDataRepository masters,ZeusTransport transport,CancellationToken ct)=>
        {
            var supplier=(await masters.GetSuppliersAsync(empresaId,ct)).SingleOrDefault(s=>s.TerceroId==supplierId)
                ?? throw new ArgumentException("El proveedor no existe en esta empresa.");
            var settings=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Configura el destino y las cuentas de la integración contable de esta empresa.");
            try{return Results.Ok(await transport.SupplierPreviewAsync(empresaId,settings.Configuracion,supplier,ct));}
            catch(SqlException){return Results.Json(new{error="No fue posible consultar los maestros contables. Revisa la conexión privada y los permisos del usuario SQL."},statusCode:502);}
        }).RequireErpPermission(admin);
        group.MapPost("/suppliers/{supplierId:long}/send",async(long empresaId,long supplierId,ZeusSupplierSendRequest input,HttpContext http,ZeusRepository repo,MasterDataRepository masters,ZeusTransport transport,TenantConnectionFactory connections,ZeusSupplierSync sync,CancellationToken ct)=>
        {
            var supplier=(await masters.GetSuppliersAsync(empresaId,ct)).SingleOrDefault(s=>s.TerceroId==supplierId)
                ?? throw new ArgumentException("El proveedor no existe en esta empresa.");
            var settings=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Configura el destino y las cuentas de la integración contable de esta empresa.");
            if(input.Huella!=ZeusTransport.SupplierFingerprint(settings.Configuracion,supplier))throw new ArgumentException("El proveedor o la configuración contable cambió. Cierra y consulta de nuevo antes de enviar.");
            var attempt=Guid.NewGuid();
            async Task Audit(string operation,object details,CancellationToken token){
                await using var c=await connections.OpenAsync(empresaId,false,token);
                await using var q=ZeusRepository.Command(c,"INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen) VALUES(@E,@U,@Op,'ter.Tercero',@Id,@J,'ZEUS')",empresaId);
                ZeusRepository.Add(q,"@U",Convert.ToInt64(http.Items["UsuarioId"]));ZeusRepository.Add(q,"@Op",operation);ZeusRepository.Add(q,"@Id",supplierId.ToString());ZeusRepository.Add(q,"@J",JsonSerializer.Serialize(new{intento=attempt,datos=details}));
                await q.ExecuteNonQueryAsync(token);
            }
            await Audit("ZEUS_PROVEEDOR_SOLICITAR",new{proveedor=supplier.NumeroIdentificacion,destino=settings.Configuracion.BaseEsperada,parametros=input,zona=ZeusTransport.SupplierZone,segmento=ZeusTransport.SupplierSegment,categoriaFiscal=ZeusTransport.SupplierFiscalCategory},ct);
            ZeusSupplierSendResult result;
            var job=await sync.StartManualAsync(empresaId,supplierId,Convert.ToInt64(http.Items["UsuarioId"]),settings.Configuracion,ct);
            try{result=await transport.SendSupplierAsync(empresaId,settings.Configuracion,supplier,input,ct);}
            catch(SqlException){result=new("RECHAZADO",supplier.NumeroIdentificacion,"No se pudo abrir la conexión contable. Revisa la conexión privada y los permisos.");}
            catch(ArgumentException e){result=new("RECHAZADO",supplier.NumeroIdentificacion,e.Message);}
            catch(OperationCanceledException){result=new("INCIERTO",supplier.NumeroIdentificacion,"Se interrumpió el envío. Consulta el proveedor antes de repetir.");}
            using var auditTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try{await sync.FinishAsync(job,result,auditTimeout.Token);}
            catch(Exception e) when(e is SqlException or OperationCanceledException){
                result=result with{Mensaje=result.Mensaje+" No fue posible registrar la auditoría final en el ERP; conserva este resultado y consulta el proveedor antes de repetir."};
            }
            return Results.Ok(result);
        }).RequireErpPermission(admin);
        group.MapGet("/configuration",async(long empresaId,ZeusRepository repo,CancellationToken ct)=>
        {
            var result=await repo.SettingsAsync(empresaId,ct);
            return result is null?Results.NotFound():Results.Ok(result);
        }).RequireErpPermission(admin);
        group.MapGet("/supplier-accounts",async(long empresaId,ZeusRepository repo,ZeusTransport transport,CancellationToken ct)=>
        {
            var settings=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Guarda primero el destino contable con las aprobaciones desactivadas.");
            try{return Results.Ok(new{version=settings.Version,baseDatos=settings.Configuracion.BaseEsperada,cuentas=await transport.ChartAsync(empresaId,settings.Configuracion,ct,true)});}
            catch(SqlException){return Results.Json(new{error="No fue posible consultar las cuentas de proveedores en el sistema contable. Revisa la conexión y el permiso EXECUTE sobre dbo.SpMae_Maecont."},statusCode:502);}
        }).RequireErpPermission(admin);
        group.MapGet("/advance-accounts",async(long empresaId,ZeusRepository repo,ZeusTransport transport,CancellationToken ct)=>
        {
            var settings=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Guarda primero el destino contable de esta empresa.");
            try
            {
                var dimensions=await transport.AccountingDimensionsAsync(empresaId,settings.Configuracion,ct);
                return Results.Ok(new{version=settings.Version,baseDatos=settings.Configuracion.BaseEsperada,
                    cuentas=await transport.AdvanceAccountsAsync(empresaId,settings.Configuracion,ct),
                    centrosCosto=dimensions.CentrosCosto,cuentasRequierenCentroCosto=dimensions.CuentasRequierenCentroCosto});
            }
            catch(SqlException){return Results.Json(new{error="No se pudo consultar las cuentas de anticipos en el sistema contable."},statusCode:502);}
        }).RequireErpPermission(admin);
        group.MapPut("/configuration",async(long empresaId,ZeusSettingsRequest input,HttpContext http,ZeusRepository repo,ZeusTransport transport,CancellationToken ct)=>
        {
            if(input.Configuracion is null)throw new ArgumentException("Falta la configuración de empresa.");
            var destination=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Configura primero la conexión contable en Seguridad → Empresas.");
            if(destination.Configuracion.ServidorEsperado!=input.Configuracion.ServidorEsperado||destination.Configuracion.BaseEsperada!=input.Configuracion.BaseEsperada||destination.Configuracion.UsuarioZeus!=input.Configuracion.UsuarioZeus)
                throw new ArgumentException("La conexión y el usuario contable se administran en Seguridad → Empresas. Actualiza esta pantalla.");
            var account=ZeusJournal.GeneralSupplierAccount(input.Configuracion);
            if(account is not null)
            {
                try
                {
                    var chart=await transport.ChartAsync(empresaId,input.Configuracion,ct,true);
                    if(!chart.Any(a=>a.Codigo==account.Cuenta))throw new ArgumentException("La cuenta por pagar debe ser de detalle, habilitada y de proveedores en el plan de cuentas de esta empresa.");
                }
                catch(SqlException){return Results.Json(new{error="No se pudo validar la cuenta general en el sistema contable. No se guardaron cambios."},statusCode:502);}
            }
            var advanceAccounts=ZeusJournal.AdvanceConcepts.Select(concept=>ZeusJournal.GeneralAdvanceAccount(input.Configuracion,concept)).OfType<ZeusAccount>().ToArray();
            if(advanceAccounts.Select(a=>a.Cuenta).Distinct(StringComparer.Ordinal).Count()!=advanceAccounts.Length)
                throw new ArgumentException("Cada destino del anticipo debe usar una cuenta contable diferente.");
            if(advanceAccounts.Length>0)
            {
                try
                {
                    var chart=await transport.AdvanceAccountsAsync(empresaId,input.Configuracion,ct);
                    if(advanceAccounts.Any(account=>!chart.Any(a=>a.Codigo==account.Cuenta)))throw new ArgumentException("Cada cuenta de anticipo debe ser de detalle, habilitada y compatible con anticipos recibidos en el sistema contable.");
                }
                catch(SqlException){return Results.Json(new{error="No se pudo validar la cuenta de anticipos en el sistema contable. No se guardaron cambios."},statusCode:502);}
            }
            var receiptIncomes=new[]{
                (Account:ZeusJournal.GeneralLateInterestAccount(input.Configuracion),Name:"interés de mora"),
                (Account:ZeusJournal.GeneralMotorcycleRetentionIncomeAccount(input.Configuracion),Name:"otros ingresos")};
            foreach(var (income,name) in receiptIncomes)
            {
                if(income is null)continue;
                if(!income.Cuenta.StartsWith('4'))throw new ArgumentException($"El {name} debe ir a una cuenta de ingreso (clase 4).");
                try
                {
                    var chart=await transport.AdvanceAccountsAsync(empresaId,input.Configuracion,ct);
                    if(!chart.Any(a=>a.Codigo==income.Cuenta))
                        throw new ArgumentException($"La cuenta de {name} debe estar habilitada y ser de detalle en el sistema contable.");
                    var dimensions=await transport.AccountingDimensionsAsync(empresaId,input.Configuracion,ct);
                    if(!string.IsNullOrWhiteSpace(income.CentroCosto)&&!dimensions.CentrosCosto.Any(x=>x.Codigo==income.CentroCosto))
                        throw new ArgumentException($"El centro de costo de {name} no está habilitado en el catálogo contable.");
                    if(string.IsNullOrWhiteSpace(income.CentroCosto)&&dimensions.CuentasRequierenCentroCosto.Contains(income.Cuenta,StringComparer.OrdinalIgnoreCase))
                        throw new ArgumentException($"La cuenta de {name} exige centro de costo en el sistema contable.");
                }
                catch(SqlException){return Results.Json(new{error=$"No se pudo validar la cuenta de {name} en el sistema contable. No se guardaron cambios."},statusCode:502);}
            }
            var earlyDiscount=ZeusJournal.GeneralEarlyPaymentDiscountAccount(input.Configuracion);
            if(earlyDiscount is not null)
            {
                if(earlyDiscount.Cuenta[0] is not('4' or '5'))
                    throw new ArgumentException("El descuento por pronto pago debe usar una cuenta de clase 4 o 5 en el sistema contable.");
                try
                {
                    var chart=await transport.AdvanceAccountsAsync(empresaId,input.Configuracion,ct);
                    if(!chart.Any(a=>a.Codigo==earlyDiscount.Cuenta))
                        throw new ArgumentException("La cuenta de descuento por pronto pago debe estar habilitada y ser de detalle en el sistema contable.");
                    var dimensions=await transport.AccountingDimensionsAsync(empresaId,input.Configuracion,ct);
                    if(!string.IsNullOrWhiteSpace(earlyDiscount.CentroCosto)&&!dimensions.CentrosCosto.Any(x=>x.Codigo==earlyDiscount.CentroCosto))
                        throw new ArgumentException("El centro de costo del descuento por pronto pago no está habilitado en el catálogo contable.");
                    if(string.IsNullOrWhiteSpace(earlyDiscount.CentroCosto)&&dimensions.CuentasRequierenCentroCosto.Contains(earlyDiscount.Cuenta,StringComparer.OrdinalIgnoreCase))
                        throw new ArgumentException("La cuenta de descuento por pronto pago exige centro de costo en el sistema contable.");
                }
                catch(SqlException){return Results.Json(new{error="No se pudo validar la cuenta de descuento por pronto pago en el sistema contable. No se guardaron cambios."},statusCode:502);}
            }
            if(input.Configuracion.Cuentas.Any(a=>ZeusJournal.IsRetention(a.Concepto)))
            {
                try{input=input with{Configuracion=ZeusJournal.WithZeusRetentionRates(input.Configuracion,await transport.ChartAsync(empresaId,input.Configuracion,ct))};}
                catch(SqlException){return Results.Json(new{error="No se pudieron validar las cuentas de retenciones en el sistema contable. No se guardaron cambios."},statusCode:502);}
            }
            await repo.SaveSettingsAsync(empresaId,Convert.ToInt64(http.Items["UsuarioId"]),input,ct);return Results.NoContent();
        }).RequireErpPermission(admin);
        group.MapGet("/retention-accounts",async(long empresaId,ZeusRepository repo,ZeusTransport transport,CancellationToken ct)=>
        {
            var settings=await repo.SettingsAsync(empresaId,ct)??throw new ArgumentException("Guarda primero el destino contable de esta empresa.");
            try{return Results.Ok(new{version=settings.Version,baseDatos=settings.Configuracion.BaseEsperada,cuentas=await transport.ChartAsync(empresaId,settings.Configuracion,ct)});}
            catch(SqlException){return Results.Json(new{error="No se pudo consultar el plan de cuentas contables para las retenciones."},statusCode:502);}
        }).RequireErpPermission(admin);
        group.MapGet("/concepts",()=>Results.Ok(ZeusJournal.Concepts)).RequireErpPermission(admin);
        group.MapGet("/status",async(long empresaId,HttpContext http,AuthRepository auth,ZeusRepository repo,IConfiguration config,CancellationToken ct)=>
        {
            var user=Convert.ToInt64(http.Items["UsuarioId"]);
            if(!await CanTrackTransfers(auth,user,empresaId,ct)&&!await auth.HasPermissionAsync(user,empresaId,posting,ct)&&!await auth.HasPermissionAsync(user,empresaId,"TESORERIA.EGRESO.CONTABILIZAR",ct)&&!await auth.HasPermissionAsync(user,empresaId,"VENTAS.FACTURA.CONTABILIZAR",ct)&&!await auth.HasPermissionAsync(user,empresaId,"TESORERIA.RECIBO.CONTABILIZAR",ct))return Results.StatusCode(403);
            var settings=await repo.SettingsAsync(empresaId,ct);
            return Results.Ok(new {configurado=settings is not null,habilitado=settings?.Configuracion.Habilitado??false,despachadorActivo=config.GetValue<bool>("Zeus:Enabled")});
        });
        group.MapGet("/receipts",async(long empresaId,string? q,ZeusRepository repo,CancellationToken ct)=>Results.Ok(await repo.ReceiptsAsync(empresaId,q,ct))).RequireErpPermission(posting);
        group.MapGet("/inventory-article-postings",async(long empresaId,string? q,int? page,ZeusInventoryArticleTrackingRepository tracking,CancellationToken ct)=>
            Results.Ok(await tracking.ListAsync(empresaId,q,page??1,ct)))
            .RequireErpPermission(admin,"MAESTROS.ARTICULO.ADMINISTRAR","COMPRAS.DOCUMENTO.CREAR",posting);
        group.MapPost("/connection/check",async(long empresaId,ZeusRepository repo,ZeusTransport transport,CancellationToken ct)=>
        {
            var settings=await repo.SettingsAsync(empresaId,ct) ?? throw new ArgumentException("Configura primero la empresa.");
            try { return Results.Ok(await transport.CheckAsync(empresaId,settings.Configuracion,ct)); }
            catch(SqlException) { return Results.Json(new {error="No se pudo verificar la conexión o el contrato de integración contable."},statusCode:502); }
        }).RequireErpPermission(admin);
        group.MapPost("/receipts/{receiptId:long}/preview",async(long empresaId,long receiptId,ZeusPreviewRequest input,HttpContext http,ZeusRepository repo,CancellationToken ct)=>
            Results.Ok(await repo.PreviewAsync(empresaId,receiptId,input,ct,Convert.ToInt64(http.Items["UsuarioId"])))).RequireErpPermission(posting);
        group.MapPost("/receipts/{receiptId:long}/approve",async(long empresaId,long receiptId,ZeusApproveRequest input,HttpContext http,ZeusRepository repo,CancellationToken ct)=>
        {
            var id=await repo.ApproveAsync(empresaId,receiptId,Convert.ToInt64(http.Items["UsuarioId"]),input,ct);
            return Results.Accepted($"/api/v1/companies/{empresaId}/zeus/jobs",new {envioId=id});
        }).RequireErpPermission(posting);
        group.MapGet("/jobs",async(long empresaId,string? estado,int? offset,bool? pendientes,HttpContext http,AuthRepository auth,ZeusRepository repo,CancellationToken ct)=>{
            if(!http.Items.TryGetValue("UsuarioId",out var user))return Results.Unauthorized();
            var receipts=await auth.HasPermissionAsync(Convert.ToInt64(user),empresaId,posting,ct)
                ||await auth.HasPermissionAsync(Convert.ToInt64(user),empresaId,"INVENTARIO.AJUSTE.REVERSAR",ct);
            var payments=await auth.HasPermissionAsync(Convert.ToInt64(user),empresaId,"TESORERIA.EGRESO.CONTABILIZAR",ct);
            var sales=await auth.HasPermissionAsync(Convert.ToInt64(user),empresaId,"VENTAS.FACTURA.CONTABILIZAR",ct);
            var cash=await auth.HasPermissionAsync(Convert.ToInt64(user),empresaId,"TESORERIA.RECIBO.CONTABILIZAR",ct);
            var transfers=await CanTrackTransfers(auth,Convert.ToInt64(user),empresaId,ct);
            if(!receipts&&!payments&&!sales&&!cash&&!transfers)return Results.StatusCode(403);
            return Results.Ok(await repo.ListAsync(empresaId,estado,offset??0,ct,pendientes??false,receipts,payments,sales,cash,transfers));
        });
        group.MapGet("/transfers/{id:long}/status",async(long empresaId,long id,ZeusRepository repo,CancellationToken ct) =>
            Results.Ok(await repo.TransferStatusAsync(empresaId,id,ct))).RequireErpPermission(dispatchTransfer,receiveTransfer,admin);
        group.MapPost("/transfers/{id:long}/retry",async(long empresaId,long id,HttpContext http,ZeusRepository repo,CancellationToken ct) =>
        {
            try { return Results.Ok(await repo.RetryTransferAsync(empresaId,id,Convert.ToInt64(http.Items["UsuarioId"]),ct)); }
            catch(ArgumentException error) { return Results.BadRequest(new {error=error.Message}); }
        }).RequireErpPermission(dispatchTransfer,receiveTransfer,admin);
        group.MapPost("/transfers/{id:long}/reconcile",async(long empresaId,long id,ZeusRepository repo,ZeusTransport transport,CancellationToken ct) =>
        {
            try
            {
                var job=await repo.UncertainTransferAsync(empresaId,id,ct);
                var result=await transport.ReconcileAsync(empresaId,job.Snapshot,job.Key,ct);
                if(result.Estado=="CONTABILIZADO") await repo.FinishTransferAsync(job,result,ct);
                return Results.Ok(result);
            }
            catch(ArgumentException error) { return Results.BadRequest(new {error=error.Message}); }
            catch(Exception error) when(error is SqlException or InvalidOperationException)
            {
                return Results.Json(new {error="No se pudo confirmar el comprobante. El envío conserva su estado incierto."},statusCode:502);
            }
        }).RequireErpPermission(admin);
        group.MapPost("/receipts/{receiptId:long}/send-automatic",async(long empresaId,long receiptId,HttpContext http,ZeusRepository repo,CancellationToken ct)=>
            Results.Ok(await repo.RetryAutomaticAsync(empresaId,receiptId,Convert.ToInt64(http.Items["UsuarioId"]),ct))).RequireErpPermission(posting);
        group.MapGet("/receipts/{receiptId:long}/status",async(long empresaId,long receiptId,ZeusRepository repo,CancellationToken ct)=>
            Results.Ok(await repo.ReceiptStatusAsync(empresaId,receiptId,ct))).RequireErpPermission(posting);
        group.MapPost("/jobs/{id:long}/reconcile",async(long empresaId,long id,ZeusRepository repo,ZeusTransport transport,ZeusInventoryReceiptTransport inventoryTransport,CancellationToken ct)=>
        {
            var job=await repo.UncertainAsync(empresaId,id,ct);
            try
            {
                if(job.Inventory is { } inventory)
                {
                    var confirmed=await inventoryTransport.ReconcileAsync(empresaId,job.Key,inventory,ct);
                    if(confirmed.Estado=="CONTABILIZADO")
                        await repo.FinishAsync(empresaId,id,confirmed.Estado,confirmed.Fuente,confirmed.Documento,null,ct,confirmed.Consecutivo);
                    return Results.Ok(confirmed);
                }
                var result=await transport.ReconcileAsync(empresaId,job.Accounting??throw new ArgumentException("El envío no conserva los datos para conciliar."),job.Key,ct);
                if(result.Estado=="CONTABILIZADO") await repo.FinishAsync(empresaId,id,result.Estado,result.Fuente,result.Documento,null,ct);
                return Results.Ok(result);
            }
            catch(SqlException) { return Results.Json(new {error="El envío sigue sin confirmar. Concilia el comprobante en el sistema contable."},statusCode:502); }
        }).RequireErpPermission(admin);
    }
}

public sealed class ZeusWorker(IServiceScopeFactory scopes,IConfiguration configuration,ILogger<ZeusWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if(configuration.GetValue<bool>("Zeus:Enabled"))
                {
                    using var scope=scopes.CreateScope();var repo=scope.ServiceProvider.GetRequiredService<ZeusRepository>();
                    var job=await repo.ClaimAsync(stoppingToken);
                    if(job is { } j)
                    {
                        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);deadline.CancelAfter(TimeSpan.FromMinutes(3));
                        if(j.Accounting is { } accounting)
                        {
                            var result=await repo.SupplierStillSendingAsync(j.Company,accounting.Origen.ProveedorId,deadline.Token)
                                ? new ZeusResult("PENDIENTE",Error:"El comprobante está pendiente de que se confirme la sincronización del proveedor.")
                                : await repo.EligibleAsync(j.Company,accounting,deadline.Token)
                                ? await scope.ServiceProvider.GetRequiredService<ZeusTransport>().SendAsync(j.Company,accounting,j.Key,deadline.Token)
                                : new ZeusResult("RECHAZADO",Error:"La entrada o su configuración cambiaron. Genera y revisa una nueva vista previa.");
                            using var finish=new CancellationTokenSource(TimeSpan.FromSeconds(15));
                            await repo.FinishAsync(j.Company,j.Id,result.Estado,result.Fuente,result.Documento,result.Error,finish.Token);
                        }
                        else
                        {
                            using var finish=new CancellationTokenSource(TimeSpan.FromSeconds(15));
                            await repo.FinishAsync(j.Company,j.Id,"REQUIERE_REVISION",null,null,"La entrada requiere revisar los datos del envío.",finish.Token);
                        }
                    }
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            catch(Exception e) { logger.LogWarning("El despachador Zeus requiere revisión ({Type}). Los envíos interrumpidos no se reenvían automáticamente.",e.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(10),stoppingToken); }
            catch(OperationCanceledException) { break; }
        }
    }
}
