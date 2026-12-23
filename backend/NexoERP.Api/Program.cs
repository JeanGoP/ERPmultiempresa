using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using NexoERP.Api.AdvancedControls;
using NexoERP.Api.Data;
using NexoERP.Api.Inventory;
using NexoERP.Api.MasterData;
using NexoERP.Api.Purchasing;
using NexoERP.Api.Production;
using NexoERP.Api.Security;
using NexoERP.Api.Zeus;
using NexoERP.Api.Treasury;
using NexoERP.Api.Sales;
using NexoERP.Api.CrmIntegration;
using NexoERP.Api.Accounting;

LoadDotEnv();
var builder = WebApplication.CreateBuilder(args);
var configuredConnectionString=builder.Configuration.GetConnectionString("NexoErp");
if(string.IsNullOrWhiteSpace(configuredConnectionString)) throw new InvalidOperationException("Falta configurar ConnectionStrings__NexoErp para la base del ERP.");
var configuredDatabase=new SqlConnectionStringBuilder(configuredConnectionString);
var usesLocalDb=configuredDatabase.DataSource.Contains("(localdb)",StringComparison.OrdinalIgnoreCase);
if(usesLocalDb&&!builder.Configuration.GetValue<bool>("Database:AllowLocalDb"))
    throw new InvalidOperationException("Esta instalación no permite LocalDB. Configura ConnectionStrings__NexoErp con la instancia SQL Server compartida antes de iniciar la API.");
builder.Services.AddSingleton<TenantConnectionFactory>();
builder.Services.AddScoped<InventoryRepository>();
builder.Services.AddScoped<InventoryOperationsRepository>();
builder.Services.AddScoped<AdvancedControlsRepository>();
builder.Services.AddScoped<MasterDataRepository>();
builder.Services.AddScoped<ArticlePriceListRepository>();
builder.Services.AddScoped<CustomerRepository>();
builder.Services.AddScoped<CrmApprovedCreditRepository>();
builder.Services.AddScoped<CrmCatalogRepository>();
builder.Services.AddHttpClient("CrmIntegrationVerification", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<CustomerCashRepository>();
builder.Services.AddScoped<CashReceiptReversalRepository>();
builder.Services.AddScoped<SalesInvoiceRepository>();
builder.Services.AddScoped<SalesPriceApprovalRepository>();
builder.Services.AddScoped<PortfolioRefinancingRepository>();
builder.Services.AddScoped<SalesConceptRepository>();
builder.Services.AddScoped<PortfolioTypeRepository>();
builder.Services.AddScoped<CustomerPostingQueue>();
builder.Services.AddHostedService<CustomerPostingWorker>();
builder.Services.AddHostedService<CustomerZeusWorker>();
builder.Services.AddScoped<BrandCatalogRepository>();
builder.Services.AddScoped<PurchasingRepository>();
builder.Services.AddScoped<PurchaseEntryReversalRepository>();
builder.Services.AddHostedService<ZeusPurchaseEntryReversalWorker>();
builder.Services.AddScoped<AccountingReports>();
builder.Services.AddScoped<CashReport>();
builder.Services.AddScoped<PortfolioCollectionReport>();
builder.Services.AddScoped<BankReport>();
builder.Services.AddScoped<ConsolidatedInventoryReport>();
builder.Services.AddScoped<CommercialStatisticsReport>();
builder.Services.AddScoped<SalesProfitabilityReport>();
builder.Services.AddScoped<WeeklyReportConfiguration>();
builder.Services.AddScoped<WeeklyNexoReport>();
builder.Services.AddScoped<WeeklyZeusReport>();
builder.Services.AddScoped<WeeklyManagementReport>();
builder.Services.AddScoped<ZeusHistoricalPortfolio>();
builder.Services.AddScoped<DisbursementRepository>();
builder.Services.AddScoped<DisbursementPosting>();
builder.Services.AddScoped<DisbursementDocumentReader>();
builder.Services.AddScoped<DisbursementQueue>();
builder.Services.AddSingleton<IDisbursementCheck>(sp=>sp.GetRequiredService<ZeusTransport>());
builder.Services.AddHostedService<DisbursementWorker>();
builder.Services.AddScoped<AuthRepository>();
builder.Services.AddScoped<SecurityAdminRepository>();
builder.Services.Configure<OutboxOptions>(builder.Configuration.GetSection("Outbox"));
builder.Services.AddHttpClient(nameof(OutboxDispatcherService),client=>client.Timeout=TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<ProductionOperationsRepository>();
builder.Services.AddSingleton<OperationalMetrics>();
builder.Services.AddHostedService<OutboxDispatcherService>();
builder.Services.AddProblemDetails();
builder.Services.AddZeus();
// Fuera de publish: estas claves deben sobrevivir a despliegues y respaldarse.
var keyFolder=builder.Configuration["Zeus:KeyRingPath"]??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NexoERP","ZeusKeys");
if(!Path.IsPathRooted(keyFolder)||Path.GetFullPath(keyFolder).StartsWith(Path.GetFullPath(AppContext.BaseDirectory),StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Zeus:KeyRingPath debe ser una ruta absoluta privada y persistente fuera de la carpeta publicada.");
var dataProtection=builder.Services.AddDataProtection().SetApplicationName("NexoERP.Zeus.Credentials").PersistKeysToFileSystem(new DirectoryInfo(keyFolder));
if(OperatingSystem.IsWindows())dataProtection.ProtectKeysWithDpapi();

var app = builder.Build();
const string ReleaseVersion="2026.12.21.3";
app.UseExceptionHandler();

app.Use(async (context,next) =>
{
    var metrics=context.RequestServices.GetRequiredService<OperationalMetrics>();
    var timer=Stopwatch.StartNew();
    var supplied=context.Request.Headers["X-Correlation-ID"].ToString();
    if(!string.IsNullOrWhiteSpace(supplied)) context.TraceIdentifier=supplied[..Math.Min(supplied.Length,100)];
    context.Response.Headers["X-Correlation-ID"]=context.TraceIdentifier;
    try { await next(); }
    finally { timer.Stop();metrics.RecordRequest(timer.Elapsed,context.Response.StatusCode>=500); }
});

app.Use(async (context,next) =>
{
    try { await next(); }
    catch(SqlException error)
    {
        if(context.Response.HasStarted) throw;
        var retryable=error.Number is 1205 or 1222;
        context.Response.StatusCode=error.Number is 2601 or 2627 or 1205 or 1222 || error.Number is >= 51000 and <= 52999
            ? StatusCodes.Status409Conflict : StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new
        {
            error=context.Response.StatusCode==500?"Ocurrio un error interno al procesar la operacion.":error.Message,
            code=error.Number,
            retryable,
            correlationId=context.TraceIdentifier
        });
    }
});

app.Use(async (context,next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1/integrations/crm") && context.Request.Method == "POST")
        context.Request.EnableBuffering();
    if (context.Request.Path.StartsWithSegments("/api/v1/health") || context.Request.Path.StartsWithSegments("/api/v1/auth/login")
        || context.Request.Path.Equals("/api/v1/integrations/crm/approved-credits", StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.Equals("/api/v1/integrations/crm/companies", StringComparison.OrdinalIgnoreCase)
        || (context.Request.Method == "POST" && context.Request.Path.Equals("/api/v1/integrations/crm/catalog", StringComparison.OrdinalIgnoreCase)))
    {
        await next();
        return;
    }
    var authorization=context.Request.Headers.Authorization.ToString();
    if(!authorization.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode=StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error="Se requiere una sesión válida." });
        return;
    }
    var auth=context.RequestServices.GetRequiredService<AuthRepository>();
    var user=await auth.ValidateAsync(authorization[7..].Trim(),context.RequestAborted);
    if(user is null)
    {
        context.Response.StatusCode=StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error="La sesión expiró o fue revocada." });
        return;
    }
    context.Items["UsuarioId"]=user.UsuarioId;
    context.Items["EsSuperAdministrador"]=user.EsSuperAdministrador;
    if(context.Request.RouteValues.TryGetValue("empresaId",out var rawEmpresa) && long.TryParse(Convert.ToString(rawEmpresa),out var empresaId)
       && !user.EsSuperAdministrador && !await auth.HasCompanyAccessAsync(user.UsuarioId,empresaId,context.RequestAborted))
    {
        context.Response.StatusCode=StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { error="El usuario no tiene acceso a la empresa solicitada." });
        return;
    }
    await next();
});

app.MapGet("/api/v1/health", async (TenantConnectionFactory connections, CancellationToken cancellationToken) =>
{
    await using var connection = await connections.OpenAsync(null, true, cancellationToken);
    await using var command = connection.CreateCommand();
    command.CommandText = "SELECT COUNT(*) FROM core.SchemaMigration;";
    var migrations = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    var target=$"{connection.DataSource}|{connection.Database}".ToUpperInvariant();
    var databaseFingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(target)))[..12];
    var databaseMode=usesLocalDb?"localdb":"sqlserver";
    return Results.Ok(new { status = "ok", database = "connected", databaseMode, databaseFingerprint, migrations, release=ReleaseVersion });
});
app.MapGet("/api/v1/health/live",()=>Results.Ok(new { status="live",utc=DateTime.UtcNow }));
app.MapGet("/api/v1/health/ready",async(ProductionOperationsRepository operations,IOptions<OutboxOptions> options,CancellationToken ct)=>
{
    var health=await operations.GetPlatformHealthAsync(ct);var ready=health.Migrations>=41&&health.DiscardedOutbox==0;
    var productionIntegration=string.Equals(options.Value.DeliveryMode,"Webhook",StringComparison.OrdinalIgnoreCase)&&Uri.IsWellFormedUriString(options.Value.WebhookUrl,UriKind.Absolute);
    return Results.Json(new { status=ready?"ready":"degraded",database="connected",health.Migrations,health.PendingOutbox,health.DiscardedOutbox,health.OldestPendingUtc,integrationMode=options.Value.DeliveryMode,productionIntegration },statusCode:ready?200:503);
});

