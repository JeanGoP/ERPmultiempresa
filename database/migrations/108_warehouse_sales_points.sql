SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
GO
-- SucursalId conserva las FK de los documentos y la clave de las reglas antiguas.
-- La identidad visible y la disponibilidad proceden exclusivamente de la bodega.
CREATE OR ALTER VIEW inv.vPuntoVentaBodega AS
SELECT b.EmpresaId,b.SucursalId,b.BodegaId,b.CodigoInventarioExterno COLLATE DATABASE_DEFAULT Codigo,b.Nombre,
       CONVERT(bit,CASE WHEN b.Activa=1 AND s.Activa=1 AND z.EmpresaId IS NOT NULL THEN 1 ELSE 0 END) Activa
FROM inv.Bodega b
JOIN core.Sucursal s ON s.EmpresaId=b.EmpresaId AND s.SucursalId=b.SucursalId
LEFT JOIN core.ZeusConexion z ON z.EmpresaId=b.EmpresaId AND z.Servidor=b.ServidorInventarioExterno
    AND z.BaseDatosInventario=b.BaseInventarioExterno
WHERE b.CodigoInventarioExterno IS NOT NULL;
GO
CREATE OR ALTER PROCEDURE inv.usp_SincronizarPuntosBodega
    @EmpresaId bigint, @UsuarioId bigint, @Servidor nvarchar(150), @Base nvarchar(128),
    @BodegasJson nvarchar(max)=NULL, @Completo bit=0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    IF NOT EXISTS(SELECT 1 FROM core.ZeusConexion WITH(UPDLOCK,HOLDLOCK)
        WHERE EmpresaId=@EmpresaId AND Servidor=@Servidor AND BaseDatosInventario=@Base)
        THROW 52160,'Cambió la conexión de inventario. Vuelve a consultar las bodegas.',1;

    DECLARE @Cambios table(Id bigint,Codigo nvarchar(30),Activa bit);
    IF @BodegasJson IS NOT NULL
    BEGIN
        DECLARE @Catalogo table(Codigo nvarchar(30) COLLATE Latin1_General_100_CI_AS PRIMARY KEY,
            Nombre nvarchar(120) NOT NULL,Activa bit NOT NULL,CodigoLocal nvarchar(30));
        INSERT @Catalogo(Codigo,Nombre,Activa,CodigoLocal)
        SELECT Codigo,Nombre,Activa,Codigo FROM OPENJSON(@BodegasJson)
            WITH(Codigo nvarchar(max),Nombre nvarchar(max),Activa bit);
        IF EXISTS(SELECT 1 FROM @Catalogo WHERE LEN(Codigo)=0 OR LEN(Nombre)=0)
            THROW 52160,'Hay una bodega sin código o nombre en el catálogo de inventario.',1;

        UPDATE b SET Nombre=COALESCE(c.Nombre,b.Nombre),Activa=ISNULL(c.Activa,0)
        OUTPUT inserted.BodegaId,inserted.CodigoInventarioExterno,inserted.Activa INTO @Cambios
        FROM inv.Bodega b LEFT JOIN @Catalogo c ON c.Codigo=b.CodigoInventarioExterno
        WHERE b.EmpresaId=@EmpresaId AND b.ServidorInventarioExterno=@Servidor AND b.BaseInventarioExterno=@Base
            AND (c.Codigo IS NOT NULL OR @Completo=1)
            AND (b.Activa<>ISNULL(c.Activa,0) OR b.Nombre COLLATE Latin1_General_100_BIN2<>c.Nombre);

        -- Un mismo código local no identifica otra conexión ni una bodega manual.
        UPDATE c SET CodigoLocal=CONCAT(N'EXT-',LEFT(CONVERT(varchar(64),HASHBYTES('SHA2_256',CONVERT(varchar(max),
            CONCAT(UPPER(@Servidor),NCHAR(10),UPPER(@Base),NCHAR(10),UPPER(c.Codigo))
            COLLATE Latin1_General_100_CI_AS_SC_UTF8)),2),26))
        FROM @Catalogo c WHERE EXISTS(SELECT 1 FROM inv.Bodega b WITH(UPDLOCK,HOLDLOCK)
            WHERE b.EmpresaId=@EmpresaId AND b.Codigo=c.Codigo COLLATE DATABASE_DEFAULT);
        INSERT inv.Bodega(EmpresaId,Codigo,Nombre,ServidorInventarioExterno,BaseInventarioExterno,CodigoInventarioExterno)
        OUTPUT inserted.BodegaId,inserted.CodigoInventarioExterno,inserted.Activa INTO @Cambios
        SELECT @EmpresaId,c.CodigoLocal,c.Nombre,@Servidor,@Base,c.Codigo FROM @Catalogo c
        WHERE c.Activa=1 AND NOT EXISTS(SELECT 1 FROM inv.Bodega b WITH(UPDLOCK,HOLDLOCK)
            WHERE b.EmpresaId=@EmpresaId AND b.ServidorInventarioExterno=@Servidor
            AND b.BaseInventarioExterno=@Base AND b.CodigoInventarioExterno=c.Codigo);
        INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,DocumentoNumero,ValoresPosteriores,AplicacionOrigen)
        SELECT @EmpresaId,@UsuarioId,'SINCRONIZAR_BODEGA','inv.Bodega',CONVERT(nvarchar(100),Id),Codigo,
            (SELECT c.Activa activa FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'INVENTARIO' FROM @Cambios c;
    END;

    -- Una clave distinta y estable por bodega. No se modifican documentos ni saldos.
    DECLARE @Bodega bigint,@Anterior bigint,@Punto bigint,@Codigo nvarchar(30),@Nombre nvarchar(120),
            @Alias nvarchar(20),@Etiqueta nvarchar(80),@Json nvarchar(max),@Original nvarchar(max);
    SELECT @Json=Configuracion,@Original=Configuracion FROM core.ZeusConfiguracion WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@EmpresaId;
    DECLARE @PuntosCambiaron bit=0;
    DECLARE pendientes CURSOR LOCAL FAST_FORWARD FOR
        SELECT BodegaId,SucursalId,CodigoInventarioExterno,Nombre FROM (
            SELECT b.*,s.Activa PuntoActivo,ROW_NUMBER() OVER(PARTITION BY b.SucursalId ORDER BY b.BodegaId) Orden
            FROM inv.Bodega b WITH(UPDLOCK,HOLDLOCK)
            LEFT JOIN core.Sucursal s ON s.EmpresaId=b.EmpresaId AND s.SucursalId=b.SucursalId
            WHERE b.EmpresaId=@EmpresaId AND b.CodigoInventarioExterno IS NOT NULL
        ) x WHERE SucursalId IS NULL OR Orden>1 OR PuntoActivo=0 ORDER BY BodegaId;
    OPEN pendientes;
    FETCH NEXT FROM pendientes INTO @Bodega,@Anterior,@Codigo,@Nombre;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @PuntosCambiaron=1;
        SET @Punto=NULL;
        -- Solo recuperar una configuración sin vínculo cuando coinciden código y nombre
        -- y la bodega pertenece al catálogo vigente. Nunca inferirla por un código solo.
        IF @Anterior IS NULL AND EXISTS(SELECT 1 FROM inv.Bodega WHERE EmpresaId=@EmpresaId AND BodegaId=@Bodega
            AND ServidorInventarioExterno=@Servidor AND BaseInventarioExterno=@Base)
            SELECT @Punto=s.SucursalId FROM core.Sucursal s WITH(UPDLOCK,HOLDLOCK)
            WHERE s.EmpresaId=@EmpresaId AND s.Activa=1 AND s.Codigo=@Codigo AND s.Nombre=@Nombre
              AND NOT EXISTS(SELECT 1 FROM inv.Bodega b WHERE b.EmpresaId=@EmpresaId AND b.SucursalId=s.SucursalId);
        IF @Punto IS NULL
        BEGIN
            SET @Alias=CASE WHEN LEN(@Codigo)<=20 THEN @Codigo END;
            IF @Alias IS NULL OR EXISTS(SELECT 1 FROM core.Sucursal WHERE EmpresaId=@EmpresaId AND Codigo=@Alias)
                SET @Alias=CONCAT(N'@',@Bodega);
            SET @Etiqueta=LEFT(@Nombre,80);
            IF EXISTS(SELECT 1 FROM core.Sucursal WHERE EmpresaId=@EmpresaId AND Nombre=@Etiqueta)
                SET @Etiqueta=CONCAT(LEFT(@Nombre,55),N' · #',@Bodega);
            INSERT core.Sucursal(EmpresaId,Codigo,Nombre) VALUES(@EmpresaId,@Alias,@Etiqueta);
            SET @Punto=SCOPE_IDENTITY();
        END;
        UPDATE inv.Bodega SET SucursalId=@Punto WHERE EmpresaId=@EmpresaId AND BodegaId=@Bodega;

        -- Las bodegas que compartían reglas explícitas comienzan con una copia independiente.
        IF EXISTS(SELECT 1 FROM core.Sucursal WHERE EmpresaId=@EmpresaId AND SucursalId=@Anterior AND Activa=1)
        BEGIN
            INSERT cxp.EgresoCuentaSucursal(EmpresaId,SucursalId,MedioPago,Cuenta,Nombre,Banco,MonedaZeus,Servidor,BaseDatos,ActualizadoPor)
            SELECT EmpresaId,@Punto,MedioPago,Cuenta,Nombre,Banco,MonedaZeus,Servidor,BaseDatos,ActualizadoPor
            FROM cxp.EgresoCuentaSucursal WHERE EmpresaId=@EmpresaId AND SucursalId=@Anterior;
            DECLARE @Regla nvarchar(max);
            DECLARE fuentes CURSOR LOCAL FAST_FORWARD FOR
                SELECT f.value FROM OPENJSON(@Original,'$.FuentesAutomaticas') f
                WHERE TRY_CONVERT(bigint,JSON_VALUE(f.value,'$.SucursalId'))=@Anterior;
            OPEN fuentes;
            FETCH NEXT FROM fuentes INTO @Regla;
            WHILE @@FETCH_STATUS=0
            BEGIN
                SET @Regla=JSON_MODIFY(JSON_MODIFY(@Regla,'$.SucursalId',@Punto),'$.Sucursal',@Nombre);
                SET @Json=JSON_MODIFY(@Json,'append $.FuentesAutomaticas',JSON_QUERY(@Regla));
                FETCH NEXT FROM fuentes INTO @Regla;
            END;
            CLOSE fuentes;
            DEALLOCATE fuentes;
        END;
        INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,DocumentoNumero,ValoresAnteriores,ValoresPosteriores,AplicacionOrigen)
        VALUES(@EmpresaId,@UsuarioId,'PUNTO_VENTA_BODEGA','inv.Bodega',CONVERT(nvarchar(100),@Bodega),@Codigo,
            (SELECT @Anterior punto FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES),
            (SELECT @Punto punto FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'INVENTARIO');
        FETCH NEXT FROM pendientes INTO @Bodega,@Anterior,@Codigo,@Nombre;
    END;
    CLOSE pendientes;
    DEALLOCATE pendientes;
    -- Evitar que una pantalla anterior a la sincronización elimine reglas recién vinculadas.
    IF @PuntosCambiaron=1 OR EXISTS(SELECT 1 FROM @Cambios)
        UPDATE core.ZeusConfiguracion SET Configuracion=@Json,Version=Version+1,ActualizadoEnUtc=SYSUTCDATETIME()
        WHERE EmpresaId=@EmpresaId;
    COMMIT;
END;
GO
IF NOT EXISTS(SELECT 1 FROM core.SchemaMigration WITH(UPDLOCK,HOLDLOCK) WHERE MigrationId='108_warehouse_sales_points')
BEGIN
    DECLARE @Bypass sql_variant=SESSION_CONTEXT(N'BypassRls');
    EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;
    DECLARE @Empresa bigint,@Servidor nvarchar(150),@Base nvarchar(128);
    DECLARE empresas CURSOR LOCAL FAST_FORWARD FOR
        SELECT EmpresaId,Servidor,BaseDatosInventario FROM core.ZeusConexion WHERE BaseDatosInventario IS NOT NULL;
    OPEN empresas;
    FETCH NEXT FROM empresas INTO @Empresa,@Servidor,@Base;
    WHILE @@FETCH_STATUS=0
    BEGIN
        EXEC inv.usp_SincronizarPuntosBodega @Empresa,NULL,@Servidor,@Base;
        FETCH NEXT FROM empresas INTO @Empresa,@Servidor,@Base;
    END;
    CLOSE empresas;
    DEALLOCATE empresas;
    CREATE UNIQUE INDEX UX_Bodega_PuntoVenta ON inv.Bodega(EmpresaId,SucursalId)
        WHERE SucursalId IS NOT NULL AND CodigoInventarioExterno IS NOT NULL;

    -- Conservar la única combinación de entrada anterior como fuente de toda la empresa.
    ;WITH reglas AS (
        SELECT DISTINCT z.EmpresaId,r.Fuente,r.Serie,
            COALESCE(r.UnidadNegocio,JSON_VALUE(z.Configuracion,'$.UnidadNegocio')) UnidadNegocio,
            COALESCE(r.TipoFactura,JSON_VALUE(z.Configuracion,'$.TipoFactura')) TipoFactura
        FROM core.ZeusConfiguracion z CROSS APPLY OPENJSON(z.Configuracion,'$.FuentesAutomaticas')
            WITH(Movimiento varchar(30),Fuente nvarchar(50),Serie nvarchar(50),UnidadNegocio nvarchar(50),TipoFactura nvarchar(50)) r
        WHERE r.Movimiento='ENTRADA_MERCANCIA' AND JSON_QUERY(z.Configuracion,'$.FuenteEntradaGeneral') IS NULL
    ), unicas AS (SELECT *,COUNT(*) OVER(PARTITION BY EmpresaId) Total FROM reglas)
    UPDATE z SET Configuracion=JSON_MODIFY(z.Configuracion,'$.FuenteEntradaGeneral',JSON_QUERY((
        SELECT r.Fuente,r.Serie,r.UnidadNegocio,r.TipoFactura FOR JSON PATH,WITHOUT_ARRAY_WRAPPER))),
        Version=Version+1,ActualizadoEnUtc=SYSUTCDATETIME()
    FROM core.ZeusConfiguracion z JOIN unicas r ON r.EmpresaId=z.EmpresaId WHERE r.Total=1
        AND r.Fuente LIKE '[A-Za-z0-9][A-Za-z0-9]' AND r.Serie LIKE '[0-9][0-9]'
        AND LEN(r.UnidadNegocio) BETWEEN 1 AND 20 AND LEN(r.TipoFactura) BETWEEN 1 AND 10;
    EXEC sys.sp_set_session_context @key=N'BypassRls',@value=@Bypass;
    INSERT core.SchemaMigration(MigrationId,Descripcion)
    VALUES('108_warehouse_sales_points',N'Cada bodega de Zeus identifica un punto de venta independiente en Nexo');
END;
COMMIT;
GO
