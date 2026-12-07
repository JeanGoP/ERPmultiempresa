using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Zeus;

public sealed record ZeusConnectionInput(string Servidor,string BaseDatos,string UsuarioSql,string? Password,
    string UsuarioContable,bool ConfiarCertificado=false,int Version=0,int VersionConfiguracion=0,string? BaseDatosInventario=null);
public sealed record ZeusConnectionInfo(string Servidor,string BaseDatos,string UsuarioSql,string UsuarioContable,
    bool TienePassword,bool ConfiarCertificado,int Version,int VersionConfiguracion,string Origen,string? BaseDatosInventario=null);

public sealed class ZeusConnectionStore(TenantConnectionFactory connections,IConfiguration configuration,IDataProtectionProvider protection)
{
    private IDataProtector Protector(long company)=>protection.CreateProtector("Zeus.Password.v1",company.ToString(System.Globalization.CultureInfo.InvariantCulture));
    public string Protect(long company,string password)=>Protector(company).Protect(password);
    public string Unprotect(long company,string encrypted)
    {
        try{return Protector(company).Unprotect(encrypted);}
        catch(CryptographicException){throw new ArgumentException("No se puede descifrar la conexión contable. Restaura las claves del backend o vuelve a guardar la contraseña en Empresas.");}
    }
    private SqlConnectionStringBuilder? Legacy(long company)
    {
        var text=configuration[$"Zeus:Companies:{company}:ConnectionString"];
        if(string.IsNullOrWhiteSpace(text))return null;
        try{return new(text);}catch(ArgumentException){throw new ArgumentException("La conexión contable privada tiene un formato inválido.");}
    }
    public static void Validate(ZeusConnectionInput input)
    {
        static void Text(string? s,int max){if(string.IsNullOrWhiteSpace(s)||s.Length>max||s.Any(char.IsControl))throw new ArgumentException("Completa servidor, base, usuario SQL y usuario contable con valores válidos.");}
        Text(input.Servidor,150);Text(input.BaseDatos,128);Text(input.UsuarioSql,128);Text(input.UsuarioContable,20);
        if(input.BaseDatosInventario is { } inventory && (inventory.Length>128||inventory.Any(char.IsControl)))
            throw new ArgumentException("Ingresa un nombre válido para la base de datos de inventario.");
        if(input.Password?.Length>1024||input.Version<0||input.VersionConfiguracion<0)throw new ArgumentException("Datos de conexión contable inválidos.");
    }
    private static SqlConnectionStringBuilder Builder(string server,string database,string user,string password,bool trust)=>new()
    {DataSource=server,InitialCatalog=database,UserID=user,Password=password,Encrypt=true,TrustServerCertificate=trust,ConnectTimeout=15,Enlist=false,ApplicationName="NexoERP.Zeus",PersistSecurityInfo=false};
    public Task<string?> ResolveAsync(long company,CancellationToken ct)
        => ResolveDatabaseAsync(company,false,ct);

    public Task<string?> ResolveInventoryAsync(long company,CancellationToken ct)
        => ResolveDatabaseAsync(company,true,ct);