app.MapPost("/api/v1/integrations/crm/approved-credits", async (
    CrmApprovedCreditInput input, HttpContext context, IConfiguration configuration,
    CrmApprovedCreditRepository credits, CancellationToken ct) =>
{
    if (!await IsAuthorizedCrmIntegrationAsync(context, ct)) return Results.Unauthorized();
    if (input.CrmCompanyId == Guid.Empty || input.ErpCompanyId < 1
        || CrmApprovedCreditRepository.Digits(input.CompanyNit ?? "").Length < 6)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (input.EventId == Guid.Empty || input.ApplicationId == Guid.Empty || string.IsNullOrWhiteSpace(input.ApplicationNumber)
        || input.ApplicationNumber.Length > 40 || input.Customer is null
        || string.IsNullOrWhiteSpace(input.Customer.IdentificationNumber) || string.IsNullOrWhiteSpace(input.Customer.Name)
        || input.Items is null || input.Items.Length == 0 || input.Items.Length > 100
        || input.Items.Any(item => string.IsNullOrWhiteSpace(item.Reference) || string.IsNullOrWhiteSpace(item.Name)
            || item.Price < 0 || item.Quantity < 1)
        || input.ApprovedAmount <= 0 || input.DownPayment < 0 || input.DownPayment > input.ApprovedAmount
        || input.FinancedAmount != input.ApprovedAmount - input.DownPayment || input.TermMonths < 1)
        return Results.BadRequest(new { error = "Datos de crédito aprobado incompletos o inválidos." });
    try
    {
        var receipt = await credits.ReceiveAsync(input, ct);
        if (receipt is null) return Results.Conflict(new { error = "El NIT no corresponde a una empresa activa del ERP." });
        return receipt.AlreadyReceived ? Results.Ok(receipt) : Results.Created($"/api/v1/integrations/crm/approved-credits/{receipt.ReceiptId}", receipt);
    }
    catch (InvalidOperationException error) { return Results.Conflict(new { error = error.Message }); }
});
app.MapGet("/api/v1/integrations/crm/companies", async (
    HttpContext context, IConfiguration configuration, CrmApprovedCreditRepository credits, CancellationToken ct) =>
{
    if (!await IsAuthorizedCrmIntegrationAsync(context, ct)) return Results.Unauthorized();
    return Results.Ok(await credits.AvailableCompaniesAsync(ct));
});
app.MapPost("/api/v1/integrations/crm/catalog", async (
    HttpContext context, CrmCatalogRequest request, CrmCatalogRepository catalog, CancellationToken ct) =>
{
    if (!await IsAuthorizedCrmIntegrationAsync(context, ct)) return Results.Unauthorized();
    try
    {
        var items = await catalog.SearchAsync(request, ct);
        if (items is null) return Results.StatusCode(StatusCodes.Status403Forbidden);
        // The echo lets CRM reject an older ERP returning a regular search page instead of a sync page.
        return request.SyncAfterId is long cursor ? Results.Ok(new { items, syncAfterId = cursor }) : Results.Ok(new { items });
    }
    catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
});
app.MapGet("/api/v1/companies/{empresaId:long}/crm-approved-credits", async (
    long empresaId, CrmApprovedCreditRepository credits, CancellationToken ct) =>
    Results.Ok(await credits.ListAsync(empresaId, ct))).RequireErpPermission("VENTAS.FACTURA.CONTABILIZAR");

app.MapPost("/api/v1/auth/login", async (LoginRequest input,HttpContext context,AuthRepository auth,CancellationToken cancellationToken) =>
{
    if(string.IsNullOrWhiteSpace(input.Correo) || string.IsNullOrEmpty(input.Password))
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["credenciales"]=["Correo y contraseña son obligatorios."] });
    try
    {
        var result=await auth.LoginAsync(input,context.Connection.RemoteIpAddress?.ToString(),cancellationToken);
        return result is null?Results.Unauthorized():Results.Ok(result);
    }
    catch(InvalidOperationException error){return Results.Conflict(new {error=error.Message});}
});

app.MapGet("/api/v1/auth/me",async(HttpContext context,AuthRepository auth,CancellationToken ct)=>
{
    var userId=Convert.ToInt64(context.Items["UsuarioId"]);
    var superAdmin=context.Items["EsSuperAdministrador"] is true;
    var companies=await auth.GetCompaniesAsync(userId,ct);
    if(!superAdmin&&companies.Count!=1) return Results.Json(new {error="Tu usuario no tiene una única empresa activa asignada. Contacta al superadministrador."},statusCode:403);
    return Results.Ok(new {usuarioId=userId,esSuperAdministrador=superAdmin,empresaId=superAdmin?(long?)null:companies[0].EmpresaId});
});

app.MapGet("/api/v1/companies", async (HttpContext context,AuthRepository auth,CancellationToken cancellationToken) =>
    Results.Ok(await auth.GetCompaniesAsync(Convert.ToInt64(context.Items["UsuarioId"]),cancellationToken)));
app.MapPost("/api/v1/companies",async(CreateCompanyRequest input,HttpContext context,AuthRepository auth,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Nit)||string.IsNullOrWhiteSpace(input.RazonSocial))
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["empresa"]=["Código, NIT y razón social son obligatorios."] });
    if(input.Codigo.Trim().Length>20||input.Nit.Trim().Length>20||input.RazonSocial.Trim().Length>200)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["empresa"]=["Uno de los campos excede la longitud permitida."] });
    try
    {
        var created=await auth.CreateCompanyAsync(Convert.ToInt64(context.Items["UsuarioId"]),input,ct);
        return Results.Created($"/api/v1/companies/{created.EmpresaId}",created);
    }
    catch(ArgumentException error)
    {
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["empresa"]=[error.Message] });
    }
    catch(SqlException error) when(error.Number is 2601 or 2627)
    {
        return Results.Conflict(new { error="Ya existe una empresa con el mismo código o NIT." });
    }
    catch(SqlException error)
    {
        app.Logger.LogError(error,"No fue posible crear la empresa desde el aprovisionamiento global.");
        return Results.Json(new { error="SQL Server rechazó la creación de la empresa.",code=$"SQL-{error.Number}",release=ReleaseVersion },statusCode:StatusCodes.Status500InternalServerError);
    }
}).RequireSuperAdministrator();
app.MapPost("/api/v1/companies/{empresaId:long}/setup/operational-defaults",async(long empresaId,HttpContext context,AuthRepository auth,CancellationToken ct)=>
    Results.Ok(await auth.EnsureOperationalDefaultsAsync(empresaId,Convert.ToInt64(context.Items["UsuarioId"]),ct))).RequireSuperAdministrator();
app.MapGet("/api/v1/companies/{empresaId:long}/operations/status",async(long empresaId,ProductionOperationsRepository operations,OperationalMetrics metrics,CancellationToken ct)=>Results.Ok(new { company=await operations.GetCompanyStatusAsync(empresaId,ct),runtime=metrics.Snapshot() })).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/operations/alerts",async(long empresaId,ProductionOperationsRepository operations,CancellationToken ct)=>Results.Ok(await operations.GetAlertsAsync(empresaId,ct))).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapPost("/api/v1/companies/{empresaId:long}/operations/outbox/{eventId:long}/retry",async(long empresaId,long eventId,ProductionOperationsRepository operations,CancellationToken ct)=>{await operations.RetryAsync(empresaId,eventId,ct);return Results.Accepted();}).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");

app.MapGet("/api/v1/companies/{empresaId:long}/security/users",async(long empresaId,SecurityAdminRepository security,CancellationToken ct)=>Results.Ok(await security.GetUsersAsync(empresaId,ct))).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/security/roles",async(long empresaId,SecurityAdminRepository security,CancellationToken ct)=>Results.Ok(await security.GetRolesAsync(ct))).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/security/permissions",async(long empresaId,SecurityAdminRepository security,CancellationToken ct)=>Results.Ok(await security.GetPermissionsCatalogAsync(ct))).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapPost("/api/v1/companies/{empresaId:long}/security/users",async(long empresaId,CreateSecurityUserRequest input,HttpContext context,SecurityAdminRepository security,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Correo)||!input.Correo.Contains('@')||string.IsNullOrWhiteSpace(input.NombreCompleto)||string.IsNullOrEmpty(input.Password)||input.Password.Length<10||input.RolIds is null||input.RolIds.Count==0)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["usuario"]=["Correo, nombre, contraseña de mínimo 10 caracteres y al menos un rol son obligatorios."] });
    try { var result=await security.CreateUserAsync(empresaId,Convert.ToInt64(context.Items["UsuarioId"]),input,ct);return Results.Created($"/api/v1/companies/{empresaId}/security/users/{result.User.UsuarioId}",new { user=result.User,usuarioExistente=result.UsuarioExistente }); }
    catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
    catch(SqlException error) when(error.Number is 2601 or 2627){return Results.Conflict(new { error="Ya existe un usuario o asignación con esos datos." });}
}).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapPut("/api/v1/companies/{empresaId:long}/security/users/{userId:long}",async(long empresaId,long userId,UpdateSecurityUserRequest input,HttpContext context,SecurityAdminRepository security,CancellationToken ct)=>
{
    if(input.RolIds is null||input.RolIds.Count==0)return Results.ValidationProblem(new Dictionary<string,string[]> { ["roles"]=["Selecciona al menos un rol."] });
    try{return Results.Ok(await security.UpdateUserAsync(empresaId,userId,Convert.ToInt64(context.Items["UsuarioId"]),input,ct));}
    catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
}).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapPut("/api/v1/companies/{empresaId:long}/security/users/{userId:long}/password",async(long empresaId,long userId,ResetSecurityPasswordRequest input,HttpContext context,SecurityAdminRepository security,CancellationToken ct)=>
{
    if(string.IsNullOrEmpty(input.Password)||input.Password.Length<10)return Results.ValidationProblem(new Dictionary<string,string[]> { ["password"]=["La nueva contraseña debe tener mínimo 10 caracteres."] });
    try{await security.ResetPasswordAsync(empresaId,userId,Convert.ToInt64(context.Items["UsuarioId"]),context.Items["EsSuperAdministrador"] is true,input.Password,ct);return Results.NoContent();}
    catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
}).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapPost("/api/v1/companies/{empresaId:long}/security/roles",async(long empresaId,SaveSecurityRoleRequest input,HttpContext context,SecurityAdminRepository security,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Nombre)||input.Codigo.Trim().Length>50||input.Nombre.Trim().Length>100)return Results.ValidationProblem(new Dictionary<string,string[]> { ["rol"]=["Código y nombre de rol son obligatorios."] });
    try{return Results.Ok(await security.SaveRoleAsync(empresaId,null,Convert.ToInt64(context.Items["UsuarioId"]),input,ct));}catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
}).RequireSuperAdministrator();
app.MapPut("/api/v1/companies/{empresaId:long}/security/roles/{roleId:long}",async(long empresaId,long roleId,SaveSecurityRoleRequest input,HttpContext context,SecurityAdminRepository security,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Nombre))return Results.ValidationProblem(new Dictionary<string,string[]> { ["rol"]=["Código y nombre de rol son obligatorios."] });
    try{return Results.Ok(await security.SaveRoleAsync(empresaId,roleId,Convert.ToInt64(context.Items["UsuarioId"]),input,ct));}catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
}).RequireSuperAdministrator();

