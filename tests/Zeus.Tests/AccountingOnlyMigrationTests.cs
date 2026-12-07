using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

internal static class AccountingOnlyMigrationTests
{
    internal static async Task RunAsync(SqlConnection connection,string cs,string root,Action<bool,string> check)
    {
        await using var command=connection.CreateCommand();
        command.CommandText="""
            EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;
            ALTER TABLE core.ZeusEnvio ADD ZeusEnvioId bigint IDENTITY,RecepcionMercanciaId bigint NULL,
                Snapshot nvarchar(max),Clave uniqueidentifier NOT NULL DEFAULT NEWID(),
                Intentos int NOT NULL DEFAULT 0,Fuente varchar(2),Documento varchar(10),Error nvarchar(1000),
                ActualizadoEnUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME();
            """;
        await command.ExecuteNonQueryAsync();
        async Task Apply(string name)
        {
            var script=await File.ReadAllTextAsync(Path.Combine(root,"database/migrations",name+".sql"));
            foreach(var batch in Regex.Split(script,@"(?im)^\s*GO\s*$"))
            {
                if(string.IsNullOrWhiteSpace(batch))continue;
                command.CommandText=batch;
                await command.ExecuteNonQueryAsync();
            }
        }
        await Apply("102_zeus_inventory_receipt_posting");
        var keys=new[] {Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid()};
        command.CommandText="""
            UPDATE core.ZeusConfiguracion SET Configuracion=JSON_MODIFY(Configuracion,'$.EntradasDesdeInventario',CONVERT(bit,1))
            WHERE EmpresaId=3;
            INSERT core.ZeusEnvio(EmpresaId,RecepcionMercanciaId,Estado,Clave,InventarioNativo,Intentos,ConsecutivoInventario,Fuente,Documento)
            VALUES(3,101,'REQUIERE_REVISION',@New,1,0,NULL,NULL,NULL),
                  (3,102,'RECHAZADO',@Rejected,1,1,NULL,NULL,NULL),
                  (3,103,'CONTABILIZADO',@Historic,1,1,91,'12','0000000001'),
                  (3,104,'PENDIENTE',@Accounting,0,0,NULL,NULL,NULL),
                  (3,105,'ENVIANDO',@Sending,1,1,NULL,NULL,NULL);
            """;
        for(var index=0;index<keys.Length;index++)
            command.Parameters.AddWithValue(new[]{"@New","@Rejected","@Historic","@Accounting","@Sending"}[index],keys[index]);
        await command.ExecuteNonQueryAsync();
        try
        {
            await Apply("103_nexo_inventory_accounting_only");
            throw new Exception("La migración debía bloquear cambios mientras el envío de inventario está activo");
        }
        catch(SqlException error) when(error.Number==52167)
        {
            check(true,"La migración espera que se resuelva un envío nativo en curso");
        }
        command.Parameters.Clear();
        command.CommandText="UPDATE core.ZeusEnvio SET Estado='INCIERTO' WHERE RecepcionMercanciaId=105;";
        await command.ExecuteNonQueryAsync();
        await Apply("103_nexo_inventory_accounting_only");
        await Apply("103_nexo_inventory_accounting_only");
        command.CommandText="""
            SELECT COUNT(*) FROM core.ZeusEnvio
            WHERE (Clave=@New AND Estado='REQUIERE_REVISION' AND InventarioNativo=0 AND SnapshotInventario IS NULL AND Intentos=0)
               OR (Clave=@Rejected AND Estado='INCIERTO' AND InventarioNativo=1 AND Intentos=1)
               OR (Clave=@Historic AND Estado='CONTABILIZADO' AND InventarioNativo=1 AND ConsecutivoInventario=91 AND Documento='0000000001')
               OR (Clave=@Sending AND Estado='INCIERTO' AND InventarioNativo=1);
            """;
        command.Parameters.AddWithValue("@New",keys[0]);
        command.Parameters.AddWithValue("@Rejected",keys[1]);
        command.Parameters.AddWithValue("@Historic",keys[2]);
        command.Parameters.AddWithValue("@Sending",keys[4]);
        check(Convert.ToInt32(await command.ExecuteScalarAsync())==4,
            "Solo se redirige el envío sin intentos y se conserva la clave y el historial de los demás");
        command.CommandText="""
            SELECT COUNT(*) FROM core.ZeusConfiguracion
            WHERE EmpresaId=3 AND JSON_VALUE(Configuracion,'$.EntradasDesdeInventario') IS NULL;
            """;
        check(Convert.ToInt32(await command.ExecuteScalarAsync())==1,"Se retira la opción de envío directo a inventario");
        command.CommandText="""
            INSERT core.ZeusEnvio(EmpresaId,RecepcionMercanciaId,Estado,InventarioNativo)
            VALUES(3,106,'PENDIENTE',1);
            """;
        await command.ExecuteNonQueryAsync();
        var configuration=new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string,string?>{{"ConnectionStrings:NexoErp",cs}}).Build();
        var repo=new ZeusRepository(new TenantConnectionFactory(configuration));
        check((await repo.ClaimAsync(default))?.Key==keys[3]&&await repo.ClaimAsync(default) is null,
            "El despachador reclama solo el comprobante contable aunque aparezca un pendiente de inventario antiguo");
    }
}