    internal async Task<(string ConnectionString, string? TemplateCode, string? TemplatePresentation)> ResolveInventoryArticleDestinationAsync(
        long company, SqlConnection local, SqlTransaction transaction, CancellationToken ct)
    {
        await using var command=ZeusRepository.Command(local,"""
            SELECT z.Servidor,z.BaseDatosInventario,z.UsuarioSql,z.PasswordProtegido,z.ConfiarCertificado,
                JSON_VALUE(s.Configuracion,'$.PlantillaArticuloInventario'),
                JSON_VALUE(s.Configuracion,'$.PresentacionPlantillaArticuloInventario')
            FROM core.ZeusConexion z WITH(HOLDLOCK)
            LEFT JOIN core.ZeusConfiguracion s WITH(HOLDLOCK) ON s.EmpresaId=z.EmpresaId
            WHERE z.EmpresaId=@E;
            """,company,transaction);
        await using var reader=await command.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct)||reader.IsDBNull(1)||string.IsNullOrWhiteSpace(reader.GetString(1)))
            throw new ArgumentException("Configura la base de inventario de esta empresa en Empresas → Conexiones SQL antes de crear artículos.");

        var destination=Builder(reader.GetString(0),reader.GetString(1),reader.GetString(2),Unprotect(company,reader.GetString(3)),reader.GetBoolean(4));
        return (destination.ConnectionString,Text(5),Text(6));

        string? Text(int index)=>reader.IsDBNull(index)?null:reader.GetString(index).Trim();
    }

    private async Task<string?> ResolveDatabaseAsync(long company,bool inventory,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        var databaseColumn=inventory?"BaseDatosInventario":"BaseDatos";
        await using var q=ZeusRepository.Command(c,$"SELECT Servidor,{databaseColumn},UsuarioSql,PasswordProtegido,ConfiarCertificado FROM core.ZeusConexion WHERE EmpresaId=@E",company);
        await using var r=await q.ExecuteReaderAsync(ct);
        if(await r.ReadAsync(ct))
        {
            if(r.IsDBNull(1)||string.IsNullOrWhiteSpace(r.GetString(1)))return null;
            var destination=Builder(r.GetString(0),r.GetString(1),r.GetString(2),Unprotect(company,r.GetString(3)),r.GetBoolean(4));
            if(inventory)destination.ApplicationIntent=ApplicationIntent.ReadOnly;
            return destination.ConnectionString;
        }
        return inventory?null:Legacy(company)?.ConnectionString;
    }
    public async Task<ZeusConnectionInfo> GetAsync(long company,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=ZeusRepository.Command(c,"""
            SELECT z.Servidor,z.BaseDatos,z.UsuarioSql,z.ConfiarCertificado,z.Version,
              ISNULL(s.Version,0),JSON_VALUE(s.Configuracion,'$.UsuarioZeus'),
              JSON_VALUE(s.Configuracion,'$.ServidorEsperado'),JSON_VALUE(s.Configuracion,'$.BaseEsperada'),
              JSON_VALUE(s.Configuracion,'$.UsuarioSql'),z.BaseDatosInventario
            FROM core.Empresa e LEFT JOIN core.ZeusConexion z ON z.EmpresaId=e.EmpresaId
            LEFT JOIN core.ZeusConfiguracion s ON s.EmpresaId=e.EmpresaId WHERE e.EmpresaId=@E
            """,company);
        await using var r=await q.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct))throw new ArgumentException("La empresa no existe.");
        var accounting=r.IsDBNull(6)?"":r.GetString(6);var configVersion=r.GetInt32(5);
        if(!r.IsDBNull(0))return new(r.GetString(0),r.GetString(1),r.GetString(2),accounting,true,r.GetBoolean(3),r.GetInt32(4),configVersion,"MAESTRO",r.IsDBNull(10)?null:r.GetString(10));
        var legacy=Legacy(company);
        if(legacy is not null)
            return new(legacy.DataSource,legacy.InitialCatalog,legacy.UserID,accounting,!string.IsNullOrEmpty(legacy.Password),legacy.TrustServerCertificate,0,configVersion,"SERVIDOR");
        var expectedServer=r.IsDBNull(7)?"":r.GetString(7);
        var expectedDatabase=r.IsDBNull(8)?"":r.GetString(8);
        var expectedUser=r.IsDBNull(9)?"":r.GetString(9);
        return new(expectedServer,expectedDatabase,expectedUser,accounting,false,false,0,configVersion,
            string.IsNullOrEmpty(expectedServer)?"SIN_CONFIGURAR":"PENDIENTE_CREDENCIALES");
    }
    public async Task SaveAsync(SqlConnection c,SqlTransaction tx,long company,long actor,ZeusConnectionInput input,CancellationToken ct)
    {
        Validate(input);
        await using var q=ZeusRepository.Command(c,"SELECT Version,Configuracion FROM core.ZeusConfiguracion WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E",company,tx);
        ZeusSettings? settings=null;int configVersion=0;
        await using(var r=await q.ExecuteReaderAsync(ct)){if(await r.ReadAsync(ct)){configVersion=r.GetInt32(0);settings=JsonSerializer.Deserialize<ZeusSettings>(r.GetString(1));}}
        if(configVersion!=input.VersionConfiguracion)throw new ArgumentException("La configuración contable cambió. Cierra y vuelve a editar la empresa.");
        q.CommandText="SELECT Servidor,BaseDatos,UsuarioSql,PasswordProtegido,Version,BaseDatosInventario,ConfiarCertificado FROM core.ZeusConexion WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E";
        string? encrypted=null;string? oldServer=null,oldDatabase=null,oldUser=null,oldInventory=null;int version=0;bool oldTrust=false;
        await using(var r=await q.ExecuteReaderAsync(ct))
        {
            if(await r.ReadAsync(ct))
            {
                oldServer=r.GetString(0);oldDatabase=r.GetString(1);oldUser=r.GetString(2);encrypted=r.GetString(3);version=r.GetInt32(4);
                oldInventory=r.IsDBNull(5)?null:r.GetString(5);oldTrust=r.GetBoolean(6);
            }
        }
        if(version!=input.Version)throw new ArgumentException("La conexión contable cambió. Cierra y vuelve a editar la empresa.");
        // Una versión anterior puede omitir el campo. Una cadena vacía quita la base de inventario.
        var inventory=input.BaseDatosInventario is null?oldInventory:input.BaseDatosInventario.Trim();
        if(inventory=="")inventory=null;
        var server=input.Servidor.Trim();var database=input.BaseDatos.Trim();var user=input.UsuarioSql.Trim();var accounting=input.UsuarioContable.Trim();
        q.Parameters.Add("@I",SqlDbType.NVarChar,128).Value=(object?)inventory??DBNull.Value;
        q.Parameters.AddWithValue("@U",actor);

        // Editar solo el catálogo de inventario no cambia el destino ni la cola de contabilización.
        if(input.BaseDatosInventario is not null&&encrypted is not null&&string.IsNullOrEmpty(input.Password)
            &&oldServer==server&&oldDatabase==database&&oldUser==user&&oldTrust==input.ConfiarCertificado&&settings?.UsuarioZeus==accounting)
        {
            if(inventory==oldInventory)return;
            q.CommandText="""
                UPDATE core.ZeusConexion SET BaseDatosInventario=@I,Version=Version+1,ActualizadoPor=@U,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E;
                INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,AplicacionOrigen)
                  VALUES(@E,@U,'ZEUS_BASE_INVENTARIO_GUARDADA','core.ZeusConexion',CONVERT(nvarchar(100),@E),'SEGURIDAD');
                """;
            await q.ExecuteNonQueryAsync(ct);
            return;
        }
        var legacy=encrypted is null?Legacy(company):null;
        oldServer??=legacy?.DataSource;oldDatabase??=legacy?.InitialCatalog;oldUser??=legacy?.UserID;
        if(string.IsNullOrEmpty(input.Password))
        {
            if(!string.Equals(oldServer,server,StringComparison.OrdinalIgnoreCase)||!string.Equals(oldDatabase,database,StringComparison.OrdinalIgnoreCase)||!string.Equals(oldUser,user,StringComparison.Ordinal))
                throw new ArgumentException("Escribe la contraseña al cambiar servidor, base o usuario SQL.");
            if(encrypted is null){if(string.IsNullOrEmpty(legacy?.Password))throw new ArgumentException("Escribe la contraseña SQL de la conexión contable.");encrypted=Protect(company,legacy.Password);}
        }
        else encrypted=Protect(company,input.Password);
        q.CommandText="""
            IF EXISTS(SELECT 1 FROM core.ZeusEnvio WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND Estado IN('PENDIENTE','ENVIANDO','INCIERTO'))
              OR EXISTS(SELECT 1 FROM cxp.Egreso WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND ZeusEstado IN('PENDIENTE','ENVIANDO','INCIERTO'))
              OR EXISTS(SELECT 1 FROM core.ZeusProveedorEnvio WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND Estado IN('EN_COLA','ENVIANDO','INCIERTO'))
              THROW 52041,'Resuelve los envíos contables pendientes o inciertos antes de cambiar la conexión.',1;
            """;
        await q.ExecuteNonQueryAsync(ct);
        settings??=new(false,"","","","","","","",[],[]);
        var destinationChanged=settings.ServidorEsperado!=server||settings.BaseEsperada!=database;
        settings=settings with{ServidorEsperado=server,BaseEsperada=database,UsuarioZeus=accounting,Habilitado=destinationChanged?false:settings.Habilitado};
        q.CommandText="""
            IF EXISTS(SELECT 1 FROM core.ZeusConexion WHERE EmpresaId=@E)
              UPDATE core.ZeusConexion SET Servidor=@S,BaseDatos=@B,BaseDatosInventario=@I,UsuarioSql=@L,PasswordProtegido=@P,ConfiarCertificado=@T,Version=Version+1,ActualizadoPor=@U,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E;
            ELSE INSERT core.ZeusConexion(EmpresaId,Servidor,BaseDatos,BaseDatosInventario,UsuarioSql,PasswordProtegido,ConfiarCertificado,ActualizadoPor) VALUES(@E,@S,@B,@I,@L,@P,@T,@U);
            IF EXISTS(SELECT 1 FROM core.ZeusConfiguracion WHERE EmpresaId=@E)
              UPDATE core.ZeusConfiguracion SET Configuracion=@J,Version=Version+1,ActualizadoPor=@U,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E;
            ELSE INSERT core.ZeusConfiguracion(EmpresaId,Configuracion,ActualizadoPor) VALUES(@E,@J,@U);
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,AplicacionOrigen)
              VALUES(@E,@U,'ZEUS_CONEXION_GUARDADA','core.ZeusConexion',CONVERT(nvarchar(100),@E),'SEGURIDAD');
            """;
        q.Parameters.AddWithValue("@S",server);q.Parameters.AddWithValue("@B",database);q.Parameters.AddWithValue("@L",user);
        q.Parameters.AddWithValue("@P",encrypted!);q.Parameters.AddWithValue("@T",input.ConfiarCertificado);q.Parameters.AddWithValue("@J",JsonSerializer.Serialize(settings));
        await q.ExecuteNonQueryAsync(ct);
    }
    // Solo lectura. No ejecuta procedimientos de contabilización ni crea terceros.
    public async Task<object> TestAsync(long company,ZeusConnectionInput input,CancellationToken ct,bool inventory=false)
    {
        Validate(input);
        var server=input.Servidor.Trim();var database=input.BaseDatos.Trim();var user=input.UsuarioSql.Trim();
        var target=inventory?input.BaseDatosInventario?.Trim():database;
        if(string.IsNullOrEmpty(target))throw new ArgumentException("Ingresa la base de datos de inventario para probar la conexión.");
        var password=input.Password;
        if(string.IsNullOrEmpty(password))
        {
            var saved=await ResolveAsync(company,ct);
            if(saved is null)throw new ArgumentException("Escribe la contraseña para probar la conexión.");
            var b=new SqlConnectionStringBuilder(saved);
            if(b.DataSource!=server||b.InitialCatalog!=database||b.UserID!=user)throw new ArgumentException("Escribe la contraseña para probar el nuevo destino.");
            password=b.Password;
        }
        var destination=Builder(server,target,user,password,input.ConfiarCertificado);
        if(inventory)destination.ApplicationIntent=ApplicationIntent.ReadOnly;
        await using var c=new SqlConnection(destination.ConnectionString);
        await c.OpenAsync(ct);
        if(inventory)
        {
            var catalog=await ProbeInventoryAsync(c,ct);
            destination.ApplicationIntent=ApplicationIntent.ReadWrite;
            var articleCreation=await CanCreateInventoryArticleAsync(destination.ConnectionString,ct);
            return new{conectado=true,baseDatos=catalog.BaseDatos,catalogoDisponible=catalog.CatalogoDisponible,
                bodegasDisponibles=catalog.BodegasDisponibles,altaArticuloDisponible=articleCreation};
        }
        await using var q=c.CreateCommand();q.CommandTimeout=15;
        q.CommandText="SELECT DB_NAME(),IIF(OBJECT_ID('dbo.spWSG_Contabilidad','P') IS NOT NULL AND OBJECT_ID('dbo.DOCUMENT','U') IS NOT NULL AND OBJECT_ID('dbo.TRANSAC','U') IS NOT NULL,1,0)";
        await using var r=await q.ExecuteReaderAsync(ct);await r.ReadAsync(ct);
        return new{conectado=true,baseDatos=r.GetString(0),contratoDisponible=r.GetInt32(1)==1};
    }

    internal static async Task<(string BaseDatos,bool CatalogoDisponible,bool BodegasDisponibles)> ProbeInventoryAsync(SqlConnection connection,CancellationToken ct)
    {
        await using var command=connection.CreateCommand();
        command.CommandTimeout=15;
        command.CommandText="""
            SELECT DB_NAME(),
                CONVERT(bit,CASE WHEN OBJECT_ID(N'dbo.Articulo','U') IS NOT NULL
                    AND HAS_PERMS_BY_NAME(N'dbo.Articulo','OBJECT','SELECT')=1 THEN 1 ELSE 0 END),
                CONVERT(bit,CASE WHEN OBJECT_ID(N'dbo.Bodega','U') IS NOT NULL
                    AND HAS_PERMS_BY_NAME(N'dbo.Bodega','OBJECT','SELECT')=1 THEN 1 ELSE 0 END);
            """;
        await using var reader=await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return (reader.GetString(0),reader.GetBoolean(1),reader.GetBoolean(2));
    }

    private static async Task<bool> CanCreateInventoryArticleAsync(string connectionString,CancellationToken ct)
    {
        try
        {
            await using var connection=new SqlConnection(connectionString);
            await connection.OpenAsync(ct);
            await using var command=connection.CreateCommand();
            command.CommandTimeout=6;
            command.CommandText="""
                SELECT CONVERT(bit,CASE WHEN DATABASEPROPERTYEX(DB_NAME(),'Updateability')='READ_WRITE'
                    AND HAS_PERMS_BY_NAME(N'dbo.Articulo','OBJECT','SELECT')=1
                    AND HAS_PERMS_BY_NAME(N'dbo.SpWSG_Articulo','OBJECT','EXECUTE')=1 THEN 1 ELSE 0 END);
                """;
            return (bool)(await command.ExecuteScalarAsync(ct))!;
        }
        catch(SqlException) { return false; }
    }
}