app.MapGet("/api/v1/companies/{empresaId:long}/warehouses", async (long empresaId, ZeusInventoryWarehouseCatalog inventory, CancellationToken cancellationToken) =>
    Results.Ok(await inventory.SelectableAsync(empresaId, cancellationToken)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/warehouse-catalog", async (long empresaId,ZeusInventoryWarehouseCatalog inventory,CancellationToken ct) =>
    Results.Ok(await inventory.ListAsync(empresaId,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/inventory/warehouse-catalog/sync", async (long empresaId,ZeusInventoryWarehouseCatalog inventory,HttpContext http,CancellationToken ct) =>
    Results.Ok(await inventory.SyncAsync(empresaId,Convert.ToInt64(http.Items["UsuarioId"]),ct)))
    .RequireErpPermission("MAESTROS.INVENTARIO.ADMINISTRAR","SEGURIDAD.PERMISOS.ADMINISTRAR");
app.MapPost("/api/v1/companies/{empresaId:long}/inventory/warehouse-catalog/link", async (long empresaId,LinkExternalInventoryWarehouse input,ZeusInventoryWarehouseCatalog inventory,HttpContext http,CancellationToken ct) =>
{
    try { return Results.Ok(await inventory.LinkAsync(empresaId,Convert.ToInt64(http.Items["UsuarioId"]),input,ct)); }
    catch (ArgumentException error) { return Results.BadRequest(new{error=error.Message}); }
    catch (SqlException error) when(error.Number is 52030 or 52160) { return Results.Conflict(new{error=error.Message}); }
    catch (SqlException) { return Results.Json(new{error="No se pudo vincular la bodega del catálogo de inventario."},statusCode:502); }
}).RequireErpPermission("MAESTROS.INVENTARIO.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/inventory-periods", async (long empresaId,InventoryRepository inventory,CancellationToken cancellationToken) =>
    Results.Ok(await inventory.GetPeriodsAsync(empresaId,cancellationToken)));
app.MapGet("/api/v1/companies/{empresaId:long}/accounting-periods", async (long empresaId,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
    Results.Ok(await purchasing.GetAccountingPeriodsAsync(empresaId,cancellationToken)));
app.MapGet("/api/v1/companies/{empresaId:long}/accounting-accounts", async (long empresaId,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
    Results.Ok(await purchasing.GetAccountingAccountsAsync(empresaId,cancellationToken)));

app.MapGet("/api/v1/companies/{empresaId:long}/master-data/suppliers", async (long empresaId,MasterDataRepository masters,CancellationToken ct) => Results.Ok(await masters.GetSuppliersAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/master-data/units", async (long empresaId,MasterDataRepository masters,CancellationToken ct) => Results.Ok(await masters.GetUnitsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/master-data/articles", async (long empresaId,MasterDataRepository masters,CancellationToken ct) => Results.Ok(await masters.GetArticlesAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/master-data/price-list", async (
    long empresaId, ArticlePriceListRepository prices, CancellationToken ct) =>
        Results.Ok(new { items = await prices.ListAsync(empresaId, ct) }))
    .RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");
app.MapPut("/api/v1/companies/{empresaId:long}/master-data/price-list", async (
    long empresaId, ArticlePriceListUpdate input, HttpContext context, ArticlePriceListRepository prices, CancellationToken ct) =>
{
    try
    {
        var result = await prices.UpdateAsync(empresaId, Convert.ToInt64(context.Items["UsuarioId"]), input, ct);
        return result.Conflicts.Count == 0 ? Results.Ok(new { updated = result.Updated })
            : Results.Conflict(new { error = "Algunos artículos no están activos o cambiaron de precio. Recarga la lista y revisa el lote.", conflicts = result.Conflicts });
    }
    catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/master-data/brands",async(long empresaId,BrandCatalogRepository brands,CancellationToken ct)=>Results.Ok(await brands.ListAsync(empresaId,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/master-data/brands/recognize",async(long empresaId,RecognizeBrandsRequest input,BrandCatalogRepository brands,CancellationToken ct)=>
{
    if(input.Descripciones is null || input.Descripciones.Length>1000 || input.Descripciones.Any(x=>x is null || x.Length>300))
        return Results.BadRequest(new {error="Envía hasta 1000 descripciones, de máximo 300 caracteres cada una."});
    if(input.Codigos is not null && (input.Codigos.Length!=input.Descripciones.Length || input.Codigos.Any(x=>x?.Length>100)))
        return Results.BadRequest(new {error="Envía un código por descripción, de máximo 100 caracteres."});
    return Results.Ok(await brands.RecognizeAsync(empresaId,input.Descripciones,input.Codigos,ct));
});
app.MapPost("/api/v1/companies/{empresaId:long}/master-data/brands",async(long empresaId,SaveBrandRequest input,HttpContext context,BrandCatalogRepository brands,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Nombre)||input.Nombre.Length>100)return Results.BadRequest(new {error="Nombre de marca obligatorio, máximo 100 caracteres."});
    try{return Results.Ok(new {id=await brands.SaveAsync(empresaId,null,input,Convert.ToInt64(context.Items["UsuarioId"]),ct)});}
    catch(SqlException e) when(e.Number is 2601 or 2627){return Results.Conflict(new {error="Ya existe una marca con ese nombre en esta empresa."});}
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");
app.MapPut("/api/v1/companies/{empresaId:long}/master-data/brands/{id:long}",async(long empresaId,long id,SaveBrandRequest input,HttpContext context,BrandCatalogRepository brands,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Nombre)||input.Nombre.Length>100)return Results.BadRequest(new {error="Nombre de marca obligatorio, máximo 100 caracteres."});
    try{return Results.Ok(new {id=await brands.SaveAsync(empresaId,id,input,Convert.ToInt64(context.Items["UsuarioId"]),ct)});}
    catch(SqlException e) when(e.Number is 2601 or 2627){return Results.Conflict(new {error="Ya existe una marca con ese nombre en esta empresa."});}
    catch(SqlException e) when(e.Number==51630){return Results.NotFound(new {error="Marca no encontrada en esta empresa."});}
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/master-data/item-mappings", async (long empresaId,long? terceroId,MasterDataRepository masters,CancellationToken ct) => Results.Ok(await masters.GetMappingsAsync(empresaId,terceroId,ct)));

app.MapPost("/api/v1/companies/{empresaId:long}/master-data/suppliers", async (long empresaId,SaveSupplierRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.NumeroIdentificacion)||string.IsNullOrWhiteSpace(input.RazonSocial)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["proveedor"]=["Identificación y razón social son obligatorias."] });
    return Results.Ok(await masters.SaveSupplierAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("MAESTROS.PROVEEDOR.ADMINISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/master-data/suppliers/from-xml", async (long empresaId,SaveSupplierRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.NumeroIdentificacion)||string.IsNullOrWhiteSpace(input.RazonSocial)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["proveedor"]=["El XML debe informar identificación y razón social del proveedor."] });
    return Results.Ok(await masters.SaveSupplierAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct,fromXml:true));
}).RequireErpPermission("COMPRAS.DOCUMENTO.CREAR");

app.MapPut("/api/v1/companies/{empresaId:long}/master-data/suppliers/{terceroId:long}", async (long empresaId,long terceroId,SaveSupplierRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.NumeroIdentificacion)||string.IsNullOrWhiteSpace(input.RazonSocial)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["proveedor"]=["Identificación y razón social son obligatorias."] });
    try{return Results.Ok(await masters.SaveSupplierAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct,terceroId));}
    catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
    catch(SqlException error) when(error.Number is 2601 or 2627){return Results.Conflict(new { error="Ya existe otro tercero con la misma identificación." });}
}).RequireErpPermission("MAESTROS.PROVEEDOR.ADMINISTRAR");

