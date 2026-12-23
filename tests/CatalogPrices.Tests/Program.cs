using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using NexoERP.Api.CrmIntegration;
using NexoERP.Api.Data;
using NexoERP.Api.MasterData;

const string prefix = "NexoErpCatalogQa_";
if (args.Length != 1 || !args[0].StartsWith(prefix, StringComparison.Ordinal)
    || args[0].Length != prefix.Length + 12 || !args[0][prefix.Length..].All(Uri.IsHexDigit))
    throw new ArgumentException($"Indica solamente el nombre de una base LocalDB aislada {prefix}<12 dígitos hexadecimales>.");

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
var ct = timeout.Token;
var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["ConnectionStrings:NexoErp"] = new SqlConnectionStringBuilder
    {
        DataSource = @"(localdb)\MSSQLLocalDB", InitialCatalog = args[0], IntegratedSecurity = true,
        TrustServerCertificate = true, ConnectTimeout = 8
    }.ConnectionString
}).Build();
var connections = new TenantConnectionFactory(config);
var catalog = new CrmCatalogRepository(connections);
var prices = new ArticlePriceListRepository(connections);
await using var connection = await connections.OpenAsync(null, true, ct);
await using var command = connection.CreateCommand();
command.CommandText = """
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM core.Empresa WHERE Codigo IN(N'QA_CATALOG_1',N'QA_CATALOG_2',N'QA_CATALOG_3'))
        THROW 52999,'Crea una nueva base aislada para repetir esta prueba.',1;
    DECLARE @E bigint,@Other bigint,@Inactive bigint,@Unit bigint,@OtherUnit bigint,
            @Stock bigint,@NoStock bigint,@Foreign bigint,@Archived bigint,@Origin bigint,@Warehouse1 bigint,@Warehouse2 bigint,@Warehouse3 bigint;
    INSERT core.Empresa(Codigo,Nit,DigitoVerificacion,RazonSocial) VALUES(N'QA_CATALOG_1',N'123400000','1',N'Empresa de ejemplo 1');
    SET @E=SCOPE_IDENTITY();
    INSERT core.Empresa(Codigo,Nit,DigitoVerificacion,RazonSocial) VALUES(N'QA_CATALOG_2',N'123400000','2',N'Empresa de ejemplo 2');
    SET @Other=SCOPE_IDENTITY();
    INSERT core.Empresa(Codigo,Nit,DigitoVerificacion,RazonSocial,Activa) VALUES(N'QA_CATALOG_3',N'123400000','3',N'Empresa de ejemplo 3',0);
    SET @Inactive=SCOPE_IDENTITY();
    INSERT inv.UnidadMedida(EmpresaId,Codigo,Nombre,Simbolo) VALUES(@E,N'UNI',N'Unidad QA',N'u');
    SET @Unit=SCOPE_IDENTITY();
    INSERT inv.UnidadMedida(EmpresaId,Codigo,Nombre,Simbolo) VALUES(@Other,N'UNI',N'Unidad QA',N'u');
    SET @OtherUnit=SCOPE_IDENTITY();
    INSERT inv.Articulo(EmpresaId,Codigo,Descripcion,Tipo,UnidadBaseId,TipoInventario,PrecioListaConIva)
        VALUES(@E,N'MO-1',N'Moto de QA','INVENTARIO',@Unit,'MOTO',8500000);
    SET @Stock=SCOPE_IDENTITY();
    INSERT inv.Articulo(EmpresaId,Codigo,Descripcion,Tipo,UnidadBaseId,TipoInventario,PrecioListaConIva)
        VALUES(@E,N'MO-2',N'Moto sin existencias','INVENTARIO',@Unit,'MOTO',NULL);
    SET @NoStock=SCOPE_IDENTITY();
    INSERT inv.Articulo(EmpresaId,Codigo,Descripcion,Tipo,UnidadBaseId,TipoInventario,Activo)
        VALUES(@E,N'MO-ARCHIVADA',N'Moto inactiva','INVENTARIO',@Unit,'MOTO',0);
    SET @Archived=SCOPE_IDENTITY();
    INSERT inv.ArticuloInventarioExterno(EmpresaId,Servidor,[Base],IdArticuloExterno,ArticuloId,
                                        Codigo,Presentacion,Activo,ManejaSerial,ManejaLote,RequiereVencimiento)
        VALUES(@E,N'qa-local',N'qa-source',1,@Stock,N'MODELO ORIGINAL',N'AZUL-NEGRO',1,0,0,0);
    INSERT inv.Articulo(EmpresaId,Codigo,Descripcion,Tipo,UnidadBaseId,TipoInventario,PrecioListaConIva)
        VALUES(@Other,N'MO-1',N'Moto de otro negocio','INVENTARIO',@OtherUnit,'MOTO',100);
    SET @Foreign=SCOPE_IDENTITY();
    INSERT inv.Bodega(EmpresaId,Codigo,Nombre) VALUES(@E,N'B-1',N'Bodega QA 1');
    SET @Warehouse1=SCOPE_IDENTITY();
    INSERT inv.Bodega(EmpresaId,Codigo,Nombre) VALUES(@E,N'B-2',N'Bodega QA 2');
    SET @Warehouse2=SCOPE_IDENTITY();
    INSERT inv.Bodega(EmpresaId,Codigo,Nombre,Activa) VALUES(@E,N'B-3',N'Bodega QA no activa',0);
    SET @Warehouse3=SCOPE_IDENTITY();
    INSERT inv.SaldoArticuloBodega(EmpresaId,BodegaId,ArticuloId,Existencia)
        VALUES(@E,@Warehouse1,@Stock,10),(@E,@Warehouse2,@Stock,3),(@E,@Warehouse3,@Stock,2);
    INSERT inv.OrigenInventario(EmpresaId,ArticuloId,OrigenClave,TipoOrigen)
        VALUES(@E,@Stock,N'qa-catalog-orig-1','QA');
    SET @Origin=SCOPE_IDENTITY();
    INSERT inv.SaldoOrigenBodega(EmpresaId,BodegaId,ArticuloId,OrigenInventarioId,CantidadDisponible)
        VALUES(@E,@Warehouse1,@Stock,@Origin,8),(@E,@Warehouse2,@Stock,@Origin,3),(@E,@Warehouse3,@Stock,@Origin,2);
    INSERT seg.Usuario(Correo,NombreCompleto) VALUES(N'catalog-qa@example.invalid',N'Catalog QA');
    SELECT @E,@Other,@Inactive,@Stock,@NoStock,@Foreign,@Archived,CONVERT(bigint,SCOPE_IDENTITY());
    """;
