using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace NexoERP.Api.Zeus;

public sealed record ZeusPostingStatus(string Estado,string Mensaje);

public sealed partial class ZeusRepository
{
    // Se ejecuta en la MISMA transacción ERP que contabiliza la entrada.
    internal static async Task<ZeusPostingStatus> EnqueueAutomaticAsync(SqlConnection c,SqlTransaction tx,long company,long receipt,long user,CancellationToken ct)
    {
        await using var q=Command(c,"SELECT Estado FROM inv.RecepcionMercancia WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND RecepcionMercanciaId=@R",company,tx);Add(q,"@R",receipt);
        if(await q.ExecuteScalarAsync(ct) as string!="CONTABILIZADA")throw new ArgumentException("La entrada debe estar contabilizada en esta empresa.");
        q.CommandText="SELECT Estado,InventarioNativo,CONVERT(bit,CASE WHEN Snapshot IS NOT NULL OR Intentos>0 THEN 1 ELSE 0 END) FROM core.ZeusEnvio WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND RecepcionMercanciaId=@R";
        string? state=null;
        var native=false;
        var hasPreviousAttempt=false;
        await using(var current=await q.ExecuteReaderAsync(ct))
            if(await current.ReadAsync(ct))
            {
                state=current.GetString(0);
                native=current.GetBoolean(1);
                hasPreviousAttempt=current.GetBoolean(2);
            }
        if(state is "PENDIENTE" or "ENVIANDO" or "CONTABILIZADO" or "INCIERTO")
            return new(state,native?"Entrada registrada en Nexo. Envío a inventario: "+state+". Consulta Seguimiento.":"Entrada registrada en Nexo. Contabilización: "+state+". Revisa el comprobante en Seguimiento.");
        q.CommandText="SELECT Configuracion FROM core.ZeusConfiguracion WITH(HOLDLOCK) WHERE EmpresaId=@E";
        var configuration=await q.ExecuteScalarAsync(ct) as string;
        if(configuration is null)return new("NO_CONFIGURADO","Entrada registrada en Nexo. Configura la integración contable para enviar el comprobante.");
        Add(q,"@U",user);
        q.CommandText="IF NOT EXISTS(SELECT 1 FROM core.ZeusEnvio WHERE EmpresaId=@E AND RecepcionMercanciaId=@R) INSERT core.ZeusEnvio(EmpresaId,RecepcionMercanciaId) VALUES(@E,@R);";await q.ExecuteNonQueryAsync(ct);
        if(native||(!hasPreviousAttempt&&JsonSerializer.Deserialize<ZeusSettings>(configuration)!.EntradasDesdeInventario))
            return await EnqueueInventoryReceiptAsync(c,tx,q,company,receipt,ct);
        ZeusSnapshot snapshot;
        try
        {
            if(!JsonSerializer.Deserialize<ZeusSettings>(configuration)!.Habilitado)throw new ArgumentException("Habilita la integración contable para enviar comprobantes de esta empresa.");
            q.CommandText="""
                SELECT d.XmlOriginal,COALESCE((SELECT SUM(l.Retencion) FROM comp.DocumentoProveedorLinea l WHERE l.EmpresaId=d.EmpresaId AND l.DocumentoProveedorId=d.DocumentoProveedorId),0)
                FROM inv.RecepcionMercancia r JOIN comp.DocumentoProveedor d ON d.EmpresaId=r.EmpresaId AND d.DocumentoProveedorId=r.DocumentoProveedorId WHERE r.EmpresaId=@E AND r.RecepcionMercanciaId=@R;
                SELECT CONVERT(varchar(20),l.NumeroLinea),CASE WHEN EXISTS(SELECT 1 FROM core.ZeusBodegaCuenta WHERE EmpresaId=@E) THEN COALESCE(rl.BodegaId,r.BodegaId) END
                FROM inv.RecepcionMercancia r JOIN inv.RecepcionMercanciaLinea rl ON rl.EmpresaId=r.EmpresaId AND rl.RecepcionMercanciaId=r.RecepcionMercanciaId JOIN comp.DocumentoProveedorLinea l ON l.EmpresaId=rl.EmpresaId AND l.DocumentoProveedorLineaId=rl.DocumentoProveedorLineaId WHERE r.EmpresaId=@E AND r.RecepcionMercanciaId=@R;
                """;
            string? xml;decimal retention;var warehouses=new Dictionary<string,long?>();
            await using(var reader=await q.ExecuteReaderAsync(ct))
            {
                if(!await reader.ReadAsync(ct))throw new ArgumentException("No se encuentra la factura de la entrada.");
                xml=reader.IsDBNull(0)?null:reader.GetString(0);retention=reader.GetDecimal(1);
                await reader.NextResultAsync(ct);while(await reader.ReadAsync(ct))warehouses.Add(reader.GetString(0),reader.IsDBNull(1)?null:reader.GetInt64(1));
            }
            snapshot=await BuildAsync(c,tx,company,receipt,ZeusXmlTaxes.Parse(xml,warehouses,retention),ct,user);
        }
        catch(ArgumentException e)
        {
            q.CommandText="UPDATE core.ZeusEnvio SET Estado='REQUIERE_REVISION',Error=@Error,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E AND RecepcionMercanciaId=@R";Add(q,"@Error",e.Message);await q.ExecuteNonQueryAsync(ct);
            return new("REQUIERE_REVISION","Entrada registrada en Nexo. Corrige el comprobante contable. "+e.Message);
        }
        q.CommandText="""
            UPDATE core.ZeusEnvio SET Estado='PENDIENTE',Snapshot=@J,AprobadoPor=@U,Error=NULL,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E AND RecepcionMercanciaId=@R;
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@E,@U,'ZEUS_ENCOLAR_ENTRADA','inv.RecepcionMercancia',CONVERT(nvarchar(100),@R),@J,'ZEUS');
            """;
        Add(q,"@J",SerializeSnapshot(snapshot));await q.ExecuteNonQueryAsync(ct);
        return new("PENDIENTE","Entrada registrada en Nexo. Envío contable en cola. Consulta su resultado en Seguimiento.");
    }