app.MapDelete("/api/v1/companies/{empresaId:long}/master-data/suppliers/{terceroId:long}",async(long empresaId,long terceroId,HttpContext context,MasterDataRepository masters,CancellationToken ct)=>
{
    try{await masters.DeleteSupplierAsync(empresaId,terceroId,Convert.ToInt64(context.Items["UsuarioId"]),ct);return Results.NoContent();}
    catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
    catch(SqlException error) when(error.Number==547){return Results.Conflict(new { error="No se puede eliminar el proveedor porque está relacionado con información del ERP." });}
}).RequireErpPermission("MAESTROS.PROVEEDOR.ADMINISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/master-data/units", async (long empresaId,SaveUnitRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Nombre)||string.IsNullOrWhiteSpace(input.Simbolo)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["unidad"]=["Código, nombre y símbolo son obligatorios."] });
    return Results.Ok(await masters.SaveUnitAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("MAESTROS.INVENTARIO.ADMINISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/master-data/articles", async (long empresaId,SaveArticleRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Descripcion)||input.UnidadBaseId<=0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["articulo"]=["Código, descripción y unidad base son obligatorios."] });
    try{return Results.Ok(await masters.SaveArticleAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));}
    catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
    catch(SqlException error) when(error.Number is 52470 or 52471){return Results.BadRequest(new{error=error.Message});}
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");

app.MapPut("/api/v1/companies/{empresaId:long}/master-data/articles/{articuloId:long}",async(long empresaId,long articuloId,SaveArticleRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Descripcion)||input.UnidadBaseId<=0||input.Tipo is not ("INVENTARIO" or "SERVICIO" or "ACTIVO_FIJO" or "CONCEPTO")) return Results.ValidationProblem(new Dictionary<string,string[]> { ["articulo"]=["Código, descripción, tipo válido y unidad base son obligatorios."] });
    try{return Results.Ok(await masters.UpdateArticleAsync(empresaId,articuloId,input,Convert.ToInt64(context.Items["UsuarioId"]),ct));}
    catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
    catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
    catch(SqlException error) when(error.Number is 2601 or 2627){return Results.Conflict(new { error="Ya existe otro artículo con el mismo código." });}
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");

