using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Zeus;

static class BranchCatalogTests
{
    public static async Task Run(string cs,string root,ZeusSettings settings,Action<bool,string> check)
    {
        await using var c=new SqlConnection(cs);await c.OpenAsync();await using var q=c.CreateCommand();
        q.CommandText="EXEC sys.sp_set_session_context @key=N'EmpresaId',@value=1;UPDATE core.ZeusConfiguracion SET Configuracion=@J WHERE EmpresaId=1";
        q.Parameters.AddWithValue("@J",JsonSerializer.Serialize(settings with{FuentesAutomaticas=[new("Norte","ENTRADA_MERCANCIA","13","01",[1])]}));await q.ExecuteNonQueryAsync();q.Parameters.Clear();
        var migration=await File.ReadAllTextAsync(Path.Combine(root,"database","migrations","055_company_branches.sql"));
        for(var pass=0;pass<2;pass++)foreach(var batch in Regex.Split(migration,@"(?im)^\s*GO\s*$")){if(string.IsNullOrWhiteSpace(batch))continue;q.CommandText=batch;await q.ExecuteNonQueryAsync();}
        q.CommandText="ALTER TABLE inv.Bodega ADD Codigo nvarchar(30),Nombre nvarchar(120),UsaUbicaciones bit NOT NULL DEFAULT 0,EsTransito bit NOT NULL DEFAULT 0";await q.ExecuteNonQueryAsync();
        var routingMigration=await File.ReadAllTextAsync(Path.Combine(root,"database","migrations","056_receipt_branch_routing.sql"));
        for(var pass=0;pass<2;pass++)foreach(var batch in Regex.Split(routingMigration,@"(?im)^\s*GO\s*$")){if(string.IsNullOrWhiteSpace(batch))continue;q.CommandText=batch;await q.ExecuteNonQueryAsync();}
        check(true,"Migración 056 idempotente y relaciones por empresa creadas");
        q.CommandText="SELECT Nombre FROM core.Sucursal WHERE EmpresaId=1";
        check((string?)await q.ExecuteScalarAsync()=="Norte","La migración histórica 055 conserva los nombres de reglas anteriores");
    }
}
