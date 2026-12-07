using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Zeus;

namespace NexoERP.Api.Purchasing;

public sealed record PurchaseEntryReversalInput(long PeriodoInventarioId,DateOnly FechaContable,string Motivo);
public sealed record PurchaseEntryReversalZeusStatus(string Estado,string Mensaje,string? Fuente=null,string? Documento=null);
public sealed record PurchaseEntryReversalStatus(long DocumentoProveedorId,long? RecepcionMercanciaId,long? ReversionId,
    string Estado,DateOnly? FechaContable,string? Motivo,PurchaseEntryReversalZeusStatus Zeus,string EstadoDocumento,
    string? EstadoEntrada,string? EstadoOriginalZeus,long? CausacionServicioId=null,string? CausacionEstado=null,
    int ComprobantesRevertidos=0,DateOnly? FechaMinimaReversion=null);
public sealed record PurchaseEntryReversalResponse(long ReversionId,long RecepcionMercanciaId,long DocumentoProveedorId,
    string Estado,int Movimientos,bool YaExistia,PurchaseEntryReversalZeusStatus Zeus,
    long? CausacionServicioId=null,string? CausacionEstado=null,int ComprobantesRevertidos=0);
internal sealed record PurchaseEntryReversalJob(long Company,long Document,long Reversal,Guid Key,ZeusSnapshot Snapshot);

public sealed class PurchaseEntryReversalRepository(TenantConnectionFactory connections,ZeusTransport transport)
{
    public async Task<PurchaseEntryReversalStatus?> StatusAsync(long company,long document,CancellationToken ct)
    {
        await using var connection=await connections.OpenAsync(company,false,ct);
        return await ReadStatusAsync(connection,null,company,document,ct);
    }