app.MapDelete("/api/v1/companies/{empresaId:long}/master-data/articles/{articuloId:long}",async(long empresaId,long articuloId,HttpContext context,MasterDataRepository masters,CancellationToken ct)=>
{
    try{await masters.DeleteArticleAsync(empresaId,articuloId,Convert.ToInt64(context.Items["UsuarioId"]),ct);return Results.NoContent();}
    catch(InvalidOperationException error){return Results.Conflict(new { error=error.Message });}
    catch(SqlException error) when(error.Number==547){return Results.Conflict(new { error="No se puede eliminar el artículo porque está relacionado con información del ERP." });}
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/master-data/articles/{articuloId:long}/units", async (long empresaId,long articuloId,SaveArticleUnitRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct) =>
{
    if(input.UnidadMedidaId<=0||input.FactorAUnidadBase<=0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["conversion"]=["Unidad y factor mayor que cero son obligatorios."] });
    return Results.Ok(await masters.SaveArticleUnitAsync(empresaId,articuloId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/master-data/warehouses", () =>
    Results.Conflict(new{error="Las bodegas se administran en la base de inventario. Selecciona una bodega del catálogo para vincularla a Nexo."}))
    .RequireErpPermission("MAESTROS.INVENTARIO.ADMINISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/master-data/item-mappings", async (long empresaId,SaveItemMappingRequest input,HttpContext context,MasterDataRepository masters,CancellationToken ct) =>
{
    if(input.TerceroId<=0||input.ArticuloId<=0||string.IsNullOrWhiteSpace(input.CodigoExterno)||input.FactorAUnidadBase<=0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["homologacion"]=["Proveedor, código externo, artículo y factor válido son obligatorios."] });
    return Results.Ok(await masters.SaveMappingAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("COMPRAS.HOMOLOGACION.ADMINISTRAR");

app.MapGet("/api/v1/companies/{empresaId:long}/inventory/balances", async (long empresaId,long? bodegaId,long? articuloId,InventoryRepository inventory,CancellationToken cancellationToken) =>
    Results.Ok(await inventory.GetBalancesAsync(empresaId,bodegaId,articuloId,cancellationToken)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/stock", async (long empresaId,long? bodegaId,string? q,InventoryRepository inventory,CancellationToken ct) => Results.Ok(await inventory.GetDetailedBalancesAsync(empresaId,bodegaId,q,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/article-catalog", async (long empresaId,string? q,int? pagina,ZeusInventoryCatalog catalog,CancellationToken ct) =>
{
    try { return Results.Ok(await catalog.ListAsync(empresaId,q,pagina??1,ct)); }
    catch(ArgumentException error) { return Results.BadRequest(new{error=error.Message}); }
    catch(SqlException) { return Results.Json(new{error="No se pudo leer el catálogo de la base de inventario. Revisa la conexión y los permisos de lectura de Articulo."},statusCode:502); }
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR","MAESTROS.INVENTARIO.ADMINISTRAR");
app.MapPost("/api/v1/companies/{empresaId:long}/inventory/article-catalog/import", async (long empresaId, HttpContext context,
    ZeusInventoryArticleImport importer, CancellationToken ct) =>
{
    try { return Results.Ok(await importer.ImportAsync(empresaId, Convert.ToInt64(context.Items["UsuarioId"]), ct)); }
    catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
    catch (SqlException error) when(error.Number is >= 52180 and <= 52189)
    { return Results.Conflict(new { error = error.Message }); }
    catch (SqlException error)
    { return Results.Json(new { error = $"No se completó la importación del catálogo (SQL {error.Number}). Revisa la conexión de inventario." }, statusCode: 502); }
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");
app.MapPost("/api/v1/companies/{empresaId:long}/inventory/article-catalog/opening-balance", async (long empresaId,
    ZeusInventoryOpeningRequest input, HttpContext context, AuthRepository auth, ZeusInventoryOpeningJobs jobs, CancellationToken ct) =>
{
    var user = Convert.ToInt64(context.Items["UsuarioId"]);
    if (!await auth.HasPermissionAsync(user, empresaId, "INVENTARIO.CONTEO.APLICAR", ct))
        return Results.Json(new { error = "Tu usuario necesita permiso para aplicar ajustes de inventario." }, statusCode: 403);
    try
    {
        var status = await jobs.EnqueueAsync(empresaId, user, input.FechaContable, ct);
        return status.Estado is "PENDIENTE" or "PROCESANDO"
            ? Results.Accepted($"/api/v1/companies/{empresaId}/inventory/article-catalog/opening-balance", status)
            : Results.Ok(status);
    }
    catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
    catch (SqlException error) when(error.Number is >= 52190 and <= 52194)
    { return Results.Conflict(new { error = error.Message }); }
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/article-catalog/opening-balance", async (long empresaId,
    HttpContext context, AuthRepository auth, ZeusInventoryOpeningJobs jobs, CancellationToken ct) =>
{
    if (!await auth.HasPermissionAsync(Convert.ToInt64(context.Items["UsuarioId"]), empresaId, "INVENTARIO.CONTEO.APLICAR", ct))
        return Results.Json(new { error = "Tu usuario necesita permiso para consultar el estado de la apertura." }, statusCode: 403);
    var status = await jobs.GetAsync(empresaId, ct);
    return status is null ? Results.NoContent() : Results.Ok(status);
}).RequireErpPermission("MAESTROS.ARTICULO.ADMINISTRAR");
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/kardex", async (long empresaId,DateOnly? desde,DateOnly? hasta,long? bodegaId,long? articuloId,long? unidadSerializadaId,string? q,InventoryRepository inventory,CancellationToken ct) =>
{
    if (unidadSerializadaId is <=0) return Results.BadRequest(new { error="Selecciona una unidad serializada válida." });
    return Results.Ok(await inventory.GetKardexAsync(empresaId,desde,hasta,bodegaId,articuloId,q,ct,unidadSerializadaId));
});
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/expiry-alerts", async (long empresaId,int? dias,long? bodegaId,InventoryRepository inventory,CancellationToken ct) => Results.Ok(await inventory.GetExpiryAlertsAsync(empresaId,dias??90,bodegaId,ct)));

app.MapGet("/api/v1/companies/{empresaId:long}/permissions", async (long empresaId,HttpContext context,AuthRepository auth,CancellationToken cancellationToken) =>
    Results.Ok(await auth.GetPermissionsAsync(Convert.ToInt64(context.Items["UsuarioId"]),empresaId,cancellationToken)));

app.MapGet("/api/v1/companies/{empresaId:long}/inventory/history", async (long empresaId,DateOnly fecha,long? bodegaId,long? articuloId,InventoryRepository inventory,CancellationToken cancellationToken) =>
    Results.Ok(await inventory.GetInventoryAtAsync(empresaId,fecha,bodegaId,articuloId,cancellationToken)));

app.MapGet("/api/v1/companies/{empresaId:long}/inventory/serialized-units", async (long empresaId,long? bodegaId,long? articuloId,string? estado,string? q,InventoryRepository inventory,CancellationToken cancellationToken) => Results.Ok(await inventory.GetSerializedUnitsAsync(empresaId,bodegaId,articuloId,estado,q,cancellationToken)));

app.MapGet("/api/v1/companies/{empresaId:long}/costs/concepts",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetCostConceptsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/costs/landed/sources",async(long empresaId,string? q,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetLandedCostSourcesAsync(empresaId,q,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/costs/landed",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetLandedCostsAsync(empresaId,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/costs/landed",async(long empresaId,CreateLandedCostRequest input,HttpContext context,AdvancedControlsRepository controls,CancellationToken ct)=>
{
    if(input.ConceptoCostoId<=0||input.TerceroId<=0||string.IsNullOrWhiteSpace(input.NumeroSoporte)||input.ValorDistribuible<=0||input.Lineas.Count==0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["costo"]=["Concepto, proveedor, soporte, valor y líneas objetivo son obligatorios."] });
    var result=await controls.CreateLandedCostAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct);return result.YaExistia?Results.Ok(result):Results.Created($"/api/v1/companies/{empresaId}/landed-cost-distributions/{result.DistribucionCostoId}",result);
}).RequireErpPermission("COSTOS.DISTRIBUCION.APROBAR");
app.MapGet("/api/v1/companies/{empresaId:long}/costs/books",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetCostBooksAsync(empresaId,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/costs/books",async(long empresaId,CreateCostBookRequest input,AdvancedControlsRepository controls,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Nombre)||input.Categoria is not ("OPERATIVO" or "CONTABLE" or "FISCAL" or "GERENCIAL" or "COMERCIAL")||input.FormulaValoracion is not ("PROMEDIO_MOVIL" or "PROMEDIO_PERIODICO" or "PEPS" or "IDENTIFICACION_ESPECIFICA")) return Results.ValidationProblem(new Dictionary<string,string[]> { ["libro"]=["Código, nombre, categoría y fórmula válidos son obligatorios."] });
    return Results.Ok(await controls.CreateCostBookAsync(empresaId,input,ct));
}).RequireErpPermission("COSTOS.DISTRIBUCION.APROBAR");
app.MapGet("/api/v1/companies/{empresaId:long}/costs/groups",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetInventoryGroupsAsync(empresaId,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/costs/groups",async(long empresaId,CreateInventoryGroupRequest input,AdvancedControlsRepository controls,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Codigo)||string.IsNullOrWhiteSpace(input.Nombre)||string.IsNullOrWhiteSpace(input.NaturalezaUso)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["grupo"]=["Código, nombre y naturaleza de uso son obligatorios."] });
    return Results.Ok(await controls.CreateInventoryGroupAsync(empresaId,input,ct));
}).RequireErpPermission("COSTOS.DISTRIBUCION.APROBAR");
app.MapGet("/api/v1/companies/{empresaId:long}/costs/policies",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetCostPoliciesAsync(empresaId,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/costs/policies",async(long empresaId,SaveCostPolicyRequest input,HttpContext context,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.SaveCostPolicyAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("COSTOS.DISTRIBUCION.APROBAR");
app.MapGet("/api/v1/companies/{empresaId:long}/costs/book-balances",async(long empresaId,long? libroId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetCostBookBalancesAsync(empresaId,libroId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/net-values",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetNetValuesAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/impairments",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetImpairmentsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/negative-exceptions",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetNegativeExceptionsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/negative-exceptions/{id:long}/regularization-sources",async(long empresaId,long id,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetNegativeSourcesAsync(empresaId,id,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/physical-counts",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetPhysicalCountsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/physical-counts/{id:long}/lines",async(long empresaId,long id,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetPhysicalCountLinesAsync(empresaId,id,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/physical-counts",async(long empresaId,CreatePhysicalCountRequest input,HttpContext context,AdvancedControlsRepository controls,CancellationToken ct)=>
{
    if(string.IsNullOrWhiteSpace(input.Numero)||input.BodegaId<=0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["conteo"]=["Número y bodega son obligatorios."] });
    var result=await controls.CreatePhysicalCountAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct);return result.YaExistia==true?Results.Ok(result):Results.Created($"/api/v1/companies/{empresaId}/physical-counts/{result.ConteoFisicoId}",result);
}).RequireErpPermission("INVENTARIO.CONTEO.INICIAR");
app.MapPost("/api/v1/companies/{empresaId:long}/physical-counts/{id:long}/start",async(long empresaId,long id,PostDocumentRequest input,HttpContext context,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.StartPhysicalCountAsync(empresaId,id,Convert.ToInt64(context.Items["UsuarioId"]),ct))).RequireErpPermission("INVENTARIO.CONTEO.INICIAR");
app.MapPost("/api/v1/companies/{empresaId:long}/physical-count-lines/{lineId:long}/captures",async(long empresaId,long lineId,CaptureCountRequest input,HttpContext context,AdvancedControlsRepository controls,CancellationToken ct)=>
{
    if(input.NumeroConteo<=0||input.CantidadContada<0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["captura"]=["Número de conteo y cantidad no negativa son obligatorios."] });await controls.CaptureCountAsync(empresaId,lineId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct);return Results.NoContent();
}).RequireErpPermission("INVENTARIO.CONTEO.CAPTURAR");
app.MapPost("/api/v1/companies/{empresaId:long}/physical-counts/{id:long}/review",async(long empresaId,long id,PostDocumentRequest input,HttpContext context,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.ReviewPhysicalCountAsync(empresaId,id,Convert.ToInt64(context.Items["UsuarioId"]),ct))).RequireErpPermission("INVENTARIO.CONTEO.CAPTURAR");
app.MapPost("/api/v1/companies/{empresaId:long}/physical-counts/{id:long}/approve",async(long empresaId,long id,ApprovePhysicalCountRequest input,HttpContext context,AdvancedControlsRepository controls,CancellationToken ct)=>
{
    if(input.Lineas.Count==0||input.Lineas.Any(x=>x.CantidadAprobada<0)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["aprobacion"]=["Debe aprobar una cantidad no negativa por cada línea."] });return Results.Ok(await controls.ApprovePhysicalCountAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("INVENTARIO.CONTEO.APROBAR");
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/control-periods",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetPeriodsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/reconciliations",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetReconciliationsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/reversible-movements",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetReversibleMovementsAsync(empresaId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/inventory/audit",async(long empresaId,AdvancedControlsRepository controls,CancellationToken ct)=>Results.Ok(await controls.GetAuditAsync(empresaId,ct)));

app.MapPost("/api/v1/companies/{empresaId:long}/inventory/entries", async (long empresaId, PostInventoryEntryRequest input, HttpContext context, InventoryRepository inventory, CancellationToken cancellationToken) =>
{
    if (input.Cantidad <= 0 || input.CostoUnitario < 0)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["linea"] = ["La cantidad debe ser positiva y el costo no puede ser negativo."] });
    try
    {
        return Results.Ok(await inventory.PostEntryAsync(empresaId, input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) }, cancellationToken));
    }
    catch (SqlException error) when (error.Number is >= 51100 and <= 51299)
    {
        return Results.Conflict(new { error = error.Message, code = error.Number });
    }
}).RequireErpPermission("COMPRAS.RECEPCION.CONTABILIZAR");

app.MapPost("/api/v1/companies/{empresaId:long}/supplier-documents", async (long empresaId, CreateSupplierDocumentRequest input, HttpContext context, PurchasingRepository purchasing, CancellationToken cancellationToken) =>
{
    if (input.Lineas.Count == 0)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["lineas"] = ["El documento debe contener al menos una línea."] });
    var condicionPago=(input.CondicionPago??string.Empty).Trim().ToUpperInvariant();
    if(condicionPago is not ("CONTADO" or "CREDITO"))
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["condicionPago"]=["Selecciona CONTADO o CREDITO."] });
    if((condicionPago=="CONTADO"&&input.DiasCredito!=0)||(condicionPago=="CREDITO"&&(input.DiasCredito<1||input.DiasCredito>3650)))
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["diasCredito"]=["Contado usa 0 días; crédito requiere entre 1 y 3650 días."] });
    if(condicionPago=="CREDITO"&&(input.FechaVencimiento is null||input.FechaVencimiento.Value!=input.FechaDocumento.AddDays(input.DiasCredito)))
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["fechaVencimiento"]=["La fecha de vencimiento debe corresponder a la fecha del documento más los días de crédito."] });
    var hasInventoryLines=input.Lineas.Any(line=>string.Equals(line.Clasificacion,"INVENTARIO",StringComparison.OrdinalIgnoreCase)||string.Equals(line.Clasificacion,"inventory",StringComparison.OrdinalIgnoreCase));
    var hasServiceLines=input.Lineas.Any(line=>string.Equals(line.Clasificacion,"SERVICIO_GASTO",StringComparison.OrdinalIgnoreCase)||string.Equals(line.Clasificacion,"service",StringComparison.OrdinalIgnoreCase));
    var shouldPrepare=input.PrepararProcesos||input.BodegaId is not null||input.PeriodoInventarioId is not null||!string.IsNullOrWhiteSpace(input.NumeroRecepcion)||!string.IsNullOrWhiteSpace(input.NumeroCausacion);
    if(shouldPrepare)
    {
        if(input.FechaContable is null)
            return Results.ValidationProblem(new Dictionary<string,string[]> { ["fechaContable"]=["La fecha contable es obligatoria para preparar la recepción."] });
        if(hasInventoryLines&&(input.BodegaId is null||string.IsNullOrWhiteSpace(input.NumeroRecepcion)))
            return Results.ValidationProblem(new Dictionary<string,string[]> { ["bodegaId"]=["Bodega y número de recepción son obligatorios para preparar mercancía."] });
        if(hasServiceLines&&string.IsNullOrWhiteSpace(input.NumeroCausacion))
            return Results.ValidationProblem(new Dictionary<string,string[]> { ["numeroCausacion"]=["El número de causación es obligatorio para preparar servicios."] });
    }
    try
    {
        var userId=Convert.ToInt64(context.Items["UsuarioId"]);
        if(shouldPrepare && hasInventoryLines) await purchasing.ValidateReceiptDateAsync(empresaId,input.FechaContable!.Value,cancellationToken);
        var result = await purchasing.CreateDocumentAsync(empresaId, input with { CondicionPago=condicionPago, UsuarioId=userId }, cancellationToken);
        if(shouldPrepare)
        {
            var prepareRequest=new PrepareSupplierDocumentRequest(
                hasInventoryLines?input.BodegaId:null,
                hasInventoryLines?input.PeriodoInventarioId:null,
                input.FechaContable!.Value,
                hasInventoryLines?input.NumeroRecepcion:null,
                hasServiceLines?input.NumeroCausacion:null,
                userId);
            if(result.YaExistia)
            {
                var workflow=await purchasing.GetWorkflowAsync(empresaId,result.DocumentoProveedorId,cancellationToken);
                if(workflow is null)
                    return Results.Conflict(new { error="El documento ya existe, pero no fue posible leer su estado para prepararlo.", code=51321, documentoProveedorId=result.DocumentoProveedorId });
                if(hasInventoryLines&&workflow.RecepcionMercanciaId is not null&&string.Equals(workflow.RecepcionEstado,"CONTABILIZADA",StringComparison.OrdinalIgnoreCase))
                    return Results.Conflict(new { error=$"El documento {workflow.TipoDocumento} {workflow.NumeroDocumento} ya tiene una recepción contabilizada y no puede volver a quedar pendiente para bodega. Usa un número de documento diferente si corresponde a otra entrada.", code=51321, documentoProveedorId=workflow.DocumentoProveedorId, estado=workflow.Estado, recepcionEstado=workflow.RecepcionEstado });
                if(hasServiceLines&&workflow.CausacionServicioId is not null&&string.Equals(workflow.CausacionEstado,"CONTABILIZADA",StringComparison.OrdinalIgnoreCase))
                    return Results.Conflict(new { error=$"El documento {workflow.TipoDocumento} {workflow.NumeroDocumento} ya tiene una causación contabilizada y no puede volver a prepararse.", code=51321, documentoProveedorId=workflow.DocumentoProveedorId, estado=workflow.Estado, causacionEstado=workflow.CausacionEstado });
                if(workflow.Estado is not ("BORRADOR" or "VALIDADO"))
                    return Results.Conflict(new { error=$"El documento {workflow.TipoDocumento} {workflow.NumeroDocumento} ya existe en estado {workflow.Estado} y no puede prepararse como recepción pendiente. Consulta Entradas guardadas o registra un número de documento diferente.", code=51321, documentoProveedorId=workflow.DocumentoProveedorId, estado=workflow.Estado });
                var requiredProcessesAlreadyExist=(!hasInventoryLines||workflow.RecepcionMercanciaId is not null)&&(!hasServiceLines||workflow.CausacionServicioId is not null);
                if(requiredProcessesAlreadyExist)
                {
                    result=result with { RecepcionMercanciaId=workflow.RecepcionMercanciaId, CausacionServicioId=workflow.CausacionServicioId };
                }
                else
                {
                    var prepared=await purchasing.PrepareAsync(empresaId,result.DocumentoProveedorId,prepareRequest,cancellationToken);
                    result=result with { RecepcionMercanciaId=prepared.RecepcionMercanciaId, CausacionServicioId=prepared.CausacionServicioId };
                }
            }
            else
            {
                var prepared=await purchasing.PrepareAsync(empresaId,result.DocumentoProveedorId,prepareRequest,cancellationToken);
                result=result with { RecepcionMercanciaId=prepared.RecepcionMercanciaId, CausacionServicioId=prepared.CausacionServicioId };
            }
        }
        return result.YaExistia ? Results.Ok(result) : Results.Created($"/api/v1/companies/{empresaId}/supplier-documents/{result.DocumentoProveedorId}", result);
    }
    catch (ArgumentException error)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["clasificacion"] = [error.Message] });
    }
    catch (SqlException error) when (error.Number is >= 51300 and <= 51339)
    {
        return Results.Conflict(new { error = error.Message, code = error.Number });
    }
}).RequireErpPermission("COMPRAS.DOCUMENTO.CREAR");

