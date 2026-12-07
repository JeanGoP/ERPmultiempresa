SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WITH(UPDLOCK,HOLDLOCK)
               WHERE MigrationId='105_importar_catalogo_inventario_externo')
BEGIN
    CREATE TABLE inv.ArticuloInventarioExterno (
        EmpresaId bigint NOT NULL,
        Servidor nvarchar(150) COLLATE Latin1_General_100_CI_AS NOT NULL,
        [Base] nvarchar(128) COLLATE Latin1_General_100_CI_AS NOT NULL,
        IdArticuloExterno bigint NOT NULL,
        ArticuloId bigint NOT NULL,
        Codigo nvarchar(50) NOT NULL,
        Descripcion nvarchar(1000) NULL,
        Presentacion nvarchar(150) NULL,
        CodigoBarras nvarchar(50) NULL,
        Activo bit NOT NULL,
        ManejaSerial bit NOT NULL,
        ManejaLote bit NOT NULL,
        RequiereVencimiento bit NOT NULL,
        PorcentajeIva decimal(18,4) NULL,
        Tipo nvarchar(30) NULL,
        VinculadoEnUtc datetime2(7) NOT NULL CONSTRAINT DF_ArticuloInventarioExterno_Vinculado DEFAULT SYSUTCDATETIME(),
        ActualizadoEnUtc datetime2(7) NOT NULL CONSTRAINT DF_ArticuloInventarioExterno_Actualizado DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_ArticuloInventarioExterno PRIMARY KEY (EmpresaId,Servidor,[Base],IdArticuloExterno),
        CONSTRAINT UQ_ArticuloInventarioExterno_Local UNIQUE (EmpresaId,ArticuloId),
        CONSTRAINT FK_ArticuloInventarioExterno_Articulo FOREIGN KEY (EmpresaId,ArticuloId) REFERENCES inv.Articulo(EmpresaId,ArticuloId)
    );
    CREATE INDEX IX_ArticuloInventarioExterno_Codigo ON inv.ArticuloInventarioExterno(EmpresaId,Codigo)
        INCLUDE (ArticuloId,Presentacion,CodigoBarras,Activo);
    EXEC(N'ALTER SECURITY POLICY seg.EmpresaSecurityPolicy
        ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.ArticuloInventarioExterno,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.ArticuloInventarioExterno AFTER INSERT,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.ArticuloInventarioExterno AFTER UPDATE;');
END;
GO
CREATE OR ALTER PROCEDURE inv.usp_ImportarCatalogoInventarioExterno
    @EmpresaId bigint,
    @Servidor nvarchar(150),
    @Base nvarchar(128),
    @UsuarioId bigint,
    @ArticulosJson nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @EmpresaId IS NULL OR @EmpresaId <= 0 OR @UsuarioId IS NULL OR @UsuarioId <= 0
       OR NULLIF(TRIM(@Servidor),N'') IS NULL OR NULLIF(TRIM(@Base),N'') IS NULL
        THROW 52181,'El importador requiere empresa, usuario y destino de inventario válidos.',1;
    IF ISNULL(ISJSON(@ArticulosJson),0)<>1 OR LEFT(LTRIM(@ArticulosJson),1)<>N'['
        THROW 52182,'El catálogo recibido debe ser una lista de artículos.',1;

    CREATE TABLE #Catalogo (
        Id bigint NOT NULL PRIMARY KEY,
        Codigo nvarchar(50) COLLATE DATABASE_DEFAULT NOT NULL,
        Descripcion nvarchar(1000) COLLATE DATABASE_DEFAULT NULL,
        Presentacion nvarchar(150) COLLATE DATABASE_DEFAULT NULL,
        CodigoBarras nvarchar(50) COLLATE DATABASE_DEFAULT NULL,
        Activo bit NOT NULL,
        ManejaSerial bit NOT NULL,
        ManejaLote bit NOT NULL,
        RequiereVencimiento bit NOT NULL,
        PorcentajeIva decimal(18,4) NULL,
        Tipo nvarchar(30) COLLATE DATABASE_DEFAULT NULL,
        TipoLocal varchar(20) COLLATE DATABASE_DEFAULT NOT NULL,
        DescripcionLocal nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL,
        ArticuloId bigint NULL,
        CodigoLocal nvarchar(50) COLLATE DATABASE_DEFAULT NULL
    );

    INSERT #Catalogo(Id,Codigo,Descripcion,Presentacion,CodigoBarras,Activo,ManejaSerial,ManejaLote,RequiereVencimiento,
                    PorcentajeIva,Tipo,TipoLocal,DescripcionLocal)
    SELECT origen.Id,ISNULL(TRIM(origen.Codigo),N''),NULLIF(TRIM(origen.Descripcion),N''),NULLIF(TRIM(origen.Presentacion),N''),
           NULLIF(TRIM(origen.CodigoBarras),N''),origen.Activo,origen.ManejaSerial,origen.ManejaLote,origen.RequiereVencimiento,
           origen.PorcentajeIva,NULLIF(TRIM(origen.Tipo),N''),
           CASE UPPER(TRIM(origen.Tipo)) WHEN N'SERVICIO' THEN 'SERVICIO' WHEN N'ACTIVO FIJO' THEN 'ACTIVO_FIJO'
               WHEN N'ACTIVO_FIJO' THEN 'ACTIVO_FIJO' WHEN N'CONCEPTO' THEN 'CONCEPTO' ELSE 'INVENTARIO' END,
           LEFT(COALESCE(NULLIF(TRIM(origen.Descripcion),N''),NULLIF(TRIM(origen.Codigo),N''),CONCAT(N'Artículo ',origen.Id)),300)
    FROM OPENJSON(@ArticulosJson) WITH (
        Id bigint, Codigo nvarchar(max), Descripcion nvarchar(max), Presentacion nvarchar(max), CodigoBarras nvarchar(max),
        Activo bit, ManejaSerial bit, ManejaLote bit, RequiereVencimiento bit, PorcentajeIva decimal(18,4), Tipo nvarchar(max)
    ) origen;
    CREATE INDEX IX_Catalogo_Codigo ON #Catalogo(Codigo);

    DECLARE @Total int=(SELECT COUNT(*) FROM #Catalogo),@Creados int=0,@Actualizados int=0,@Vinculados int=0;
    DECLARE @ServidorOrigen nvarchar(150),@BaseOrigen nvarchar(128),@UnidadId bigint,@UnidadActiva bit;
    DECLARE @LockResult int,@LockResource nvarchar(255)=CONCAT(N'inv.importar-catalogo:',@EmpresaId);

    DECLARE @TransaccionesAnteriores int=@@TRANCOUNT;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC @LockResult=sys.sp_getapplock @Resource=@LockResource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
        IF @LockResult<0 THROW 52183,'Hay otra importación del catálogo en curso para esta empresa.',1;

        SELECT @ServidorOrigen=TRIM(z.Servidor),@BaseOrigen=TRIM(z.BaseDatosInventario)
        FROM core.ZeusConexion z WITH(HOLDLOCK)
        WHERE z.EmpresaId=@EmpresaId;
        IF @ServidorOrigen IS NULL OR @BaseOrigen IS NULL
           OR @ServidorOrigen COLLATE Latin1_General_100_CI_AS<>TRIM(@Servidor) COLLATE Latin1_General_100_CI_AS
           OR @BaseOrigen COLLATE Latin1_General_100_CI_AS<>TRIM(@Base) COLLATE Latin1_General_100_CI_AS
            THROW 52184,'La base de inventario configurada cambió. Actualiza la conexión y vuelve a importar.',1;

        -- Orden de bloqueos compatible con el alta de artículos de compra: primero unidad, luego artículo.
        SELECT @UnidadId=UnidadMedidaId,@UnidadActiva=Activa
        FROM inv.UnidadMedida WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@EmpresaId AND Codigo=N'UND';

        UPDATE c SET ArticuloId=v.ArticuloId
        FROM #Catalogo c JOIN inv.ArticuloInventarioExterno v ON v.EmpresaId=@EmpresaId
            AND v.Servidor=@ServidorOrigen AND v.[Base]=@BaseOrigen AND v.IdArticuloExterno=c.Id;

        -- Un reimportado actualiza la ficha externa. Las fichas operativas de Nexo conservan su configuración y existencias.
        UPDATE v SET Codigo=c.Codigo,Descripcion=c.Descripcion,Presentacion=c.Presentacion,CodigoBarras=c.CodigoBarras,
            Activo=c.Activo,ManejaSerial=c.ManejaSerial,ManejaLote=c.ManejaLote,RequiereVencimiento=c.RequiereVencimiento,
            PorcentajeIva=c.PorcentajeIva,Tipo=c.Tipo,ActualizadoEnUtc=SYSUTCDATETIME()
        FROM inv.ArticuloInventarioExterno v JOIN #Catalogo c ON c.Id=v.IdArticuloExterno
        WHERE v.EmpresaId=@EmpresaId AND v.Servidor=@ServidorOrigen AND v.[Base]=@BaseOrigen
          AND EXISTS (
            SELECT c.Codigo COLLATE Latin1_General_100_BIN2,c.Descripcion COLLATE Latin1_General_100_BIN2,
                   c.Presentacion COLLATE Latin1_General_100_BIN2,c.CodigoBarras COLLATE Latin1_General_100_BIN2,c.Activo,
                   c.ManejaSerial,c.ManejaLote,c.RequiereVencimiento,c.PorcentajeIva,c.Tipo COLLATE Latin1_General_100_BIN2
            EXCEPT
            SELECT v.Codigo COLLATE Latin1_General_100_BIN2,v.Descripcion COLLATE Latin1_General_100_BIN2,
                   v.Presentacion COLLATE Latin1_General_100_BIN2,v.CodigoBarras COLLATE Latin1_General_100_BIN2,v.Activo,
                   v.ManejaSerial,v.ManejaLote,v.RequiereVencimiento,v.PorcentajeIva,v.Tipo COLLATE Latin1_General_100_BIN2
          );
        SET @Actualizados=@@ROWCOUNT;

        SELECT Codigo,COUNT(*) AS Cantidad INTO #Codigos FROM #Catalogo WHERE Codigo<>N'' GROUP BY Codigo;
        CREATE UNIQUE CLUSTERED INDEX IX_Codigos_Codigo ON #Codigos(Codigo);
        CREATE TABLE #NuevosVinculos (Id bigint NOT NULL PRIMARY KEY,ArticuloId bigint NOT NULL);

        -- La adopción de un maestro preexistente exige un código inequívoco y controles compatibles. El maestro queda intacto.
        UPDATE c SET ArticuloId=a.ArticuloId
        OUTPUT inserted.Id,inserted.ArticuloId INTO #NuevosVinculos(Id,ArticuloId)
        FROM #Catalogo c JOIN #Codigos k ON k.Codigo=c.Codigo AND k.Cantidad=1
        JOIN inv.Articulo a WITH(UPDLOCK,HOLDLOCK) ON a.EmpresaId=@EmpresaId AND a.Codigo=c.Codigo
        WHERE c.ArticuloId IS NULL AND a.Tipo=c.TipoLocal
           AND a.Codigo COLLATE Latin1_General_100_BIN2=c.Codigo COLLATE Latin1_General_100_BIN2
           AND DATALENGTH(c.Descripcion)<=600
           AND a.Descripcion COLLATE Latin1_General_100_BIN2=c.Descripcion COLLATE Latin1_General_100_BIN2
           AND a.ManejaInventario=CONVERT(bit,CASE WHEN c.TipoLocal IN('INVENTARIO','ACTIVO_FIJO') THEN 1 ELSE 0 END)
           AND a.ManejaSerial=c.ManejaSerial AND a.ManejaLote=c.ManejaLote AND a.RequiereVencimiento=c.RequiereVencimiento
           AND NOT EXISTS(SELECT 1 FROM inv.ArticuloInventarioExterno v WHERE v.EmpresaId=@EmpresaId AND v.ArticuloId=a.ArticuloId);
        SET @Vinculados=@@ROWCOUNT;

        IF EXISTS(SELECT 1 FROM #Catalogo WHERE ArticuloId IS NULL)
        BEGIN
            UPDATE c SET CodigoLocal=c.Codigo
            FROM #Catalogo c JOIN #Codigos k ON k.Codigo=c.Codigo AND k.Cantidad=1
            WHERE c.ArticuloId IS NULL AND NOT EXISTS(
                SELECT 1 FROM inv.Articulo a WITH(UPDLOCK,HOLDLOCK) WHERE a.EmpresaId=@EmpresaId AND a.Codigo=c.Codigo);

            -- El sufijo contiene el ID y una huella del origen; no depende del orden de las filas. Si está ocupado, se prueba el siguiente sufijo.
            DECLARE @Destino varchar(10)=LEFT(CONVERT(varchar(64),HASHBYTES('SHA2_256',
                CONCAT(UPPER(@ServidorOrigen),N'|',UPPER(@BaseOrigen))),2),10);
            DECLARE @Alternativa int=0;
            WHILE EXISTS(SELECT 1 FROM #Catalogo WHERE ArticuloId IS NULL AND CodigoLocal IS NULL)
            BEGIN
                UPDATE c SET CodigoLocal=candidato.Codigo
                FROM #Catalogo c
                CROSS APPLY (VALUES(CONCAT(N'~EXT-',c.Id,N'-',@Destino,
                    CASE WHEN @Alternativa=0 THEN N'' ELSE CONCAT(N'-',@Alternativa) END))) sufijo(Texto)
                CROSS APPLY (VALUES(CONCAT(LEFT(COALESCE(NULLIF(c.Codigo,N''),N'ART'),50-LEN(sufijo.Texto)),sufijo.Texto))) candidato(Codigo)
                WHERE c.ArticuloId IS NULL AND c.CodigoLocal IS NULL
                  AND NOT EXISTS(SELECT 1 FROM #Codigos k WHERE k.Codigo=candidato.Codigo)
                  AND NOT EXISTS(SELECT 1 FROM inv.Articulo a WITH(UPDLOCK,HOLDLOCK) WHERE a.EmpresaId=@EmpresaId AND a.Codigo=candidato.Codigo);
                SET @Alternativa+=1;
            END;

            -- Presentación externa distingue productos o variantes. Nexo usa UND sin inventar conversiones de cantidades.
            IF @UnidadId IS NULL
            BEGIN
                INSERT inv.UnidadMedida(EmpresaId,Codigo,Nombre,Simbolo) VALUES(@EmpresaId,N'UND',N'Unidad',N'UND');
                SET @UnidadId=CONVERT(bigint,SCOPE_IDENTITY());
            END
            ELSE IF @UnidadActiva=0 THROW 52185,'Activa la unidad UND de la empresa para importar los artículos faltantes.',1;

            CREATE TABLE #ArticulosCreados (Codigo nvarchar(50) COLLATE DATABASE_DEFAULT PRIMARY KEY,ArticuloId bigint NOT NULL);
            INSERT inv.Articulo(EmpresaId,Codigo,Descripcion,Tipo,ManejaInventario,UnidadBaseId,ManejaLote,ManejaSerial,
                RequiereVencimiento,PorcentajeIvaVenta,Activo)
            OUTPUT inserted.Codigo,inserted.ArticuloId INTO #ArticulosCreados(Codigo,ArticuloId)
            SELECT @EmpresaId,c.CodigoLocal,c.DescripcionLocal,c.TipoLocal,
                CONVERT(bit,CASE WHEN c.TipoLocal IN('INVENTARIO','ACTIVO_FIJO') THEN 1 ELSE 0 END),@UnidadId,
                c.ManejaLote,c.ManejaSerial,c.RequiereVencimiento,CASE WHEN c.PorcentajeIva BETWEEN 0 AND 100 THEN c.PorcentajeIva END,c.Activo
            FROM #Catalogo c WHERE c.ArticuloId IS NULL;
            SET @Creados=@@ROWCOUNT;

            INSERT inv.ArticuloUnidad(EmpresaId,ArticuloId,UnidadMedidaId,FactorAUnidadBase,EsUnidadCompra,EsUnidadVenta)
            SELECT @EmpresaId,ArticuloId,@UnidadId,1,1,1 FROM #ArticulosCreados;

            INSERT #NuevosVinculos(Id,ArticuloId)
            SELECT c.Id,a.ArticuloId FROM #Catalogo c JOIN #ArticulosCreados a ON a.Codigo=c.CodigoLocal;
        END;

        INSERT inv.ArticuloInventarioExterno(EmpresaId,Servidor,[Base],IdArticuloExterno,ArticuloId,Codigo,Descripcion,Presentacion,
            CodigoBarras,Activo,ManejaSerial,ManejaLote,RequiereVencimiento,PorcentajeIva,Tipo)
        SELECT @EmpresaId,@ServidorOrigen,@BaseOrigen,c.Id,n.ArticuloId,c.Codigo,c.Descripcion,c.Presentacion,c.CodigoBarras,
            c.Activo,c.ManejaSerial,c.ManejaLote,c.RequiereVencimiento,c.PorcentajeIva,c.Tipo
        FROM #NuevosVinculos n JOIN #Catalogo c ON c.Id=n.Id;

        IF @Creados+@Actualizados+@Vinculados>0
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@EmpresaId,@UsuarioId,'CATALOGO_INVENTARIO_IMPORTADO','inv.ArticuloInventarioExterno',@BaseOrigen,
                (SELECT @Total total,@Creados creados,@Actualizados actualizados,@Vinculados vinculados FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'INVENTARIO');

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @TransaccionesAnteriores=0 AND XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
    SELECT @Total AS Total,@Creados AS Creados,@Actualizados AS Actualizados,@Vinculados AS Vinculados;
END;
GO
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WHERE MigrationId='105_importar_catalogo_inventario_externo')
    INSERT core.SchemaMigration(MigrationId,Descripcion)
    VALUES('105_importar_catalogo_inventario_externo',N'Importación del catálogo externo y vínculo por artículo y empresa');
COMMIT TRANSACTION;
GO