    public async Task<PurchaseEntryReversalResponse> RequestAsync(long company,long document,PurchaseEntryReversalInput input,long user,CancellationToken ct)
    {
        var reason=input.Motivo?.Trim();
        if(input.PeriodoInventarioId<=0||input.FechaContable==default||reason?.Length is not (>=10 and <=500))
            throw new ArgumentException("Escoge la fecha, el período de inventario y escribe un motivo de 10 a 500 caracteres.");
        await using var connection=await connections.OpenAsync(company,false,ct);
        await using var transaction=(SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var command=ZeusRepository.Command(connection,"""
            SELECT r.RecepcionMercanciaId,d.TerceroId,d.NumeroDocumento,d.TotalPagar
            FROM comp.DocumentoProveedor d WITH(UPDLOCK,HOLDLOCK)
            LEFT JOIN inv.RecepcionMercancia r WITH(UPDLOCK,HOLDLOCK)
                ON r.EmpresaId=d.EmpresaId AND r.DocumentoProveedorId=d.DocumentoProveedorId
            WHERE d.EmpresaId=@E AND d.DocumentoProveedorId=@Document;
            """,company,transaction);
        ZeusRepository.Add(command,"@Document",document);
        long receipt,supplier;string invoice;decimal total;
        await using(var reader=await command.ExecuteReaderAsync(ct))
        {
            if(!await reader.ReadAsync(ct)||reader.IsDBNull(0))
                throw new ArgumentException("El documento no tiene una entrada de mercancía en esta empresa.");
            receipt=reader.GetInt64(0);supplier=reader.GetInt64(1);invoice=reader.GetString(2);total=reader.GetDecimal(3);
        }
        ZeusRepository.Add(command,"@Receipt",receipt);
        command.CommandText="SELECT ReversionEntradaMercanciaId FROM inv.ReversionEntradaMercancia WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND RecepcionMercanciaId=@Receipt";
        var existing=await command.ExecuteScalarAsync(ct);
        string? originalJson=null;
        ZeusSnapshot? reversal=null;
        if(existing is null)
        {
            command.CommandText="""
                SELECT Estado,Clave,Snapshot,Fuente,Documento,InventarioNativo
                FROM core.ZeusEnvio WITH(UPDLOCK,HOLDLOCK)
                WHERE EmpresaId=@E AND RecepcionMercanciaId=@Receipt;
                """;
            string? state=null,source=null,number=null;
            var native=false;
            Guid originalKey=Guid.Empty;
            await using(var reader=await command.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    state=reader.GetString(0);originalKey=reader.GetGuid(1);
                    originalJson=reader.IsDBNull(2)?null:reader.GetString(2);
                    source=reader.IsDBNull(3)?null:reader.GetString(3);
                    number=reader.IsDBNull(4)?null:reader.GetString(4);
                    native=reader.GetBoolean(5);
                }
            }
            if(state is "ENVIANDO" or "INCIERTO")
                throw new ArgumentException("La entrada tiene un envío en curso o incierto en el sistema contable. Concilia el comprobante original antes de revertir.");
            if(state=="CONTABILIZADO")
            {
                if(native)throw new ArgumentException("Esta entrada se contabilizó desde inventario. Su reversión requiere el movimiento de inventario y su comprobante relacionados.");
                ZeusSnapshot? original;
                try{original=originalJson is null?null:JsonSerializer.Deserialize<ZeusSnapshot>(originalJson);}
                catch(JsonException){throw new ArgumentException("El comprobante contable original no conserva datos válidos para su reversión.");}
                if(original is null||original.Origen.RecepcionId!=receipt||source is null||number is null)
                    throw new ArgumentException("La entrada no conserva el comprobante contable original confirmado.");
                ZeusPurchaseEntryReversalPolicy.EnsureFullInvoice(original,receipt,supplier,invoice,total);
                reversal=ZeusPurchaseEntryReversalPolicy.Build(original,originalKey,source,number,input.FechaContable,reason!);
                try{reversal=await transport.CheckPurchaseEntryReversalAsync(company,reversal,ct);}
                catch(SqlException){throw new ArgumentException("No se pudo verificar el comprobante y el saldo exacto de la factura en el sistema contable. La entrada no fue revertida.");}
                catch(InvalidOperationException error){throw new ArgumentException("El comprobante contable original requiere revisión. "+error.Message);}
            }
            else if(state is null or "PENDIENTE" or "REQUIERE_REVISION" or "RECHAZADO" or "CANCELADO")
            {
                command.CommandText="""
                    UPDATE core.ZeusEnvio
                    SET Estado='CANCELADO',Error=N'Envío cancelado al revertir completamente la entrada en Nexo.',
                        ActualizadoEnUtc=SYSUTCDATETIME()
                    WHERE EmpresaId=@E AND RecepcionMercanciaId=@Receipt
                        AND Estado IN('PENDIENTE','REQUIERE_REVISION','RECHAZADO');
                    """;
                await command.ExecuteNonQueryAsync(ct);
            }
            else throw new ArgumentException("Revisa el estado del comprobante original en el sistema contable antes de revertir la entrada.");
        }

        var operation=await ReverseLocalAsync(connection,transaction,company,receipt,input,user,reason!,ct);
        if(!operation.YaExistia)
        {
            command.CommandText="""
                UPDATE inv.ReversionEntradaMercancia
                SET ZeusEstado=@State,ZeusSnapshotOriginal=@Original,ZeusSnapshot=@Snapshot,
                    ZeusActualizadoEnUtc=SYSUTCDATETIME()
                WHERE EmpresaId=@E AND ReversionEntradaMercanciaId=@Reversal;
                """;
            ZeusRepository.Add(command,"@State",reversal is null?"SIN_ENVIO":"PENDIENTE");
            ZeusRepository.Add(command,"@Original",(object?)originalJson??DBNull.Value);
            ZeusRepository.Add(command,"@Snapshot",reversal is null?DBNull.Value:JsonSerializer.Serialize(reversal));
            ZeusRepository.Add(command,"@Reversal",operation.ReversionId);
            await command.ExecuteNonQueryAsync(ct);
        }
        var status=await ReadStatusAsync(connection,transaction,company,document,ct)
            ??throw new InvalidOperationException("La reversión no quedó registrada.");
        await transaction.CommitAsync(ct);
        return operation with {Zeus=status.Zeus,CausacionServicioId=status.CausacionServicioId,
            CausacionEstado=status.CausacionEstado,ComprobantesRevertidos=status.ComprobantesRevertidos};
    }