app.MapGet("/api/v1/companies/{empresaId:long}/supplier-documents",async(long empresaId,string? q,string? estado,PurchasingRepository purchasing,CancellationToken cancellationToken)=>
    Results.Ok(await purchasing.GetDocumentsAsync(empresaId,q,estado,cancellationToken)));

app.MapGet("/api/v1/companies/{empresaId:long}/accounts-payable",async(long empresaId,long? terceroId,string? q,string? estado,DateOnly? desde,DateOnly? hasta,PurchasingRepository purchasing,CancellationToken cancellationToken)=>
{
    try { return Results.Ok(await purchasing.GetSupplierAccountsPayableAsync(empresaId,terceroId,q,estado,desde,hasta,cancellationToken)); }
    catch(ArgumentException error) { return Results.ValidationProblem(new Dictionary<string,string[]> { ["filtros"]=[error.Message] }); }
}).RequireErpPermission("COMPRAS.DOCUMENTO.CREAR");

app.MapGet("/api/v1/companies/{empresaId:long}/suppliers/{terceroId:long}/statement",async(long empresaId,long terceroId,long? documentoId,PurchasingRepository purchasing,CancellationToken ct)=>
{
    var result=await purchasing.GetSupplierStatementAsync(empresaId,terceroId,documentoId,ct);
    return result is null?Results.NotFound():Results.Ok(result);
}).RequireErpPermission("COMPRAS.DOCUMENTO.CREAR");

app.MapGet("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}", async (long empresaId,long documentoId,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    var result=await purchasing.GetWorkflowAsync(empresaId,documentoId,cancellationToken);
    return result is null?Results.NotFound():Results.Ok(result);
});

app.MapGet("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}/detail",async(long empresaId,long documentoId,PurchasingRepository purchasing,CancellationToken cancellationToken)=>
{
    var result=await purchasing.GetDocumentDetailAsync(empresaId,documentoId,cancellationToken);
    return result is null?Results.NotFound():Results.Ok(result);
});

app.MapPost("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}/reject",async(long empresaId,long documentoId,HttpContext context,PurchasingRepository purchasing,CancellationToken cancellationToken)=>
{
    try{return Results.Ok(await purchasing.RejectDocumentAsync(empresaId,documentoId,Convert.ToInt64(context.Items["UsuarioId"]),cancellationToken));}
    catch(SqlException error) when(error.Number is >=51340 and <=51349){return Results.Conflict(new{error=error.Message,code=error.Number});}
}).RequireErpPermission("COMPRAS.DOCUMENTO.CREAR");

app.MapGet("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}/reversal",async(long empresaId,long documentoId,PurchaseEntryReversalRepository reversals,CancellationToken ct)=>
{
    try { var result=await reversals.StatusAsync(empresaId,documentoId,ct);return result is null?Results.NotFound():Results.Ok(result); }
    catch(ArgumentException error) { return Results.Conflict(new{error=error.Message}); }
}).RequireErpPermission("INVENTARIO.AJUSTE.REVERSAR");

app.MapPost("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}/reversal/retry",async(long empresaId,long documentoId,HttpContext context,PurchaseEntryReversalRepository reversals,CancellationToken ct)=>
{
    try { return Results.Ok(await reversals.RetryAsync(empresaId,documentoId,Convert.ToInt64(context.Items["UsuarioId"]),ct)); }
    catch(ArgumentException error) { return Results.Conflict(new{error=error.Message}); }
    catch(InvalidOperationException error) { return Results.Conflict(new{error=error.Message}); }
    catch(SqlException error) when(error.Number is >=50000 and <60000) { return Results.Conflict(new{error=error.Message,code=error.Number}); }
}).RequireErpPermission("INVENTARIO.AJUSTE.REVERSAR");

app.MapPost("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}/reversal/reconcile",async(long empresaId,long documentoId,PurchaseEntryReversalRepository reversals,CancellationToken ct)=>
{
    try { return Results.Ok(await reversals.ReconcileAsync(empresaId,documentoId,ct)); }
    catch(ArgumentException error) { return Results.Conflict(new{error=error.Message}); }
    catch(InvalidOperationException error) { return Results.Conflict(new{error=error.Message}); }
}).RequireErpPermission("INVENTARIO.AJUSTE.REVERSAR");

app.MapPost("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}/reverse",async(long empresaId,long documentoId,PurchaseEntryReversalInput input,HttpContext context,PurchaseEntryReversalRepository reversals,CancellationToken ct)=>
{
    if(input.PeriodoInventarioId<=0||string.IsNullOrWhiteSpace(input.Motivo)||input.Motivo.Trim().Length is <10 or >500)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["reversion"]=["Escoge una fecha con período abierto y escribe un motivo de entre 10 y 500 caracteres."] });
    try { return Results.Ok(await reversals.RequestAsync(empresaId,documentoId,input,Convert.ToInt64(context.Items["UsuarioId"]),ct)); }
    catch(ArgumentException error) { return Results.Conflict(new{error=error.Message}); }
    catch(InvalidOperationException error) { return Results.Conflict(new{error=error.Message}); }
    catch(SqlException error) when(error.Number is 1205 or 1222) { return Results.Conflict(new{error="Otra operación está trabajando sobre esta compra. Consulta el documento antes de volver a solicitar la reversión."}); }
    catch(SqlException error) when(error.Number is >=50000 and <60000) { return Results.Conflict(new{error=error.Message,code=error.Number}); }
}).RequireErpPermission("INVENTARIO.AJUSTE.REVERSAR");

app.MapPost("/api/v1/companies/{empresaId:long}/supplier-documents/{documentoId:long}/prepare", async (long empresaId, long documentoId, PrepareSupplierDocumentRequest input, HttpContext context, PurchasingRepository purchasing, CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await purchasing.PrepareAsync(empresaId, documentoId, input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) }, cancellationToken));
    }
    catch (SqlException error) when (error.Number is >= 51320 and <= 51339)
    {
        return Results.Conflict(new { error = error.Message, code = error.Number });
    }
}).RequireErpPermission("COMPRAS.DOCUMENTO.CREAR");

