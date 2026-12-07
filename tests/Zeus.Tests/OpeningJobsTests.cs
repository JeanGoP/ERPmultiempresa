using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

internal static class OpeningJobsTests
{
    internal static async Task RunAsync(Action<bool,string> check)
    {
        const string server = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True";
        var database = "NexoOpeningJobsTest_" + Guid.NewGuid().ToString("N");
        await using var admin = new SqlConnection(server + ";Database=master");
        await admin.OpenAsync();
        await using var setup = admin.CreateCommand();
        setup.CommandText = $"CREATE DATABASE [{database}];";
        await setup.ExecuteNonQueryAsync();
        try
        {
            setup.CommandText = $"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON;";
            await setup.ExecuteNonQueryAsync();
            var cs = server + ";Database=" + database;
            await using var fixture = new SqlConnection(cs);
            await fixture.OpenAsync();
            await using var command = fixture.CreateCommand();
            async Task Execute(string sql)
            {
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync();
            }
            await Execute("""
                EXEC('CREATE SCHEMA core'); EXEC('CREATE SCHEMA inv'); EXEC('CREATE SCHEMA seg');
                CREATE TABLE core.SchemaMigration(MigrationId varchar(100) PRIMARY KEY,Descripcion nvarchar(250));
                CREATE TABLE core.Empresa(EmpresaId bigint NOT NULL PRIMARY KEY);
                CREATE TABLE seg.Usuario(UsuarioId bigint NOT NULL PRIMARY KEY);
                CREATE TABLE core.ZeusConexion(EmpresaId bigint NOT NULL PRIMARY KEY,Servidor nvarchar(150),BaseDatosInventario nvarchar(128));
                CREATE TABLE core.PeriodoInventario(EmpresaId bigint NOT NULL,FechaInicio date,FechaFin date,Estado varchar(15));
                INSERT core.Empresa VALUES (1),(2);
                INSERT seg.Usuario VALUES (42);
                INSERT core.ZeusConexion VALUES (1,'qa-source','inventory-one'),(2,'qa-source','inventory-two');
                INSERT core.PeriodoInventario VALUES (1,'20261201','20261231','ABIERTO'),(2,'20261201','20261231','ABIERTO');
                """);
            await Execute("""
                CREATE FUNCTION seg.fn_EmpresaAccess(@EmpresaId bigint) RETURNS TABLE WITH SCHEMABINDING AS
                    RETURN SELECT 1 AS Permitido WHERE @EmpresaId=TRY_CONVERT(bigint,SESSION_CONTEXT(N'EmpresaId'))
                        OR TRY_CONVERT(bit,SESSION_CONTEXT(N'BypassRls'))=1;
                """);
            await Execute("CREATE SECURITY POLICY seg.EmpresaSecurityPolicy ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.Empresa;");
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "database", "migrations"))) root = root.Parent;
            var migration = await File.ReadAllTextAsync(Path.Combine(root!.FullName, "database", "migrations",
                "107_solicitud_saldo_inicial_inventario.sql"));
            foreach (var batch in Regex.Split(migration, @"(?im)^\s*GO\s*$").Where(batch => !string.IsNullOrWhiteSpace(batch)))
                await Execute(batch);

            var config = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string,string?> { ["ConnectionStrings:NexoErp"] = cs }).Build();
            var factory = new TenantConnectionFactory(config);
            var jobs = new ZeusInventoryOpeningJobs(factory);
            var date = new DateOnly(2026, 12, 7);
            var pending = await jobs.EnqueueAsync(1, 42, date, default);
            var repeated = await jobs.EnqueueAsync(1, 42, date.AddDays(1), default);
            check(pending.Estado == "PENDIENTE" && repeated == pending,
                "Repetir una apertura pendiente conserva la solicitud y fecha inicial.");
            check(await jobs.GetAsync(2, default) is null,
                "Otra empresa consulta su propio estado de apertura.");
            await using (var tenant = await factory.OpenAsync(2, false, default))
            await using (var read = tenant.CreateCommand())
            {
                read.CommandText = "SELECT COUNT(*) FROM inv.SolicitudSaldoInicialInventario WHERE EmpresaId=1;";
                check(Convert.ToInt32(await read.ExecuteScalarAsync()) == 0, "RLS oculta la solicitud de otra empresa.");
            }

            var claims = await Task.WhenAll(jobs.ClaimAsync(default), jobs.ClaimAsync(default));
            check(claims.Count(job => job is not null) == 1, "Dos trabajadores solo reclaman una vez la solicitud pendiente.");
            var first = claims.Single(job => job is not null)!;
            check(first.Company == 1 && first.User == 42 && first.Date == date &&
                first.Server == "qa-source" && first.Database == "inventory-one", "El trabajo conserva usuario, empresa, fecha y origen.");
            repeated = await jobs.EnqueueAsync(1, 42, date.AddDays(2), default);
            check(repeated.Estado == "PROCESANDO" && repeated.FechaContable == date && await jobs.ClaimAsync(default) is null,
                "El reintento en proceso no modifica la solicitud ni habilita otro reclamo.");

            await Execute("""
                EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;
                UPDATE inv.SolicitudSaldoInicialInventario SET OcupadaHastaUtc=DATEADD(SECOND,-1,SYSUTCDATETIME()) WHERE EmpresaId=1;
                """);
            var recovered = await jobs.ClaimAsync(default) ?? throw new InvalidOperationException("No se recuperó la solicitud vencida.");
            check(recovered.Id == first.Id && recovered.Token != first.Token,
                "La ventana vencida recupera la misma solicitud con un token nuevo.");
            var total = new ZeusInventoryOpeningResult(3, 636692m, 2, 102010.5001m, false);
            await jobs.CompleteAsync(first, total, null, default);
            check((await jobs.GetAsync(1, default))?.Estado == "PROCESANDO",
                "El trabajador con token vencido no puede cerrar el reclamo recuperado.");
            await jobs.CompleteAsync(recovered, total, null, default);
            var completed = await jobs.GetAsync(1, default);
            check(completed?.Estado == "COMPLETADO" && completed.Resultado == total &&
                await jobs.EnqueueAsync(1, 42, date.AddDays(2), default) == completed &&
                await jobs.ClaimAsync(default) is null, "La apertura completada conserva el resultado exacto y no se vuelve a encolar.");

            await jobs.EnqueueAsync(2, 42, date, default);
            var other = await jobs.ClaimAsync(default) ?? throw new InvalidOperationException("No se reclamo la otra empresa.");
            await jobs.CompleteAsync(other, null, "Revisar origen.", default);
            var failed = await jobs.GetAsync(2, default);
            check(failed?.Estado == "REQUIERE_REVISION" && failed.Error == "Revisar origen." && failed.Resultado is null &&
                await jobs.GetAsync(1, default) == completed, "Un fallo queda registrado únicamente en su empresa.");
            await jobs.EnqueueAsync(2, 42, date, default);
            var retried = await jobs.ClaimAsync(default);
            check(retried?.Company == 2 && retried.Id != other.Id, "La empresa puede reintentar una solicitud que quedó por revisar.");
        }
        finally
        {
            SqlConnection.ClearAllPools();
            setup.CommandText = $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}];";
            await setup.ExecuteNonQueryAsync();
        }
    }
}