    private static async Task<PurchaseEntryReversalResponse> ReverseLocalAsync(SqlConnection connection,SqlTransaction transaction,
        long company,long receipt,PurchaseEntryReversalInput input,long user,string reason,CancellationToken ct)
    {
        await using var command=connection.CreateCommand();command.Transaction=transaction;command.CommandTimeout=120;
        command.CommandType=CommandType.StoredProcedure;command.CommandText="inv.usp_RevertirEntradaMercancia";
        command.Parameters.AddWithValue("@EmpresaId",company);
        command.Parameters.AddWithValue("@RecepcionMercanciaId",receipt);
        command.Parameters.AddWithValue("@PeriodoInventarioId",input.PeriodoInventarioId);
        command.Parameters.Add("@FechaContable",SqlDbType.Date).Value=input.FechaContable.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Motivo",SqlDbType.NVarChar,500).Value=reason;
        command.Parameters.AddWithValue("@UsuarioId",user);
        command.Parameters.AddWithValue("@CorrelationId",Guid.NewGuid());
        PurchaseEntryReversalResponse? response=null;
        await using var reader=await command.ExecuteReaderAsync(ct);
        do
        {
            var final=Enumerable.Range(0,reader.FieldCount).Any(index=>reader.GetName(index)=="ReversionEntradaMercanciaId");
            while(await reader.ReadAsync(ct))
            {
                if(final)response=new(Convert.ToInt64(reader["ReversionEntradaMercanciaId"]),Convert.ToInt64(reader["RecepcionMercanciaId"]),
                    Convert.ToInt64(reader["DocumentoProveedorId"]),Convert.ToString(reader["Estado"])!,Convert.ToInt32(reader["Movimientos"]),
                    Convert.ToBoolean(reader["YaExistia"]),new("SIN_ENVIO","Reversión registrada en Nexo."));
            }
        }while(await reader.NextResultAsync(ct));
        return response??throw new InvalidOperationException("La reversión de la entrada no confirmó su resultado.");
    }