long company, other, inactive, stocked, noStock, foreign, archived, actor;
await using (var reader = await command.ExecuteReaderAsync(ct))
{
    Check(await reader.ReadAsync(ct), "semillas QA");
    (company, other, inactive, stocked, noStock, foreign, archived, actor) =
        (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5),
         reader.GetInt64(6), reader.GetInt64(7));
}

var page = await catalog.SearchAsync(new(company, "123.400.000-1", "moto", Limit: 1), ct);
Check(page is { Count: 1 } && page[0].Id == stocked && page[0].Price == 8500000 && page[0].Category == "MOTO", "búsqueda por empresa, código, categoría y precio");
Check(page![0].Warehouses.Select(w => (w.Code, w.Available)).SequenceEqual([("B-1", 8m), ("B-2", 3m)]),
    "todas las bodegas activas, límite por artículo y disponibilidad según origen");
Check(page[0].SourceCode == "MODELO ORIGINAL" && page[0].Presentation == "AZUL-NEGRO", "búsqueda conserva códigos de origen y presentación");
Check((await catalog.SearchAsync(new(company, "123400000-1", "MODELO ORIGINAL"), ct))?.Single().Id == stocked,
    "la búsqueda comercial también encuentra el código de origen");
var noStockSearch = await catalog.SearchAsync(new(company, "123400000-1", "MO-2", Limit: 1), ct);
Check(noStockSearch is { Count: 1 } && noStockSearch[0].Id == noStock && noStockSearch[0].Warehouses.Count == 0,
    "la búsqueda de cotizaciones incluye un artículo activo sin existencias, sin inventar bodegas disponibles");
Check((await catalog.SearchAsync(new(company, "123400000-1", "moto"), ct))?.Select(x => x.Id).ToHashSet()
    .SetEquals([stocked, noStock]) == true, "buscar por texto incluye con y sin stock, solo en la empresa activa");
var requested = await catalog.SearchAsync(new(company, "123400000-1", ArticleIds: [stocked, noStock, foreign]), ct);
Check(requested is { Count: 2 } && requested.Any(item => item.Id == noStock && item.Price is null && item.Warehouses.Count == 0),
    "búsqueda exacta incluye sin precio/sin existencias y omite otra empresa");
Check(await catalog.SearchAsync(new(company, "123400000-2"), ct) is null, "NIT incorrecto");
Check(await catalog.SearchAsync(new(inactive, "123400000-3"), ct) is null, "empresa inactiva");
await ExpectArgumentAsync(async () => { await catalog.SearchAsync(new(company, "123400000-1", "moto", ArticleIds: [stocked]), ct); });

var firstSync = await catalog.SearchAsync(new(company, "123400000-1", Limit: 1, SyncAfterId: 0), ct);
Check(firstSync is { Count: 1 } && firstSync[0].Id == stocked && firstSync[0].Warehouses.Count == 0
    && firstSync[0].Price == 8500000 && firstSync[0].SourceCode == "MODELO ORIGINAL" && firstSync[0].Presentation == "AZUL-NEGRO",
    "sincroniza por cursor con precio y presentación de origen, sin existencias por bodega");