    private static async Task<ZeusPostingStatus> EnqueueInventoryReceiptAsync(SqlConnection c,SqlTransaction tx,
        SqlCommand q,long company,long receipt,CancellationToken ct)
    {
        ZeusInventoryReceiptSnapshot snapshot;
        try
        {
            snapshot=await BuildInventoryReceiptAsync(c,tx,company,receipt,ct);
        }
        catch(ArgumentException error)
        {
            q.CommandText="""
                UPDATE core.ZeusEnvio SET InventarioNativo=1,Estado='REQUIERE_REVISION',SnapshotInventario=NULL,
                    Error=@Error,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E AND RecepcionMercanciaId=@R;
                """;
            Add(q,"@Error",error.Message);await q.ExecuteNonQueryAsync(ct);
            return new("REQUIERE_REVISION","Entrada registrada en Nexo. El envío a inventario requiere revisión. "+error.Message);
        }
        q.CommandText="""
            UPDATE core.ZeusEnvio SET InventarioNativo=1,Estado='PENDIENTE',SnapshotInventario=@J,AprobadoPor=@U,
                Error=NULL,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E AND RecepcionMercanciaId=@R;
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@E,@U,'ZEUS_ENCOLAR_INVENTARIO','inv.RecepcionMercancia',CONVERT(nvarchar(100),@R),@J,'ZEUS');
            """;
        Add(q,"@J",JsonSerializer.Serialize(snapshot));await q.ExecuteNonQueryAsync(ct);
        return new("PENDIENTE","Entrada registrada en Nexo. Envío único a inventario y contabilidad en cola. Consulta Seguimiento.");
    }
    public async Task<ZeusPostingStatus> RetryAutomaticAsync(long company,long receipt,long user,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var result=await EnqueueAutomaticAsync(c,tx,company,receipt,user,ct);await tx.CommitAsync(ct);return result;
    }
    public async Task<ZeusPostingStatus> ReceiptStatusAsync(long company,long receipt,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=Command(c,"SELECT Estado,Error,Fuente,Documento,InventarioNativo,ConsecutivoInventario FROM core.ZeusEnvio WHERE EmpresaId=@E AND RecepcionMercanciaId=@R",company);Add(q,"@R",receipt);
        await using var r=await q.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct))return new("SIN_ENVIO","No hay envío al sistema contable registrado para esta entrada.");
        var prefix=r.GetBoolean(4)?"Envío a inventario":"Contabilización";
        var inventory=r.IsDBNull(5)?"":$" Entrada de inventario: {r.GetDecimal(5):0}.";
        return new(r.GetString(0),r.IsDBNull(1)?$"{prefix}: {r.GetString(0)}.{inventory} Comprobante: {(r.IsDBNull(2)?"":r.GetString(2))} {(r.IsDBNull(3)?"":r.GetString(3))}":r.GetString(1));
    }
    internal async Task<bool> SupplierStillSendingAsync(long company,long supplier,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=Command(c,"SELECT COUNT(*) FROM core.ZeusProveedorEnvio WHERE EmpresaId=@E AND TerceroId=@P AND Estado IN('EN_COLA','ENVIANDO')",company);Add(q,"@P",supplier);
        return Convert.ToInt32(await q.ExecuteScalarAsync(ct))>0;
    }
}
