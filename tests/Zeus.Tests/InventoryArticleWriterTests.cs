using System.Data;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

static class InventoryArticleWriterTests
{
    internal static async Task SqlAsync(SqlConnection connection, SqlConnection admin, Action<bool, string> check)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE dbo.Articulo (
                IdArticulo numeric(18,0) IDENTITY PRIMARY KEY,
                Codigo varchar(50) NOT NULL,
                Nombre varchar(100) NOT NULL,
                Descripcion varchar(1000) NULL,
                CodigoBarra varchar(50) NULL,
                Grupo varchar(50) NOT NULL,
                Tipo varchar(30) NULL,
                [Valorización] varchar(30) NULL,
                Presentacion varchar(150) NOT NULL,
                DesHabilitado bit NOT NULL,
                ExigeSerie bit NOT NULL,
                Lote bit NOT NULL,
                Perecedero bit NOT NULL,
                PorcentajeIva decimal(18,4) NULL,
                UNIQUE (Presentacion,Codigo)
            );
            INSERT dbo.Articulo (Codigo,Nombre,Grupo,Tipo,[Valorización],Presentacion,DesHabilitado,ExigeSerie,Lote,Perecedero,PorcentajeIva)
            VALUES ('MODELO','Artículo modelo','GRUPO','PRODUCTO TERMINADO','PROMEDIO','UNIDAD',0,0,0,0,19);
            """;
        await command.ExecuteNonQueryAsync();
        command.CommandText = """
            CREATE PROCEDURE dbo.SpWSG_Articulo @XML varchar(max)
            AS
            BEGIN
                SET NOCOUNT ON;
                DECLARE @Document xml=CONVERT(xml,@XML);
                DECLARE @Code varchar(50)=@Document.value('(/Articulo/Codigo/text())[1]','varchar(50)');
                IF @Document.value('(/Articulo/Op/text())[1]','varchar(30)')<>'I' RETURN 1;