app.MapPost("/api/v1/companies/{empresaId:long}/receipts/{recepcionId:long}/post", async (long empresaId, long recepcionId, PostReceiptRequest input, HttpContext context, PurchasingRepository purchasing, CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await purchasing.PostReceiptAsync(empresaId, recepcionId, input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) }, cancellationToken));
    }
    catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
    catch (SqlException error) when (error.Number is >= 51500 and <= 51599)
    {
        return Results.Conflict(new { error = error.Message, code = error.Number });
    }
}).RequireErpPermission("COMPRAS.RECEPCION.CONTABILIZAR");

app.MapGet("/api/v1/companies/{empresaId:long}/inventory/aging",async(long empresaId,long? bodegaId,string? q,long? recepcionId,InventoryRepository inventory,CancellationToken ct)=>Results.Ok(await inventory.GetAgingAsync(empresaId,bodegaId,q,recepcionId,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/receipts/{recepcionId:long}/distribution",async(long empresaId,long recepcionId,PurchasingRepository purchasing,CancellationToken ct)=>Results.Ok(await purchasing.GetReceiptDistributionAsync(empresaId,recepcionId,ct))).RequireErpPermission("COMPRAS.RECEPCION.CONTABILIZAR");
app.MapPost("/api/v1/companies/{empresaId:long}/receipts/{recepcionId:long}/transfer",async(long empresaId,long recepcionId,TransferInvoiceRequest input,HttpContext context,PurchasingRepository purchasing,CancellationToken ct)=>
{
    if(input.OperacionGuid==Guid.Empty)return Results.BadRequest(new {error="Falta el identificador de operación."});
    try{return Results.Ok(await purchasing.TransferInvoiceAsync(empresaId,recepcionId,input,Convert.ToInt64(context.Items["UsuarioId"]),ct));}
    catch(SqlException error) when(error.Number>=51000&&error.Number<52000){return Results.Conflict(new {error=error.Message});}
}).RequireErpPermission("INVENTARIO.TRASLADO.DESPACHAR").RequireErpPermission("INVENTARIO.TRASLADO.RECIBIR");

app.MapGet("/api/v1/companies/{empresaId:long}/receipts/{recepcionId:long}/movements", async (long empresaId,long recepcionId,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
    Results.Ok(await purchasing.GetReceiptMovementsAsync(empresaId,recepcionId,cancellationToken)));

app.MapGet("/api/v1/companies/{empresaId:long}/warehouse-receipts", async (long empresaId,long? bodegaId,string? q,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
    Results.Ok(await purchasing.GetWarehouseReceiptsAsync(empresaId,bodegaId,q,cancellationToken))).RequireErpPermission("COMPRAS.RECEPCION.REVISAR");

app.MapGet("/api/v1/companies/{empresaId:long}/warehouse-receipts/{recepcionId:long}", async (long empresaId,long recepcionId,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    var result=await purchasing.GetWarehouseReceiptDetailAsync(empresaId,recepcionId,cancellationToken);
    return result is null?Results.NotFound():Results.Ok(result);
}).RequireErpPermission("COMPRAS.RECEPCION.REVISAR");

app.MapGet("/api/v1/companies/{empresaId:long}/warehouse-receipts-history", async (long empresaId,long? bodegaId,string? q,DateOnly? desde,DateOnly? hasta,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
    Results.Ok(await purchasing.GetWarehouseReceiptHistoryAsync(empresaId,bodegaId,q,desde,hasta,cancellationToken))).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");

app.MapGet("/api/v1/companies/{empresaId:long}/warehouse-receipts-history/{recepcionId:long}", async (long empresaId,long recepcionId,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    var result=await purchasing.GetWarehouseReceiptDetailAsync(empresaId,recepcionId,cancellationToken,true);
    return result is null?Results.NotFound():Results.Ok(result);
}).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");

app.MapGet("/api/v1/companies/{empresaId:long}/warehouse-receipt-issues", async (long empresaId,long? bodegaId,string? q,string? tipo,DateOnly? desde,DateOnly? hasta,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    try { return Results.Ok(await purchasing.GetPendingWarehouseReceiptIssuesAsync(empresaId,bodegaId,q,tipo,desde,hasta,cancellationToken)); }
    catch(ArgumentException error) { return Results.ValidationProblem(new Dictionary<string,string[]> { ["tipo"]=[error.Message] }); }
}).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/warehouse-receipt-issues/{revisionId:long}/resolve", async (long empresaId,long revisionId,ResolveWarehouseReceiptIssueRequest input,HttpContext context,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    if(string.IsNullOrWhiteSpace(input.Resultado)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["resultado"]=["Selecciona el resultado de la gestión."] });
    try { return Results.Ok(await purchasing.ResolveWarehouseReceiptIssueAsync(empresaId,revisionId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },cancellationToken)); }
    catch(ArgumentException error) { return Results.ValidationProblem(new Dictionary<string,string[]> { ["gestion"]=[error.Message] }); }
    catch(InvalidOperationException error) { return Results.Conflict(new { error=error.Message }); }
}).RequireErpPermission("SEGURIDAD.PERMISOS.ADMINISTRAR");

app.MapPut("/api/v1/companies/{empresaId:long}/warehouse-receipts/{recepcionId:long}/checks", async (long empresaId,long recepcionId,SaveWarehouseReceiptChecksRequest input,HttpContext context,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    if(input.Revisiones.Count==0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["revisiones"]=["Envía al menos una unidad revisada."] });
    try { return Results.Ok(await purchasing.SaveWarehouseReceiptChecksAsync(empresaId,recepcionId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },cancellationToken)); }
    catch(ArgumentException error) { return Results.ValidationProblem(new Dictionary<string,string[]> { ["revisiones"]=[error.Message] }); }
    catch(InvalidOperationException error) { return Results.Conflict(new { error=error.Message }); }
    catch(SqlException error) when(error.Number is >= 51580 and <= 51589) { return Results.Conflict(new { error=error.Message,code=error.Number }); }
}).RequireErpPermission("COMPRAS.RECEPCION.REVISAR");

app.MapPost("/api/v1/companies/{empresaId:long}/service-accruals/{causacionId:long}/post", async (long empresaId, long causacionId, PostServiceAccrualRequest input, HttpContext context, PurchasingRepository purchasing, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(input.CuentaPorPagarCodigo))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["cuentaPorPagarCodigo"] = ["La cuenta por pagar es obligatoria."] });
    try
    {
        return Results.Ok(await purchasing.PostServiceAccrualAsync(empresaId, causacionId, input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) }, cancellationToken));
    }
    catch (SqlException error) when (error.Number is >= 51600 and <= 51699)
    {
        return Results.Conflict(new { error = error.Message, code = error.Number });
    }
}).RequireErpPermission("COMPRAS.SERVICIO.CAUSAR");

app.MapPut("/api/v1/companies/{empresaId:long}/service-accruals/{causacionId:long}/accounts", async (long empresaId,long causacionId,AssignServiceAccountsRequest input,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    if(input.Lineas.Count==0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["lineas"]=["Debe asignar las cuentas de las líneas."] });
    try { return Results.Ok(await purchasing.AssignServiceAccountsAsync(empresaId,causacionId,input,cancellationToken)); }
    catch(SqlException error) when(error.Number is >= 51896 and <= 51901) { return Results.Conflict(new { error=error.Message,code=error.Number }); }
}).RequireErpPermission("COMPRAS.SERVICIO.CAUSAR");

app.MapGet("/api/v1/companies/{empresaId:long}/service-accruals/{causacionId:long}", async (long empresaId,long causacionId,PurchasingRepository purchasing,CancellationToken cancellationToken) =>
{
    var result=await purchasing.GetServiceAccrualAsync(empresaId,causacionId,cancellationToken);
    return result is null?Results.NotFound():Results.Ok(result);
});

