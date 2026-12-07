using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;
using NexoERP.Api.Sales;

namespace NexoERP.Api.Security;

public sealed record CompanyMasterRow(long Id,string Codigo,string Nit,string? DigitoVerificacion,string RazonSocial,string MonedaFuncional,string ZonaHoraria,string MarcoContable,bool Activa,string Version,decimal MaxDescuentoVentaPct,string OrdenCobroCartera,decimal MoraMensualPct,CompanyInvoiceFormat? FormatoFactura=null);
public sealed record EditCompanyRequest(string Codigo,string Nit,string? DigitoVerificacion,string RazonSocial,string Version,NexoERP.Api.Zeus.ZeusConnectionInput? Zeus=null,decimal MaxDescuentoVentaPct=0,string? OrdenCobroCartera=null,decimal? MoraMensualPct=null,CompanyInvoiceFormat? FormatoFactura=null);
public sealed class CompanyMasterRepository(TenantConnectionFactory connections,AuthRepository auth,NexoERP.Api.Zeus.ZeusConnectionStore? zeusConnections=null)
{
    public static void Validate(string? code,string? nit,string? dv,string? name)
    {
        if(string.IsNullOrWhiteSpace(code)||code.Trim().Length>20||code.Any(char.IsControl)||string.IsNullOrWhiteSpace(nit)||nit.Trim().Length>20||nit.Any(char.IsControl)||string.IsNullOrWhiteSpace(name)||name.Trim().Length>200||name.Any(char.IsControl))
            throw new ArgumentException("Código, NIT y razón social son obligatorios (máximo 20, 20 y 200 caracteres).");
        if(!string.IsNullOrWhiteSpace(dv)&&(dv.Trim().Length!=1||!char.IsAsciiDigit(dv.Trim()[0])))throw new ArgumentException("El dígito de verificación debe ser un solo número.");
    }
    public async Task<List<CompanyMasterRow>> ListAsync(long actor,CancellationToken ct)
    {
        if(!await auth.IsSuperAdministratorAsync(actor,ct))throw new UnauthorizedAccessException();
        await using var c=await connections.OpenAsync(null,true,ct);await using var q=c.CreateCommand();
        q.CommandText="SELECT EmpresaId,Codigo,Nit,DigitoVerificacion,RazonSocial,MonedaFuncional,ZonaHoraria,MarcoContable,Activa,RowVersion,MaxDescuentoVentaPct,OrdenCobroCartera,MoraMensualPct,FormatoFacturaJson FROM core.Empresa ORDER BY RazonSocial";
        await using var r=await q.ExecuteReaderAsync(ct);var rows=new List<CompanyMasterRow>();
        while(await r.ReadAsync(ct))rows.Add(new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.IsDBNull(3)?null:r.GetString(3),r.GetString(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetBoolean(8),Convert.ToBase64String((byte[])r[9]),r.GetDecimal(10),r.GetString(11),r.GetDecimal(12),CompanyInvoiceFormat.Read(r.IsDBNull(13)?null:r.GetString(13))));
        return rows;
    }
    public async Task UpdateAsync(long actor,long id,EditCompanyRequest input,CancellationToken ct)
    {
        if(!await auth.IsSuperAdministratorAsync(actor,ct))throw new UnauthorizedAccessException();
        Validate(input.Codigo,input.Nit,input.DigitoVerificacion,input.RazonSocial);
        var invoiceFormat=input.FormatoFactura?.Normalize();
        if(input.MaxDescuentoVentaPct is <0 or >100)throw new ArgumentException("El descuento libre debe estar entre 0 y 100 %.");
        if(input.MoraMensualPct is <0 or >100 || input.MoraMensualPct.HasValue&&decimal.Round(input.MoraMensualPct.Value,4)!=input.MoraMensualPct.Value)
            throw new ArgumentException("La tasa mensual de mora debe estar entre 0 y 100 %, con máximo cuatro decimales.");
        if(input.OrdenCobroCartera is not null&&input.OrdenCobroCartera is not(CustomerPaymentPolicy.PerInvoice or CustomerPaymentPolicy.OldestAcrossInvoices))
            throw new ArgumentException("Selecciona un orden de cobro válido para la empresa.");
        byte[] version;
        try{version=Convert.FromBase64String(input.Version??"");}catch(FormatException){throw new ArgumentException("Versión de empresa inválida. Actualiza el listado.");}
        if(version.Length!=8)throw new ArgumentException("Actualiza el listado antes de editar la empresa.");
        await using var c=await connections.OpenAsync(null,true,ct);await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);await using var q=c.CreateCommand();q.Transaction=tx;
        q.CommandText="""
            IF NOT EXISTS(SELECT 1 FROM core.Empresa WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@Id AND RowVersion=@Version)
                THROW 52040,'La empresa cambio o no existe. Actualiza el listado antes de guardar.',1;
            DECLARE @Antes nvarchar(max)=(SELECT Codigo,Nit,DigitoVerificacion,RazonSocial,MaxDescuentoVentaPct,OrdenCobroCartera,MoraMensualPct,JSON_QUERY(FormatoFacturaJson) FormatoFactura FROM core.Empresa WHERE EmpresaId=@Id FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
            UPDATE core.Empresa SET Codigo=@Codigo,Nit=@Nit,DigitoVerificacion=@Dv,RazonSocial=@Nombre,MaxDescuentoVentaPct=@Discount,
                OrdenCobroCartera=COALESCE(@OrdenCobro,OrdenCobroCartera),MoraMensualPct=COALESCE(@Mora,MoraMensualPct),
                FormatoFacturaJson=COALESCE(@FormatoFactura,FormatoFacturaJson) WHERE EmpresaId=@Id;
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@Id,@Actor,'EMPRESA_ACTUALIZADA','core.Empresa',CONVERT(nvarchar(100),@Id),(SELECT JSON_QUERY(@Antes) anterior,JSON_QUERY(@Json) nuevo FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'SEGURIDAD');
            """;
        q.Parameters.AddWithValue("@Id",id);q.Parameters.AddWithValue("@Actor",actor);q.Parameters.Add("@Version",SqlDbType.Binary,8).Value=version;
        q.Parameters.AddWithValue("@Codigo",input.Codigo.Trim().ToUpperInvariant());q.Parameters.AddWithValue("@Nit",input.Nit.Trim());q.Parameters.AddWithValue("@Nombre",input.RazonSocial.Trim());
        q.Parameters.Add(new SqlParameter("@Discount",SqlDbType.Decimal){Precision=5,Scale=2,Value=input.MaxDescuentoVentaPct});
        q.Parameters.Add("@OrdenCobro",SqlDbType.VarChar,24).Value=(object?)input.OrdenCobroCartera??DBNull.Value;
        q.Parameters.Add(new SqlParameter("@Mora",SqlDbType.Decimal){Precision=7,Scale=4,Value=(object?)input.MoraMensualPct??DBNull.Value});
        q.Parameters.Add("@Dv",SqlDbType.Char,1).Value=(object?)NitVerification.Calculate(input.Nit)??DBNull.Value;
        q.Parameters.Add("@FormatoFactura",SqlDbType.NVarChar,-1).Value=(object?)invoiceFormat?.ToJson()??DBNull.Value;
        q.Parameters.AddWithValue("@Json",JsonSerializer.Serialize(new{input.Codigo,input.Nit,input.DigitoVerificacion,input.RazonSocial,input.MaxDescuentoVentaPct,input.OrdenCobroCartera,input.MoraMensualPct,FormatoFactura=invoiceFormat}));await q.ExecuteNonQueryAsync(ct);
        if(input.Zeus is not null)await (zeusConnections??throw new ArgumentException("Servicio de conexión contable no disponible.")).SaveAsync(c,tx,id,actor,input.Zeus,ct);
        await tx.CommitAsync(ct);
    }
}
public static class CompanyMasterModule
{
    public static void MapCompanyMaster(this WebApplication app)
    {
        var group=app.MapGroup("/api/v1/admin/companies");
        group.AddEndpointFilter(async(context,next)=>{
            try{return await next(context);}
            catch(UnauthorizedAccessException){return Results.Forbid();}
            catch(ArgumentException e){return Results.BadRequest(new{error=e.Message});}
            catch(SqlException e) when(e.Number is 52040 or 52041){return Results.Conflict(new{error=e.Message});}
            catch(SqlException e) when(e.Number is 2601 or 2627){return Results.Conflict(new{error="Ya existe una empresa con ese código."});}
        });
        group.MapGet("",async(HttpContext http,TenantConnectionFactory c,AuthRepository auth,CancellationToken ct)=>Results.Ok(await new CompanyMasterRepository(c,auth).ListAsync(Convert.ToInt64(http.Items["UsuarioId"]),ct))).RequireSuperAdministrator();
        group.MapPut("/{id:long}",async(long id,EditCompanyRequest input,HttpContext http,TenantConnectionFactory c,AuthRepository auth,NexoERP.Api.Zeus.ZeusConnectionStore zeus,CancellationToken ct)=>{await new CompanyMasterRepository(c,auth,zeus).UpdateAsync(Convert.ToInt64(http.Items["UsuarioId"]),id,input,ct);return Results.NoContent();}).RequireSuperAdministrator();
        group.MapGet("/{id:long}/zeus-connection",async(long id,NexoERP.Api.Zeus.ZeusConnectionStore store,CancellationToken ct)=>Results.Ok(await store.GetAsync(id,ct))).RequireSuperAdministrator();
        group.MapPost("/{id:long}/zeus-connection/test",async(long id,string? destino,NexoERP.Api.Zeus.ZeusConnectionInput input,NexoERP.Api.Zeus.ZeusConnectionStore store,CancellationToken ct)=>{
            if(destino is not (null or "contabilidad" or "inventario"))throw new ArgumentException("Selecciona contabilidad o inventario para la prueba de conexión.");
            var inventory=destino=="inventario";
            try{return Results.Ok(await store.TestAsync(id,input,ct,inventory));}
            catch(SqlException){return Results.Json(new{error=$"No se pudo abrir la conexión de {(inventory?"inventario":"contabilidad")}. Revisa servidor, base, credenciales, certificado y permisos SQL."},statusCode:502);}
        }).RequireSuperAdministrator();
    }
}