                INSERT dbo.Articulo (Codigo,Nombre,Descripcion,Grupo,Tipo,[Valorización],Presentacion,DesHabilitado,ExigeSerie,Lote,Perecedero,PorcentajeIva)
                SELECT @Code,
                    a.Item.value('(Nombre/text())[1]','varchar(100)'),
                    a.Item.value('(Descripcion/text())[1]','varchar(1000)'),
                    a.Item.value('(Grupo/text())[1]','varchar(50)'),
                    a.Item.value('(Tipo/text())[1]','varchar(30)'),
                    a.Item.value('(Valorizacion/text())[1]','varchar(30)'),
                    a.Item.value('(Presentacion/text())[1]','varchar(150)'),
                    a.Item.value('(DesHabilitado/text())[1]','bit'),
                    a.Item.value('(ExigeSerie/text())[1]','bit'),
                    a.Item.value('(Lote/text())[1]','bit'),
                    a.Item.value('(Perecedero/text())[1]','bit'),
                    a.Item.value('(PorcentajeIva/text())[1]','decimal')
                FROM @Document.nodes('/Articulo') a(Item);
                IF @Code='Z-RECHAZADO' RETURN 1;
                RETURN 0;
            END;
            """;
        await command.ExecuteNonQueryAsync();

        var article = new ZeusInventoryArticleWriter.NewArticle("ART-Ñ&1", "Artículo & repuesto <nuevo>",
            "unidad", true, false, false, 5, "MODELO 2027 VERDE");
        await ZeusInventoryArticleWriter.WriteAsync(connection, [article], "MODELO", "UNIDAD", default);
        var page = await ZeusInventoryCatalog.ReadPageAsync(connection, article.Code, 1, default);
        check(page.Items is [{ Activo: true } saved] && saved.Codigo == article.Code &&
            saved.Descripcion == article.Description && saved.Presentacion == article.Presentation,
            "El alta por XML aparece de inmediato en el catálogo de inventario del destino");

        command.CommandText = """
            SELECT COUNT(*) FROM dbo.Articulo WHERE Codigo='ART-Ñ&1' AND Grupo='GRUPO' AND Tipo='PRODUCTO TERMINADO'
                AND [Valorización]='PROMEDIO' AND ExigeSerie=1 AND Lote=0 AND Perecedero=0 AND PorcentajeIva=5;
            """;
        check(Convert.ToInt32(await command.ExecuteScalarAsync()) == 1,
            "El alta usa la clasificación del modelo y conserva los controles y el IVA del artículo");

        await ZeusInventoryArticleWriter.WriteAsync(connection, [article], null, null, default);
        command.CommandText = "SELECT COUNT(*) FROM dbo.Articulo WHERE Codigo='ART-Ñ&1';";
        check(Convert.ToInt32(await command.ExecuteScalarAsync()) == 1,
            "Reintentar el alta reutiliza el mismo código y presentación sin duplicarlo");

        var first = article with { Code = "A-LOTE", Presentation = null, Serial = false, Lot = true, Perishable = true };
        var rejected = article with { Code = "Z-RECHAZADO" };
        try
        {
            await ZeusInventoryArticleWriter.WriteAsync(connection, [rejected, first], "MODELO", "UNIDAD", default);
            throw new InvalidOperationException("El lote con un artículo rechazado debía fallar.");
        }
        catch (SqlException error) when (error.Number == 52175)
        {
            command.CommandText = "SELECT COUNT(*) FROM dbo.Articulo WHERE Codigo IN('A-LOTE','Z-RECHAZADO');";
            check(Convert.ToInt32(await command.ExecuteScalarAsync()) == 0,
                "El rechazo del segundo artículo revierte ambas altas del lote en inventario");
        }

        await CheckCompanyDestinationAsync(connection, admin, check);
    }

    private static async Task CheckCompanyDestinationAsync(SqlConnection connection, SqlConnection admin, Action<bool, string> check)
    {
        const long company = 42;
        var login = "NexoArticuloFixture_" + Guid.NewGuid().ToString("N");
        var password = "Pr1!" + Guid.NewGuid().ToString("N");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:NexoErp"] = connection.ConnectionString
        }).Build();
        var tenants = new TenantConnectionFactory(configuration);
        var store = new ZeusConnectionStore(tenants, configuration, new EphemeralDataProtectionProvider());
        var tracking = new ZeusInventoryArticleTrackingRepository(tenants);
        var writer = new ZeusInventoryArticleWriter(store, tracking, NullLogger<ZeusInventoryArticleWriter>.Instance);
        await using var setup = admin.CreateCommand();
        setup.CommandText = $"CREATE LOGIN [{login}] WITH PASSWORD='{password}', CHECK_POLICY=OFF;";
        await setup.ExecuteNonQueryAsync();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $$"""
                CREATE USER [{{login}}] FOR LOGIN [{{login}}];
                GRANT SELECT ON OBJECT::dbo.Articulo TO [{{login}}];
                GRANT EXECUTE ON OBJECT::dbo.SpWSG_Articulo TO [{{login}}];
                EXEC('CREATE SCHEMA core');
                EXEC('CREATE SCHEMA inv');
                EXEC('CREATE SCHEMA seg');
                CREATE TABLE core.Empresa (EmpresaId bigint PRIMARY KEY);
                INSERT core.Empresa VALUES(42),(43);
                CREATE TABLE core.SchemaMigration (MigrationId varchar(100) PRIMARY KEY,Descripcion nvarchar(250));
                CREATE TABLE core.Probe (EmpresaId bigint);
                EXEC(N'CREATE FUNCTION seg.fn_EmpresaAccess(@EmpresaId bigint) RETURNS TABLE WITH SCHEMABINDING AS
                    RETURN SELECT 1 AS Permitido WHERE @EmpresaId=TRY_CONVERT(bigint,SESSION_CONTEXT(N''EmpresaId''));');
                CREATE TABLE core.ZeusConexion (EmpresaId bigint, Servidor nvarchar(150), BaseDatosInventario nvarchar(128),
                    BaseDatos nvarchar(128), UsuarioSql nvarchar(128), PasswordProtegido nvarchar(max), ConfiarCertificado bit);
                CREATE TABLE core.ZeusConfiguracion (EmpresaId bigint, Configuracion nvarchar(max));
                INSERT core.ZeusConexion VALUES
                    (42,@Server,DB_NAME(),N'BaseContableNoUsar',@Login,@Password,1),
                    (43,@Server,N'BaseOtraEmpresaNoUsar',N'BaseContableNoUsar',@Login,@Password,1);
                INSERT core.ZeusConfiguracion VALUES
                    (42,N'{"PlantillaArticuloInventario":"MODELO","PresentacionPlantillaArticuloInventario":"UNIDAD"}'),
                    (43,N'{"PlantillaArticuloInventario":"OTRA"}');
                CREATE TABLE inv.UnidadMedida (EmpresaId bigint, UnidadMedidaId bigint, Nombre nvarchar(80));
                CREATE TABLE inv.Articulo (EmpresaId bigint, ArticuloId bigint, Codigo nvarchar(50), Descripcion nvarchar(300),
                    UnidadBaseId bigint, ManejaSerial bit, ManejaLote bit, RequiereVencimiento bit, PorcentajeIvaVenta decimal(9,4),
                    Activo bit, Tipo varchar(20));
                INSERT inv.UnidadMedida VALUES (42,1,N'caja'),(43,1,N'libra');
                INSERT inv.Articulo VALUES
                    (42,9,N'DESDE-NEXO',N'Artículo del maestro',1,0,1,1,5,1,'INVENTARIO'),
                    (42,10,N'DESDE-XML',N'Artículo de la entrada',1,1,0,0,19,1,'INVENTARIO'),
                    (42,11,N'Z-RECHAZADO',N'Artículo rechazado por el destino',1,0,0,0,19,1,'INVENTARIO'),
                    (43,9,N'OTRO-TENANT',N'No debe llegar al catálogo',1,0,0,0,0,1,'INVENTARIO');
                """;
            command.Parameters.Add("@Server", SqlDbType.NVarChar, 150).Value = connection.DataSource;
            command.Parameters.Add("@Login", SqlDbType.NVarChar, 128).Value = login;
            command.Parameters.Add("@Password", SqlDbType.NVarChar, -1).Value = store.Protect(company, password);
            await command.ExecuteNonQueryAsync();
            command.Parameters.Clear();
            command.CommandText = """
                CREATE SECURITY POLICY seg.EmpresaSecurityPolicy
                ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.Probe WITH(STATE=ON);
                """;
            await command.ExecuteNonQueryAsync();

            var script = await File.ReadAllTextAsync(Path.Combine(Directory.GetCurrentDirectory(), "database", "migrations",
                "104_zeus_inventory_article_tracking.sql"));
            var batches = Regex.Split(script, @"(?im)^\s*GO\s*$").Where(batch => !string.IsNullOrWhiteSpace(batch)).ToArray();
            for (var pass = 0; pass < 2; pass++)
            foreach (var batch in batches)
            {
                command.CommandText = batch;
                await command.ExecuteNonQueryAsync();
            }
            command.CommandText = "SELECT COUNT(*) FROM core.SchemaMigration WHERE MigrationId='104_zeus_inventory_article_tracking';";
            check(Convert.ToInt32(await command.ExecuteScalarAsync()) == 1, "La migración del seguimiento es idempotente");

            await using var local = await tenants.OpenAsync(company, false, default);
            await using var transaction = (SqlTransaction)await local.BeginTransactionAsync();
            var destination = await store.ResolveInventoryArticleDestinationAsync(company, local, transaction, default);
            var target = new SqlConnectionStringBuilder(destination.ConnectionString);
            check(target.InitialCatalog == connection.Database && target.ApplicationIntent == ApplicationIntent.ReadWrite &&
                destination.TemplateCode == "MODELO" && destination.TemplatePresentation == "UNIDAD",
                "El alta resuelve la base de inventario en escrituras y el modelo de la empresa activa");
            await writer.EnsureCreatedAsync(company, local, transaction, new Dictionary<long, string?>
            {
                [9] = null,
                [10] = "MOD 2027 VERDE"
            }, "ENTRADA_XML", "FAC-PRUEBA", default);
            await transaction.CommitAsync();

            command.CommandText = """
                SELECT COUNT(*) FROM dbo.Articulo WHERE Codigo IN('DESDE-NEXO','DESDE-XML','OTRO-TENANT');
                """;
            var count = Convert.ToInt32(await command.ExecuteScalarAsync());
            check(count == 2 && (await ZeusInventoryCatalog.ReadPageAsync(connection, "DESDE-NEXO", 1, default))
                .Items is [{ Presentacion: "CAJA" }] && (await ZeusInventoryCatalog.ReadPageAsync(connection, "DESDE-XML", 1, default))
                .Items is [{ Presentacion: "MOD 2027 VERDE" }],
                "El alta completa solo publica los IDs de la empresa y toma su unidad o la presentación solicitada");

            var confirmed = await tracking.ListAsync(company, "FAC-PRUEBA", 1, default);
            check(confirmed.Items.Count == 2 && confirmed.Items.All(item => item is
                { Estado: "CONFIRMADO", Origen: "ENTRADA_XML", Referencia: "FAC-PRUEBA", FechaUtc.Kind: DateTimeKind.Utc }) &&
                confirmed.Items.Single(item => item.Codigo == "DESDE-NEXO").Presentacion == "CAJA",
                "El seguimiento muestra el alta confirmada de la factura con su presentación final y fecha UTC");

            await using var retryTransaction = (SqlTransaction)await local.BeginTransactionAsync();
            await writer.EnsureCreatedAsync(company, local, retryTransaction, new Dictionary<long, string?> { [9] = null },
                "MAESTROS", "PRUEBA-REINTENTO", default);
            await retryTransaction.CommitAsync();
            check((await tracking.ListAsync(company, "PRUEBA-REINTENTO", 1, default)).Items is
                [{ Estado: "YA_EXISTIA", Origen: "MAESTROS", Presentacion: "CAJA" }],
                "El seguimiento distingue un artículo ya existente de un alta nueva");

            await using var rejectedTransaction = (SqlTransaction)await local.BeginTransactionAsync();
            try
            {
                await writer.EnsureCreatedAsync(company, local, rejectedTransaction, new Dictionary<long, string?> { [11] = null },
                    "ENTRADA_XML", "FAC-RECHAZADA", default);
                throw new InvalidOperationException("El intento rechazado debía fallar.");
            }
            catch (ArgumentException error) when (error.InnerException is SqlException { Number: 52175 })
            {
                await rejectedTransaction.RollbackAsync();
                check((await tracking.ListAsync(company, "FAC-RECHAZADA", 1, default)).Items is
                    [{ Estado: "REQUIERE_REVISION", Detalle.Length: > 0 }],
                    "El seguimiento conserva el rechazo al revertir la operación en Nexo");
            }

            var otherAttempt = await tracking.StartAsync(43, "MAESTROS", "OTRA-EMPRESA",
                [new("OTRO-TENANT", "Artículo de otra empresa", null)], default);
            check((await tracking.ListAsync(company, "OTRA-EMPRESA", 1, default)).Items.Count == 0 &&
                (await tracking.ListAsync(43, "OTRA-EMPRESA", 1, default)).Items is [{ Estado: "EN_PROCESO" }],
                "La consulta de seguimiento se limita a los intentos de la empresa activa");
            await using var unfiltered = local.CreateCommand();
            unfiltered.CommandText = "SELECT COUNT(*) FROM core.ZeusArticuloEnvio WHERE Referencia='OTRA-EMPRESA';";
            check(Convert.ToInt32(await unfiltered.ExecuteScalarAsync()) == 0,
                "RLS oculta los intentos de otra empresa incluso sin filtro de tenant en la consulta");

            ZeusArticlePostingResult[] otherResults = [new("OTRO-TENANT", "UNIDAD", "CONFIRMADO")];
            try
            {
                await tracking.CompleteAsync(company, otherAttempt, otherResults, default);
                throw new InvalidOperationException("Se permitió finalizar un intento de otra empresa.");
            }
            catch (SqlException error) when (error.Number == 52176)
            {
                check((await tracking.ListAsync(43, "OTRA-EMPRESA", 1, default)).Items is [{ Estado: "EN_PROCESO" }],
                    "No se puede finalizar el intento de otra empresa con su identificador");
            }

            await tracking.CompleteAsync(43, otherAttempt, otherResults, default);
            var finished = (await tracking.ListAsync(43, "OTRA-EMPRESA", 1, default)).Items.Single();
            await tracking.CompleteAsync(43, otherAttempt, otherResults, default);
            check((await tracking.ListAsync(43, "OTRA-EMPRESA", 1, default)).Items is [var retried] && retried == finished,
                "Finalizar dos veces el mismo intento conserva el estado y la fecha confirmada");

            var pageItems = Enumerable.Range(1, 51)
                .Select(index => new ZeusArticlePostingItem($"PAG-{index:000}", "Artículo paginado", null)).ToArray();
            await tracking.StartAsync(company, "MAESTROS", "PAGINACION", pageItems, default);
            var firstPage = await tracking.ListAsync(company, "PAGINACION", 1, default);
            var secondPage = await tracking.ListAsync(company, "PAGINACION", 2, default);
            check(firstPage is { Pagina: 1, HayMas: true, Items.Count: 50 } &&
                secondPage is { Pagina: 2, HayMas: false, Items: [{ Codigo: "PAG-051" }] },
                "El seguimiento pagina sin repetir ni perder los artículos de un mismo intento");
        }
        finally
        {
            SqlConnection.ClearAllPools();
            setup.CommandText = $"DROP LOGIN [{login}];";
            await setup.ExecuteNonQueryAsync();
        }
    }
}
