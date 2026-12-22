using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

namespace NexoERP.Api.MasterData;

// El ID técnico conserva la compatibilidad con documentos, borradores y reglas anteriores.
// El único maestro editable es la bodega. Código y nombre se leen siempre del catálogo vinculado.
public sealed record BranchResponse(long Id,string Codigo,string Nombre,bool Activa,long BodegaId);
public sealed class BranchCatalogRepository(TenantConnectionFactory connections)
{
    public async Task<List<BranchResponse>> ListAsync(long company,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        return await ReadAsync(c,null,company,ct);
    }

    internal static async Task<List<BranchResponse>> ReadAsync(SqlConnection c,SqlTransaction? tx,long company,CancellationToken ct)
    {
        await using var q=ZeusRepository.Command(c,"""
            SELECT SucursalId,Codigo,Nombre,Activa,BodegaId FROM inv.vPuntoVentaBodega
            WHERE EmpresaId=@E AND Activa=1 ORDER BY Codigo
            """,company,tx);
        await using var r=await q.ExecuteReaderAsync(ct);
        var rows=new List<BranchResponse>();
        while(await r.ReadAsync(ct))rows.Add(new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetBoolean(3),r.GetInt64(4)));
        return rows;
    }

    internal static ZeusSourceRoute[] MergeRoutes(List<BranchResponse> points,ZeusSourceRoute[] incoming,ZeusSourceRoute[] saved)
    {
        var byId=points.ToDictionary(p=>p.Id);
        var routes=new List<ZeusSourceRoute>();
        foreach(var rule in incoming)
        {
            if(rule.SucursalId is not long id || !byId.TryGetValue(id,out var point))
                throw new ArgumentException("Selecciona una bodega activa de esta empresa en Fuentes por bodega.");
            routes.Add(rule with{Sucursal=point.Nombre,Usuarios=[]});
        }
        // Nunca eliminar al guardar otra bodega las reglas de un catálogo anterior, inactivo o pendiente de sincronizar.
        routes.AddRange(saved.Where(rule=>rule.SucursalId is not long id || !byId.ContainsKey(id)));
        return routes.ToArray();
    }
}

public static class BranchCatalogModule
{
    public static void MapBranches(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{empresaId:long}/master-data/branches",
            async(long empresaId,TenantConnectionFactory factory,CancellationToken ct)=>
                Results.Ok(await new BranchCatalogRepository(factory).ListAsync(empresaId,ct)));
    }
}