    private static async Task<PurchaseEntryReversalStatus?> ReadStatusAsync(SqlConnection connection,SqlTransaction? transaction,
        long company,long document,CancellationToken ct)
    {
        await using var command=ZeusRepository.Command(connection,"""
            SELECT d.DocumentoProveedorId,r.RecepcionMercanciaId,v.ReversionEntradaMercanciaId,v.Estado,v.FechaContable,v.Motivo,
                   v.ZeusEstado,v.ZeusError,v.ZeusFuente,v.ZeusDocumento,d.Estado,r.Estado,j.Estado,
                   c.CausacionServicioId,c.Estado,
                   (SELECT COUNT(*) FROM inv.ReversionEntradaComprobante p
                      WHERE p.EmpresaId=v.EmpresaId AND p.ReversionEntradaMercanciaId=v.ReversionEntradaMercanciaId
                        AND p.ComprobanteReversionId IS NOT NULL),
                   (SELECT MAX(f.FechaContable) FROM(
                      SELECT r.FechaContable WHERE r.Estado='CONTABILIZADA'
                      UNION ALL SELECT cs.FechaContable FROM comp.CausacionServicio cs
                        WHERE cs.EmpresaId=d.EmpresaId AND cs.DocumentoProveedorId=d.DocumentoProveedorId AND cs.Estado='CONTABILIZADA'
                      UNION ALL SELECT cc.FechaContable FROM cont.ComprobanteContable cc
                        WHERE cc.EmpresaId=d.EmpresaId AND(
                          cc.TipoDocumentoOrigen='RECEPCION_MERCANCIA' AND cc.DocumentoOrigenId=r.RecepcionMercanciaId
                          OR cc.TipoDocumentoOrigen='DOCUMENTO_PROVEEDOR' AND cc.DocumentoOrigenId=d.DocumentoProveedorId
                          OR cc.TipoDocumentoOrigen='CAUSACION_SERVICIO' AND EXISTS(
                            SELECT 1 FROM comp.CausacionServicio cs WHERE cs.EmpresaId=d.EmpresaId
                              AND cs.DocumentoProveedorId=d.DocumentoProveedorId AND cs.CausacionServicioId=cc.DocumentoOrigenId))
                    )f)
            FROM comp.DocumentoProveedor d
            LEFT JOIN inv.RecepcionMercancia r ON r.EmpresaId=d.EmpresaId AND r.DocumentoProveedorId=d.DocumentoProveedorId
            LEFT JOIN inv.ReversionEntradaMercancia v ON v.EmpresaId=r.EmpresaId AND v.RecepcionMercanciaId=r.RecepcionMercanciaId
            LEFT JOIN core.ZeusEnvio j ON j.EmpresaId=r.EmpresaId AND j.RecepcionMercanciaId=r.RecepcionMercanciaId
            LEFT JOIN comp.CausacionServicio c ON c.EmpresaId=d.EmpresaId AND c.DocumentoProveedorId=d.DocumentoProveedorId
            WHERE d.EmpresaId=@E AND d.DocumentoProveedorId=@Document;
            """,company,transaction);
        ZeusRepository.Add(command,"@Document",document);
        await using var reader=await command.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct))return null;
        string? Optional(int at)=>reader.IsDBNull(at)?null:reader.GetString(at);
        var state=Optional(6)??"SIN_REVERSIÓN";
        var source=Optional(8);var number=Optional(9);
        var message=state switch{
            "SIN_ENVIO"=>"Entrada revertida en Nexo. El envío original estaba pendiente de confirmación y se canceló sin generar contrasiento.",
            "PENDIENTE"=>"Entrada revertida en Nexo. Contrasiento pendiente de contabilizar.",
            "ENVIANDO"=>"Entrada revertida en Nexo. Enviando el contrasiento al sistema contable.",
            "CONTABILIZADO"=>$"Entrada revertida en Nexo y contabilizada. Comprobante {source} {number}.",
            "SIN_REVERSIÓN"=>"La entrada aún no tiene una reversión registrada.",
            _=>Optional(7)??$"Reversión en Nexo registrada. Contabilización: {state}."
        };
        return new(reader.GetInt64(0),reader.IsDBNull(1)?null:reader.GetInt64(1),reader.IsDBNull(2)?null:reader.GetInt64(2),
            Optional(3)??"SIN_REVERSIÓN",reader.IsDBNull(4)?null:DateOnly.FromDateTime(reader.GetDateTime(4)),Optional(5),
            new(state,message,source,number),reader.GetString(10),Optional(11),Optional(12),
            reader.IsDBNull(13)?null:reader.GetInt64(13),Optional(14),reader.GetInt32(15),
            reader.IsDBNull(16)?null:DateOnly.FromDateTime(reader.GetDateTime(16)));
    }

    public async Task<PurchaseEntryReversalStatus> RetryAsync(long company,long document,long user,CancellationToken ct)
    {
        await using var connection=await connections.OpenAsync(company,false,ct);
        await using var transaction=(SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var command=ZeusRepository.Command(connection,"""
            SELECT ReversionEntradaMercanciaId,OperacionGuid,ZeusSnapshot
            FROM inv.ReversionEntradaMercancia WITH(UPDLOCK,HOLDLOCK)
            WHERE EmpresaId=@E AND DocumentoProveedorId=@Document AND ZeusEstado='RECHAZADO' AND ZeusSnapshot IS NOT NULL;
            """,company,transaction);
        ZeusRepository.Add(command,"@Document",document);
        long reversalId;Guid key;ZeusSnapshot snapshot;
        await using(var reader=await command.ExecuteReaderAsync(ct))
        {
            if(!await reader.ReadAsync(ct))throw new ArgumentException("Solo puede reintentarse una reversión rechazada con comprobante congelado.");
            reversalId=reader.GetInt64(0);key=reader.GetGuid(1);
            try{snapshot=JsonSerializer.Deserialize<ZeusSnapshot>(reader.GetString(2))
                ??throw new ArgumentException("La reversión no conserva un comprobante válido para reintentar.");}
            catch(JsonException){throw new ArgumentException("La reversión no conserva un comprobante válido para reintentar.");}
        }
        // Completar la huella real de envíos antiguos antes de volver a ponerlos en cola.
        // Se conserva la operación original: no se crean otra reversión ni otra clave de envío.
        var prepared=await transport.CheckPurchaseEntryReversalAsync(company,snapshot,ct);
        command.CommandText="""
            UPDATE inv.ReversionEntradaMercancia
            SET ZeusEstado='PENDIENTE',ZeusSnapshot=@Snapshot,ZeusError=NULL,ZeusActualizadoEnUtc=SYSUTCDATETIME()
            WHERE EmpresaId=@E AND ReversionEntradaMercanciaId=@Id AND OperacionGuid=@Key AND ZeusEstado='RECHAZADO';
            IF @@ROWCOUNT<>1 THROW 51993,'La reversión cambió de estado. Consulta el documento antes de reintentar.',1;
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@E,@User,'REINTENTAR_REVERSIÓN_ENTRADA','comp.DocumentoProveedor',CONVERT(nvarchar(100),@Document),
                (SELECT @Key operacionGuid,@Fingerprint huella FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'ZEUS');
            """;
        ZeusRepository.Add(command,"@Id",reversalId);ZeusRepository.Add(command,"@Key",key);
        ZeusRepository.Add(command,"@User",user);ZeusRepository.Add(command,"@Snapshot",JsonSerializer.Serialize(prepared));
        ZeusRepository.Add(command,"@Fingerprint",ZeusRepository.Fingerprint(prepared));
        await command.ExecuteNonQueryAsync(ct);
        var status=await ReadStatusAsync(connection,transaction,company,document,ct)
            ??throw new InvalidOperationException("No se encontró la reversión después de preparar el reintento.");
        await transaction.CommitAsync(ct);
        return status;
    }

    public async Task<PurchaseEntryReversalStatus> ReconcileAsync(long company,long document,CancellationToken ct)
    {
        await using var connection=await connections.OpenAsync(company,false,ct);
        await using var command=ZeusRepository.Command(connection,"""
            SELECT ReversionEntradaMercanciaId,OperacionGuid,ZeusSnapshot
            FROM inv.ReversionEntradaMercancia WHERE EmpresaId=@E AND DocumentoProveedorId=@Document AND ZeusEstado='INCIERTO';
            """,company);
        ZeusRepository.Add(command,"@Document",document);
        PurchaseEntryReversalJob job;
        await using(var reader=await command.ExecuteReaderAsync(ct))
        {
            if(!await reader.ReadAsync(ct)||reader.IsDBNull(2))throw new ArgumentException("La entrada no tiene una reversión incierta para conciliar.");
            job=new(company,document,reader.GetInt64(0),reader.GetGuid(1),JsonSerializer.Deserialize<ZeusSnapshot>(reader.GetString(2))!);
        }
        var result=await transport.ReconcileAsync(company,job.Snapshot,job.Key,ct);
        await FinishAsync(job,result,ct);
        return (await StatusAsync(company,document,ct))!;
    }

    internal async Task<PurchaseEntryReversalJob?> ClaimAsync(CancellationToken ct)
    {
        await using var connection=await connections.OpenAsync(null,true,ct);
        await using var command=connection.CreateCommand();
        command.CommandText="""
            UPDATE inv.ReversionEntradaMercancia SET ZeusEstado='INCIERTO',
                ZeusError=N'Envío interrumpido. Concilia la reversión en el sistema contable antes de reenviar.',ZeusActualizadoEnUtc=SYSUTCDATETIME()
            WHERE ZeusEstado='ENVIANDO' AND ZeusActualizadoEnUtc<DATEADD(minute,-15,SYSUTCDATETIME());
            ;WITH job AS(
                SELECT TOP(1) * FROM inv.ReversionEntradaMercancia WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
                WHERE ZeusEstado='PENDIENTE' AND ZeusSnapshot IS NOT NULL ORDER BY ReversionEntradaMercanciaId
            )
            UPDATE job SET ZeusEstado='ENVIANDO',ZeusIntentos=ZeusIntentos+1,ZeusActualizadoEnUtc=SYSUTCDATETIME()
            OUTPUT inserted.EmpresaId,inserted.DocumentoProveedorId,inserted.ReversionEntradaMercanciaId,inserted.OperacionGuid,inserted.ZeusSnapshot;
            """;
        await using var reader=await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)?new(reader.GetInt64(0),reader.GetInt64(1),reader.GetInt64(2),reader.GetGuid(3),
            JsonSerializer.Deserialize<ZeusSnapshot>(reader.GetString(4))!):null;
    }

    internal async Task FinishAsync(PurchaseEntryReversalJob job,ZeusResult result,CancellationToken ct)
    {
        await using var connection=await connections.OpenAsync(job.Company,false,ct);
        await using var command=ZeusRepository.Command(connection,"""
            SET XACT_ABORT ON; BEGIN TRANSACTION;
            UPDATE inv.ReversionEntradaMercancia SET ZeusEstado=@State,ZeusFuente=@Source,ZeusDocumento=@Number,
                ZeusError=@Error,ZeusActualizadoEnUtc=SYSUTCDATETIME()
            WHERE EmpresaId=@E AND ReversionEntradaMercanciaId=@Id AND OperacionGuid=@Key AND ZeusEstado IN('ENVIANDO','INCIERTO');
            IF @@ROWCOUNT=1
              INSERT audit.Evento(EmpresaId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
              VALUES(@E,'ZEUS_REVERSIÓN_ENTRADA','inv.ReversionEntradaMercancia',CONVERT(nvarchar(100),@Id),
                (SELECT @State estado,@Source fuente,@Number documento,@Error error FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'ZEUS');
            COMMIT;
            """,job.Company);
        ZeusRepository.Add(command,"@Id",job.Reversal);ZeusRepository.Add(command,"@Key",job.Key);
        ZeusRepository.Add(command,"@State",result.Estado);ZeusRepository.Add(command,"@Source",(object?)result.Fuente??DBNull.Value);
        ZeusRepository.Add(command,"@Number",(object?)result.Documento??DBNull.Value);
        var error=result.Error;ZeusRepository.Add(command,"@Error",error is null?DBNull.Value:error[..Math.Min(error.Length,2000)]);
        await command.ExecuteNonQueryAsync(ct);
    }
}