app.MapPost("/api/v1/companies/{empresaId:long}/transfers/{id:long}/dispatch", async (long empresaId,long id,PostTransferRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.DispatchTransferAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("INVENTARIO.TRASLADO.DESPACHAR");
app.MapPost("/api/v1/companies/{empresaId:long}/transfers/{id:long}/receive", async (long empresaId,long id,PostTransferRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.ReceiveTransferAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("INVENTARIO.TRASLADO.RECIBIR");
app.MapPost("/api/v1/companies/{empresaId:long}/transfers/{id:long}/complete", async (long empresaId,long id,PostTransferRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    try { return Results.Ok(await operations.CompleteTransferAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct)); }
    catch(SqlException error) when(error.Number is >= 51000 and < 52000) { return Results.Conflict(new { error=error.Message }); }
}).RequireErpPermission("INVENTARIO.TRASLADO.DESPACHAR").RequireErpPermission("INVENTARIO.TRASLADO.RECIBIR");
app.MapGet("/api/v1/companies/{empresaId:long}/transfers", async (long empresaId,string? q,int? page,int? pageSize,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.ListTransfersAsync(empresaId,q,page??1,pageSize??20,ct)));
app.MapGet("/api/v1/companies/{empresaId:long}/transfers/{id:long}", async (long empresaId,long id,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    var document = await operations.GetTransferAsync(empresaId,id,ct);
    return document is null ? Results.NotFound(new { error="No se encontró el traslado en esta empresa." }) : Results.Ok(document);
});
app.MapPost("/api/v1/companies/{empresaId:long}/transfers/{id:long}/reverse", async (long empresaId,long id,ReverseTransferRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    if (input.PeriodoInventarioId<=0 || input.FechaContable==default || input.Motivo?.Trim().Length is not (>=10 and <=500))
        return Results.BadRequest(new { error="Escoge la fecha, el periodo de inventario y escribe un motivo de 10 a 500 caracteres." });
    try { return Results.Ok(await operations.ReverseTransferAsync(empresaId,id,input,Convert.ToInt64(context.Items["UsuarioId"]),ct)); }
    catch(SqlException error) when(error.Number is >= 51000 and < 52000) { return Results.Conflict(new { error=error.Message }); }
}).RequireErpPermission("INVENTARIO.AJUSTE.REVERSAR");
app.MapPost("/api/v1/companies/{empresaId:long}/supplier-returns/{id:long}/post", async (long empresaId,long id,PostDocumentRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.PostReturnAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("COMPRAS.DEVOLUCION.CONTABILIZAR");
app.MapPost("/api/v1/companies/{empresaId:long}/sales-returns/{id:long}/post", async (long empresaId,long id,PostDocumentRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.PostSalesReturnAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("VENTAS.DEVOLUCION.CONTABILIZAR");
app.MapPost("/api/v1/companies/{empresaId:long}/transfers", async (long empresaId,CreateTransferRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.Numero)||input.BodegaOrigenId<=0||input.BodegaDestinoId<=0||input.BodegaOrigenId==input.BodegaDestinoId||input.Lineas.Count==0||input.Lineas.Any(x=>x.ArticuloId<=0||x.Cantidad<=0)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["traslado"]=["Número, bodegas diferentes y líneas con cantidades positivas son obligatorios."] });
    try
    {
        var result=await operations.CreateTransferAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct);
        return result.YaExistia?Results.Ok(result):Results.Created($"/api/v1/companies/{empresaId}/transfers/{result.DocumentoId}",result);
    }
    catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
}).RequireErpPermission("INVENTARIO.TRASLADO.DESPACHAR");
app.MapGet("/api/v1/companies/{empresaId:long}/supplier-returns/sources", async (long empresaId,string? q,InventoryOperationsRepository operations,CancellationToken ct) => Results.Ok(await operations.GetSupplierReturnSourcesAsync(empresaId,q,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/supplier-returns", async (long empresaId,CreateSupplierReturnRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.Numero)||string.IsNullOrWhiteSpace(input.Motivo)||input.Lineas.Count==0||input.Lineas.Any(x=>x.CantidadBase<=0)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["devolucion"]=["Número, motivo y líneas con cantidades positivas son obligatorios."] });
    var result=await operations.CreateSupplierReturnAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct);return result.YaExistia?Results.Ok(result):Results.Created($"/api/v1/companies/{empresaId}/supplier-returns/{result.DocumentoId}",result);
}).RequireErpPermission("COMPRAS.DEVOLUCION.CONTABILIZAR");
app.MapGet("/api/v1/companies/{empresaId:long}/sales-returns/sources", async (long empresaId,string? q,InventoryOperationsRepository operations,CancellationToken ct) => Results.Ok(await operations.GetSalesReturnSourcesAsync(empresaId,q,ct)));
app.MapPost("/api/v1/companies/{empresaId:long}/sales-returns", async (long empresaId,CreateSalesReturnRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.Numero)||string.IsNullOrWhiteSpace(input.Motivo)||input.Lineas.Count==0||input.Lineas.Any(x=>x.CantidadBase<=0)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["devolucion"]=["Número, motivo y líneas con cantidades positivas son obligatorios."] });
    var result=await operations.CreateSalesReturnAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct);return result.YaExistia?Results.Ok(result):Results.Created($"/api/v1/companies/{empresaId}/sales-returns/{result.DocumentoId}",result);
}).RequireErpPermission("VENTAS.DEVOLUCION.CONTABILIZAR");
app.MapPost("/api/v1/companies/{empresaId:long}/physical-counts/{id:long}/apply", async (long empresaId,long id,ApplyInventoryDocumentRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.ApplyCountAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("INVENTARIO.CONTEO.APLICAR");
app.MapPost("/api/v1/companies/{empresaId:long}/landed-cost-distributions/{id:long}/apply", async (long empresaId,long id,ApplyInventoryDocumentRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.ApplyLandedCostAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("COSTOS.DISTRIBUCION.APLICAR");
app.MapPost("/api/v1/companies/{empresaId:long}/inventory-periods/open", async (long empresaId,OpenInventoryPeriodRequest input,HttpContext context,InventoryRepository inventory,CancellationToken ct) =>
{
    if(input.Mes==default) return Results.BadRequest(new { error="Selecciona el mes que deseas abrir." });
    try { return Results.Ok(await inventory.OpenPeriodAsync(empresaId,input.Mes,Convert.ToInt64(context.Items["UsuarioId"]),ct)); }
    catch(SqlException error) when(error.Number is >=51580 and <=51589) { return Results.Conflict(new {error=error.Message}); }
}).RequireErpPermission("INVENTARIO.PERIODO.CERRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/inventory-periods/{id:long}/close", async (long empresaId,long id,CloseInventoryPeriodRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.ClosePeriodAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("INVENTARIO.PERIODO.CERRAR");
app.MapPost("/api/v1/companies/{empresaId:long}/inventory-periods/{id:long}/reopen", async (long empresaId,long id,ReopenInventoryPeriodRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.ReopenPeriodAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("INVENTARIO.PERIODO.REABRIR");

app.MapPost("/api/v1/companies/{empresaId:long}/inventory/reconcile", async (long empresaId,ReconcileInventoryRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.ReconcileAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("INVENTARIO.PERIODO.CERRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/inventory/impairments", async (long empresaId,ImpairmentRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    if(input.Tipo is not ("DETERIORO" or "REVERSA") || input.ValorNetoRealizable<0 || string.IsNullOrWhiteSpace(input.Motivo) || input.Motivo.Trim().Length<10)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["deterioro"]=["Tipo, valor y motivo no son validos."] });
    return Results.Ok(await operations.RegisterImpairmentAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("COSTOS.DETERIORO.REGISTRAR");

app.MapPost("/api/v1/companies/{empresaId:long}/inventory/negative-exceptions", async (long empresaId,RegisterNegativeInventoryRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    if(input.CantidadSolicitada<=0 || string.IsNullOrWhiteSpace(input.Motivo) || input.Motivo.Trim().Length<10)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["salida"]=["La cantidad debe ser positiva y el motivo debe tener al menos 10 caracteres."] });
    return Results.Ok(await operations.RegisterNegativeAsync(empresaId,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("INVENTARIO.NEGATIVO.AUTORIZAR");

app.MapPost("/api/v1/companies/{empresaId:long}/inventory/negative-exceptions/{id:long}/regularize", async (long empresaId,long id,RegularizeNegativeInventoryRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
    Results.Ok(await operations.RegularizeNegativeAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct))).RequireErpPermission("INVENTARIO.NEGATIVO.AUTORIZAR");

app.MapPost("/api/v1/companies/{empresaId:long}/inventory/movements/{id:long}/reverse", async (long empresaId,long id,ReverseInventoryMovementRequest input,HttpContext context,InventoryOperationsRepository operations,CancellationToken ct) =>
{
    if(string.IsNullOrWhiteSpace(input.Motivo) || input.Motivo.Trim().Length<10) return Results.ValidationProblem(new Dictionary<string,string[]> { ["motivo"]=["El motivo debe tener al menos 10 caracteres."] });
    return Results.Ok(await operations.ReverseMovementAsync(empresaId,id,input with { UsuarioId=Convert.ToInt64(context.Items["UsuarioId"]) },ct));
}).RequireErpPermission("INVENTARIO.AJUSTE.REVERSAR");

app.MapZeus();
app.MapPostedDisbursements();
app.MapSales();
app.MapBranches();
app.MapCompanyMaster();
app.MapAccountingReports();
app.MapCashReport();
app.MapPortfolioCollectionReport();
app.MapBankReport();
app.MapConsolidatedInventory();
app.MapCommercialStatistics();
app.MapSalesProfitability();
app.MapWeeklyManagementReport();
app.Run();

static async Task<bool> IsAuthorizedCrmIntegrationAsync(HttpContext context, CancellationToken ct)
{
    var remote = context.Connection.RemoteIpAddress;
    if (remote is null || !System.Net.IPAddress.IsLoopback(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote))
        return false;
    var token = context.Request.Headers["X-Crm-Integration-Token"].ToString();
    if (string.IsNullOrWhiteSpace(token) || token.Length > 1024) return false;
    var body = "";
    if (context.Request.Method == "POST")
    {
        if (context.Request.ContentLength > 1024 * 1024 || !context.Request.Body.CanSeek) return false;
        context.Request.Body.Position = 0;
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
        body = await reader.ReadToEndAsync(ct);
        context.Request.Body.Position = 0;
    }
    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
    var client = context.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient("CrmIntegrationVerification");
    using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1/crmapi/api/erp-integration/verify");
    request.Headers.Host = "stecno.dyndns.org";
    request.Content = JsonContent.Create(new { token, method = context.Request.Method,
        path = context.Request.Path.Value, bodyHash = hash });
    try
    {
        using var response = await client.SendAsync(request, ct);
        return response.IsSuccessStatusCode;
    }
    catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { return false; }
}

static void LoadDotEnv()
{
    var candidates=new[]
    {
        Path.Combine(Directory.GetCurrentDirectory(),".env"),
        Path.Combine(AppContext.BaseDirectory,".env")
    };
    var path=candidates.Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault(File.Exists);
    if(path is null) return;
    foreach(var rawLine in File.ReadLines(path))
    {
        var line=rawLine.Trim();
        if(line.Length==0||line.StartsWith('#')) continue;
        var separator=line.IndexOf('=');
        if(separator<=0) continue;
        var key=line[..separator].Trim();
        var value=line[(separator+1)..].Trim();
        if(value.Length>=2&&((value[0]=='"'&&value[^1]=='"')||(value[0]=='\''&&value[^1]=='\''))) value=value[1..^1];
        if(Environment.GetEnvironmentVariable(key) is null) Environment.SetEnvironmentVariable(key,value);
    }
}