var secondSync = await catalog.SearchAsync(new(company, "123400000-1", Limit: 1, SyncAfterId: firstSync![0].Id), ct);
Check(secondSync is { Count: 1 } && secondSync[0].Id == noStock && secondSync[0].Price is null
    && secondSync[0].SourceCode is null && secondSync[0].Presentation is null,
    "incluye el artículo activo sin existencias ni origen");
Check((await catalog.SearchAsync(new(company, "123400000-1", SyncAfterId: secondSync![0].Id), ct))?.Count == 0
    && (await catalog.SearchAsync(new(company, "123400000-1", ArticleId: archived), ct))?.Count == 0,
    "fin de paginación sin inactivos ni artículos de otra empresa");
Check(await catalog.SearchAsync(new(company, "123400000-2", SyncAfterId: 0), ct) is null, "la sincronización también verifica empresa y NIT");
await ExpectArgumentAsync(async () => { await catalog.SearchAsync(new(company, "123400000-1", SyncAfterId: -1), ct); });
await ExpectArgumentAsync(async () => { await catalog.SearchAsync(new(company, "123400000-1", "MO", SyncAfterId: 0), ct); });
await ExpectArgumentAsync(async () => { await catalog.SearchAsync(new(company, "123400000-1", ArticleIds: [stocked], SyncAfterId: 0), ct); });
await ExpectArgumentAsync(async () => { await catalog.SearchAsync(new(company, "123400000-1", Limit: 101, SyncAfterId: 0), ct); });

Check((await prices.ListAsync(company, ct)).Count == 2 && (await prices.ListAsync(other, ct)).Single().Id == foreign,
    "listado aislado por empresa");
await ExpectArgumentAsync(async () => { await prices.UpdateAsync(company, actor, new([new("MO-1", 2, 8500000), new("mo-1", 3, 8500000)]), ct); });
await ExpectArgumentAsync(async () => { await prices.UpdateAsync(company, actor, new([new("MO-2", 0, null)]), ct); });
var conflict = await prices.UpdateAsync(company, actor, new([new("MO-1", 8950000, 8500000), new("NO-EXISTE", 150, null)]), ct);
Check(conflict.Updated == 0 && conflict.Conflicts.Single().Reason == "ARTICULO_NO_ACTIVO" &&
    (await prices.ListAsync(company, ct)).Single(item => item.Id == stocked).Price == 8500000, "lote inexistente no cambia precios");
var applied = await prices.UpdateAsync(company, actor, new([new("MO-1", 8950000, 8500000), new("MO-2", 150000, null)]), ct);
Check(applied.Updated == 2 && applied.Conflicts.Count == 0, "lote aplica cambio y precio previamente nulo");
var stale = await prices.UpdateAsync(company, actor, new([new("MO-1", 9400000, 8500000), new("MO-2", 175000, 150000)]), ct);
Check(stale.Updated == 0 && stale.Conflicts.Single().Reason == "PRECIO_CAMBIO"
    && (await prices.ListAsync(company, ct)).Single(item => item.Id == noStock).Price == 150000,
    "precio anterior desactualizado deshace el lote");

using var audit = connection.CreateCommand();
audit.CommandText = """
    SELECT COUNT(*) FROM audit.Evento
    WHERE Operacion='PRECIO_LISTA_ACTUALIZADO' AND UsuarioId=@Actor
      AND JSON_VALUE(ValoresPosteriores,'$.PrecioListaConIva') IS NOT NULL
      AND ISJSON(ValoresAnteriores)=1;
    """;
audit.Parameters.AddWithValue("@Actor", actor);
Check(Convert.ToInt32(await audit.ExecuteScalarAsync(ct)) == 2, "auditoría de los cambios efectivos");
Check((await catalog.SearchAsync(new(company, "123400000-1", ArticleId: stocked), ct))?.Single().Price == 8950000,
    "el CRM lee el precio actualizado");
var updatedWithoutStock = await catalog.SearchAsync(new(company, "123400000-1", "MO-2"), ct);
Check(updatedWithoutStock is { Count: 1 } && updatedWithoutStock[0].Price == 150000 && updatedWithoutStock[0].Warehouses.Count == 0,
    "el CRM lee el precio actualizado también sin existencias");
Console.WriteLine("ERP: catálogo CRM, disponibilidad, aislamiento, edición transaccional y auditoría validados en LocalDB aislado.");

static void Check(bool result, string message)
{
    if (!result) throw new InvalidOperationException("Falló: " + message);
}

static async Task ExpectArgumentAsync(Func<Task> action)
{
    try { await action(); }
    catch (ArgumentException) { return; }
    throw new InvalidOperationException("Se esperaba rechazar una solicitud inválida.");
}
