SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WITH(UPDLOCK,HOLDLOCK)
               WHERE MigrationId='106_saldo_inicial_inventario_externo')
BEGIN
    CREATE TABLE inv.SaldoInicialInventarioExterno (
        SaldoInicialInventarioExternoId bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
        EmpresaId bigint NOT NULL,
        Servidor nvarchar(150) COLLATE Latin1_General_100_CI_AS NOT NULL,
        [Base] nvarchar(128) COLLATE Latin1_General_100_CI_AS NOT NULL,
        UsuarioId bigint NOT NULL,
        PeriodoInventarioId bigint NOT NULL,
        FechaContable date NOT NULL,
        Correlacion uniqueidentifier NOT NULL,
        Aplicada bit NOT NULL DEFAULT 0,
        Movimientos int NOT NULL,
        Unidades decimal(28,6) NOT NULL,
        Series int NOT NULL,
        Valor decimal(28,4) NOT NULL,
        CreadoEnUtc datetime2(7) NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT UQ_SaldoInicialInventarioExterno_Destino UNIQUE(EmpresaId,Servidor,[Base]),
        CONSTRAINT FK_SaldoInicialInventarioExterno_Empresa FOREIGN KEY(EmpresaId) REFERENCES core.Empresa(EmpresaId),
        CONSTRAINT FK_SaldoInicialInventarioExterno_Periodo FOREIGN KEY(EmpresaId,PeriodoInventarioId)
            REFERENCES core.PeriodoInventario(EmpresaId,PeriodoInventarioId),
        CONSTRAINT FK_SaldoInicialInventarioExterno_Usuario FOREIGN KEY(UsuarioId) REFERENCES seg.Usuario(UsuarioId)
    );
    EXEC(N'ALTER SECURITY POLICY seg.EmpresaSecurityPolicy
        ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.SaldoInicialInventarioExterno,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.SaldoInicialInventarioExterno AFTER INSERT,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.SaldoInicialInventarioExterno AFTER UPDATE;');
END;
GO

CREATE OR ALTER PROCEDURE inv.usp_CargarSaldoInicialInventarioExterno
    @EmpresaId bigint,
    @Servidor nvarchar(150),
    @Base nvarchar(128),
    @UsuarioId bigint,
    @FechaContable date,
    @BodegasJson nvarchar(max),
    @SaldosJson nvarchar(max),
    @SeriesJson nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @EmpresaId IS NULL OR @EmpresaId<=0 OR @UsuarioId IS NULL OR @UsuarioId<=0 OR @FechaContable IS NULL
        OR NULLIF(TRIM(@Servidor),N'') IS NULL OR NULLIF(TRIM(@Base),N'') IS NULL
        THROW 52190,'La apertura requiere empresa, usuario, fecha y origen válidos.',1;

    DECLARE @ServidorOrigen nvarchar(150), @BaseOrigen nvarchar(128), @PeriodoId bigint, @PeriodoCount int;
    DECLARE @AperturaId bigint, @Aplicada bit, @Movimientos int, @Unidades decimal(28,6), @Series int, @Valor decimal(28,4);
    DECLARE @Correlation uniqueidentifier=NEWID(), @Ahora datetime2(7)=SYSUTCDATETIME();
    DECLARE @ResultadoBloqueo int, @Bloqueo nvarchar(255)=CONCAT(N'inv.importar-catalogo:',@EmpresaId);
    DECLARE @Error nvarchar(2048);
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC @ResultadoBloqueo=sys.sp_getapplock @Resource=@Bloqueo,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
        IF @ResultadoBloqueo<0 THROW 52191,'Hay una importación de inventario en curso para esta empresa.',1;

        SELECT @ServidorOrigen=TRIM(Servidor),@BaseOrigen=TRIM(BaseDatosInventario)
        FROM core.ZeusConexion WITH(HOLDLOCK) WHERE EmpresaId=@EmpresaId;
        IF @ServidorOrigen IS NULL OR @BaseOrigen IS NULL
            OR @ServidorOrigen COLLATE Latin1_General_100_CI_AS<>TRIM(@Servidor) COLLATE Latin1_General_100_CI_AS
            OR @BaseOrigen COLLATE Latin1_General_100_CI_AS<>TRIM(@Base) COLLATE Latin1_General_100_CI_AS
            THROW 52192,'La conexión de inventario cambió. Vuelve a consultar el catálogo antes de cargar el saldo inicial.',1;

        SELECT @AperturaId=SaldoInicialInventarioExternoId,@Aplicada=Aplicada,@Movimientos=Movimientos,
            @Unidades=Unidades,@Series=Series,@Valor=Valor
        FROM inv.SaldoInicialInventarioExterno WITH(UPDLOCK,HOLDLOCK)
        WHERE EmpresaId=@EmpresaId AND Servidor=@ServidorOrigen AND [Base]=@BaseOrigen;
        IF @Aplicada=1
        BEGIN
            COMMIT TRANSACTION;
            SELECT @Movimientos Movimientos,@Unidades Unidades,@Series Series,@Valor Valor,CAST(1 AS bit) YaAplicado;
            RETURN;
        END;
        IF @AperturaId IS NOT NULL THROW 52191,'Hay una apertura de inventario por revisar para esta empresa y base.',1;
        IF ISNULL(ISJSON(@BodegasJson),0)<>1 OR LEFT(LTRIM(@BodegasJson),1)<>N'['
            OR ISNULL(ISJSON(@SaldosJson),0)<>1 OR LEFT(LTRIM(@SaldosJson),1)<>N'['
            OR ISNULL(ISJSON(@SeriesJson),0)<>1 OR LEFT(LTRIM(@SeriesJson),1)<>N'['
            THROW 52193,'La apertura debe recibir listas válidas de bodegas, saldos y series.',1;

        SELECT @PeriodoId=MAX(PeriodoInventarioId),@PeriodoCount=COUNT(*)
        FROM core.PeriodoInventario WITH(HOLDLOCK)
        WHERE EmpresaId=@EmpresaId AND @FechaContable BETWEEN FechaInicio AND FechaFin AND Estado IN('ABIERTO','REABIERTO');
        IF @PeriodoCount<>1 THROW 52194,'La fecha contable debe corresponder a un único periodo de inventario abierto.',1;

        CREATE TABLE #Bodegas (
            Codigo nvarchar(30) COLLATE Latin1_General_100_CI_AS NOT NULL PRIMARY KEY,
            Nombre nvarchar(120) COLLATE DATABASE_DEFAULT NOT NULL,
            Activa bit NOT NULL,
            CodigoLocal nvarchar(30) COLLATE DATABASE_DEFAULT NULL,
            BodegaId bigint NULL
        );
        IF EXISTS(
            SELECT 1 FROM OPENJSON(@BodegasJson) WITH(Codigo nvarchar(max),Nombre nvarchar(max),Activa bit)
            WHERE NULLIF(TRIM(Codigo),N'') IS NULL OR LEN(TRIM(Codigo))>30
                OR NULLIF(TRIM(Nombre),N'') IS NULL OR LEN(TRIM(Nombre))>120 OR Activa IS NULL)
            THROW 52195,'El catálogo contiene una bodega sin código, nombre o estado válidos.',1;
        INSERT #Bodegas(Codigo,Nombre,Activa)
        SELECT TRIM(Codigo),TRIM(Nombre),Activa FROM OPENJSON(@BodegasJson) WITH(Codigo nvarchar(30),Nombre nvarchar(120),Activa bit);

        CREATE TABLE #Saldos (
            LineaId bigint IDENTITY(1,1) NOT NULL,
            IdArticuloExterno bigint NOT NULL,
            CodigoBodega nvarchar(30) COLLATE Latin1_General_100_CI_AS NOT NULL,
            Cantidad decimal(20,6) NOT NULL,
            Valor decimal(20,4) NOT NULL,
            CostoUnitario decimal(20,8) NULL,
            ValorEntrada decimal(20,4) NULL,
            ArticuloId bigint NULL,
            ManejaSerial bit NULL,
            BodegaId bigint NULL,
            MovimientoId bigint NULL,
            PRIMARY KEY(IdArticuloExterno,CodigoBodega)
        );
        IF EXISTS(
            SELECT 1 FROM OPENJSON(@SaldosJson)
                WITH(IdArticulo bigint,CodigoBodega nvarchar(max),Cantidad decimal(38,18),Valor decimal(38,18))
            WHERE IdArticulo IS NULL OR IdArticulo<=0 OR NULLIF(TRIM(CodigoBodega),N'') IS NULL OR LEN(TRIM(CodigoBodega))>30
                OR Cantidad IS NULL OR Cantidad<=0 OR TRY_CONVERT(decimal(20,6),Cantidad) IS NULL OR Cantidad<>ROUND(Cantidad,6)
                OR Valor IS NULL OR Valor<0 OR TRY_CONVERT(decimal(20,4),Valor) IS NULL OR Valor<>ROUND(Valor,4))
            THROW 52196,'Hay un saldo con artículo, bodega, cantidad o valor no representable en Nexo.',1;
        INSERT #Saldos(IdArticuloExterno,CodigoBodega,Cantidad,Valor)
        SELECT IdArticulo,TRIM(CodigoBodega),Cantidad,Valor
        FROM OPENJSON(@SaldosJson) WITH(IdArticulo bigint,CodigoBodega nvarchar(30),Cantidad decimal(20,6),Valor decimal(20,4));
        SELECT @Movimientos=COUNT(*),@Unidades=SUM(Cantidad),@Valor=SUM(Valor) FROM #Saldos;
        IF @Movimientos=0 THROW 52196,'La base de inventario no tiene saldos positivos para cargar como apertura.',1;

        -- A ocho decimales, un costo unitario puede dejar un residuo al aplicarse a una cantidad grande.
        UPDATE #Saldos SET CostoUnitario=TRY_CONVERT(decimal(20,8),ROUND(Valor/Cantidad,8,1));
        UPDATE #Saldos SET ValorEntrada=TRY_CONVERT(decimal(20,4),Cantidad*CostoUnitario);
        IF EXISTS(SELECT 1 FROM #Saldos WHERE CostoUnitario IS NULL OR ValorEntrada IS NULL OR ValorEntrada>Valor)
            THROW 52197,'Hay un costo unitario que no se puede representar dentro del valor del saldo de origen.',1;

        IF EXISTS(
            SELECT 1 FROM #Saldos s LEFT JOIN #Bodegas b ON b.Codigo=s.CodigoBodega
            WHERE b.Codigo IS NULL OR b.Activa=0)
            THROW 52195,'Hay un saldo en una bodega que no existe o está inactiva en la base de inventario.',1;
        DELETE b FROM #Bodegas b WHERE NOT EXISTS(SELECT 1 FROM #Saldos s WHERE s.CodigoBodega=b.Codigo);

        UPDATE B SET BodegaId=l.BodegaId
        FROM #Bodegas B JOIN inv.Bodega l WITH(UPDLOCK,HOLDLOCK)
            ON l.EmpresaId=@EmpresaId AND l.ServidorInventarioExterno=@ServidorOrigen
            AND l.BaseInventarioExterno=@BaseOrigen AND l.CodigoInventarioExterno=B.Codigo;
        UPDATE b SET CodigoLocal=b.Codigo FROM #Bodegas b WHERE b.BodegaId IS NULL;
        -- Un código local igual no identifica la bodega de origen. Usa el alias de los vínculos externos.
        UPDATE b SET CodigoLocal=CONCAT(N'EXT-',LEFT(CONVERT(varchar(64),HASHBYTES('SHA2_256',CONVERT(varchar(max),
            CONCAT(UPPER(@ServidorOrigen),NCHAR(10),UPPER(@BaseOrigen),NCHAR(10),UPPER(b.Codigo))
            COLLATE Latin1_General_100_CI_AS_SC_UTF8)),2),26))
        FROM #Bodegas b
        WHERE b.BodegaId IS NULL AND EXISTS(SELECT 1 FROM inv.Bodega l WITH(UPDLOCK,HOLDLOCK)
            WHERE l.EmpresaId=@EmpresaId AND l.Codigo=b.CodigoLocal);
        IF EXISTS(SELECT 1 FROM #Bodegas b JOIN inv.Bodega l WITH(UPDLOCK,HOLDLOCK)
            ON l.EmpresaId=@EmpresaId AND l.Codigo=b.CodigoLocal WHERE b.BodegaId IS NULL)
            THROW 52195,'El código técnico de una bodega externa ya está ocupado. Revisa el vínculo antes de cargar el saldo.',1;
        INSERT inv.Bodega(EmpresaId,Codigo,Nombre,Activa,ServidorInventarioExterno,BaseInventarioExterno,CodigoInventarioExterno)
        SELECT @EmpresaId,CodigoLocal,Nombre,1,@ServidorOrigen,@BaseOrigen,Codigo FROM #Bodegas WHERE BodegaId IS NULL;
        INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,DocumentoNumero,AplicacionOrigen)
        SELECT @EmpresaId,@UsuarioId,'BODEGA_CREADA_SALDO_INICIAL','inv.Bodega',CONVERT(nvarchar(100),l.BodegaId),B.Codigo,'INVENTARIO'
        FROM #Bodegas B JOIN inv.Bodega l ON l.EmpresaId=@EmpresaId AND l.ServidorInventarioExterno=@ServidorOrigen
            AND l.BaseInventarioExterno=@BaseOrigen AND l.CodigoInventarioExterno=B.Codigo
        WHERE B.BodegaId IS NULL;
        UPDATE s SET BodegaId=l.BodegaId
        FROM #Saldos s JOIN inv.Bodega l ON l.EmpresaId=@EmpresaId AND l.ServidorInventarioExterno=@ServidorOrigen
            AND l.BaseInventarioExterno=@BaseOrigen AND l.CodigoInventarioExterno=s.CodigoBodega
            AND l.Activa=1 AND l.EsTransito=0 AND l.UsaUbicaciones=0;
        IF EXISTS(SELECT 1 FROM #Saldos WHERE BodegaId IS NULL)
            THROW 52195,'Una bodega vinculada está inactiva, es de tránsito o requiere ubicación para recibir el saldo.',1;

        UPDATE s SET ArticuloId=a.ArticuloId,ManejaSerial=a.ManejaSerial
        FROM #Saldos s JOIN inv.ArticuloInventarioExterno v
            ON v.EmpresaId=@EmpresaId AND v.Servidor=@ServidorOrigen AND v.[Base]=@BaseOrigen AND v.IdArticuloExterno=s.IdArticuloExterno
        JOIN inv.Articulo a WITH(HOLDLOCK) ON a.EmpresaId=v.EmpresaId AND a.ArticuloId=v.ArticuloId
            AND a.Activo=1 AND a.ManejaInventario=1 AND a.ManejaSerial=v.ManejaSerial
            AND a.ManejaLote=0 AND a.RequiereVencimiento=0
        WHERE v.Activo=1 AND v.ManejaLote=0 AND v.RequiereVencimiento=0;
        IF EXISTS(SELECT 1 FROM #Saldos WHERE ArticuloId IS NULL)
            THROW 52198,'Hay saldos de artículos sin vínculo activo o con controles de inventario incompatibles. Revisa el catálogo, las series, los lotes y los vencimientos.',1;
        CREATE UNIQUE INDEX UX_SaldoExterno_Local ON #Saldos(BodegaId,ArticuloId);

        CREATE TABLE #Series (
            UnidadGuid uniqueidentifier NOT NULL DEFAULT NEWID() PRIMARY KEY,
            IdArticuloExterno bigint NOT NULL,
            CodigoBodega nvarchar(30) COLLATE Latin1_General_100_CI_AS NOT NULL,
            Serial nvarchar(120) COLLATE DATABASE_DEFAULT NOT NULL,
            Motor nvarchar(120) COLLATE DATABASE_DEFAULT NULL,
            Vin nvarchar(120) COLLATE DATABASE_DEFAULT NULL,
            Chasis nvarchar(120) COLLATE DATABASE_DEFAULT NULL
        );
        IF EXISTS(SELECT 1 FROM OPENJSON(@SeriesJson)
            WITH(IdArticulo bigint,CodigoBodega nvarchar(max),Serial nvarchar(max),Motor nvarchar(max),Vin nvarchar(max),Chasis nvarchar(max))
            WHERE IdArticulo IS NULL OR IdArticulo<=0 OR NULLIF(TRIM(CodigoBodega),N'') IS NULL OR LEN(TRIM(CodigoBodega))>30
                OR NULLIF(TRIM(Serial),N'') IS NULL OR LEN(TRIM(Serial))>120
                OR LEN(TRIM(Motor))>120 OR LEN(TRIM(Vin))>120 OR LEN(TRIM(Chasis))>120)
            THROW 52199,'Hay una unidad sin identificación válida o con datos demasiado largos para Nexo.',1;
        INSERT #Series(IdArticuloExterno,CodigoBodega,Serial,Motor,Vin,Chasis)
        SELECT IdArticulo,TRIM(CodigoBodega),TRIM(Serial),
            NULLIF(TRIM(Motor),N''),NULLIF(TRIM(Vin),N''),NULLIF(TRIM(Chasis),N'')
        FROM OPENJSON(@SeriesJson)
            WITH(IdArticulo bigint,CodigoBodega nvarchar(30),Serial nvarchar(120),Motor nvarchar(120),Vin nvarchar(120),Chasis nvarchar(120));
        SET @Series=@@ROWCOUNT;
        CREATE INDEX IX_SerieExterna_Saldo ON #Series(IdArticuloExterno,CodigoBodega);
        IF EXISTS(SELECT 1 FROM #Series u LEFT JOIN #Saldos s
            ON s.IdArticuloExterno=u.IdArticuloExterno AND s.CodigoBodega=u.CodigoBodega
            WHERE ISNULL(s.ManejaSerial,0)=0)
            THROW 52199,'Hay unidades identificadas sin saldo serializado para la misma referencia y bodega.',1;
        IF EXISTS(
            SELECT 1 FROM #Saldos s
            WHERE s.ManejaSerial=1 AND
                (SELECT COUNT_BIG(*) FROM #Series u WHERE u.IdArticuloExterno=s.IdArticuloExterno AND u.CodigoBodega=s.CodigoBodega)<>s.Cantidad)
            THROW 52199,'La cantidad de unidades serializadas no coincide con el saldo de una referencia y bodega.',1;

        CREATE TABLE #Identificadores (
            UnidadGuid uniqueidentifier NOT NULL,
            Tipo varchar(20) COLLATE DATABASE_DEFAULT NOT NULL,
            Valor nvarchar(120) COLLATE DATABASE_DEFAULT NOT NULL
        );
        INSERT #Identificadores(UnidadGuid,Tipo,Valor)
        SELECT u.UnidadGuid,i.Tipo,i.Valor FROM #Series u
        CROSS APPLY (VALUES('SERIAL',u.Serial),('MOTOR',u.Motor),('VIN',u.Vin),('CHASIS',u.Chasis)) i(Tipo,Valor)
        WHERE i.Valor IS NOT NULL;
        IF EXISTS(SELECT 1 FROM #Identificadores GROUP BY Tipo,Valor HAVING COUNT_BIG(*)>1)
            OR EXISTS(SELECT 1 FROM #Identificadores i JOIN inv.UnidadIdentificador u
                ON u.EmpresaId=@EmpresaId AND u.Tipo=i.Tipo AND u.Valor=i.Valor)
            THROW 52199,'Hay identificadores de unidades repetidos en el origen o ya registrados en Nexo.',1;

        INSERT inv.SaldoInicialInventarioExterno(EmpresaId,Servidor,[Base],UsuarioId,PeriodoInventarioId,FechaContable,
            Correlacion,Movimientos,Unidades,Series,Valor)
        VALUES(@EmpresaId,@ServidorOrigen,@BaseOrigen,@UsuarioId,@PeriodoId,@FechaContable,@Correlation,@Movimientos,@Unidades,@Series,@Valor);
        SET @AperturaId=SCOPE_IDENTITY();
        DECLARE @Documento nvarchar(50)=CONCAT(N'SALDO-INICIAL-',@AperturaId);
        DECLARE @LineaId bigint,@BodegaId bigint,@ArticuloId bigint,@Cantidad decimal(20,6),@Costo decimal(20,8),@Operacion uniqueidentifier,
            @MovimientoInicialId bigint,@ValorOrigen decimal(20,4),@ValorEntrada decimal(20,4),@Ajuste decimal(20,4);
        DECLARE @Detalle table (MovimientoId bigint,Existencia decimal(20,6),Costo decimal(20,8),Valor decimal(20,4),YaExistia bit);
        DECLARE saldos CURSOR LOCAL FAST_FORWARD FOR
            SELECT LineaId,BodegaId,ArticuloId,Cantidad,CostoUnitario,ValorEntrada,Valor FROM #Saldos ORDER BY BodegaId,ArticuloId;
        OPEN saldos;
        FETCH NEXT FROM saldos INTO @LineaId,@BodegaId,@ArticuloId,@Cantidad,@Costo,@ValorEntrada,@ValorOrigen;
        WHILE @@FETCH_STATUS=0
        BEGIN
            SET @Bloqueo=CONCAT(N'INV:',@EmpresaId,N':',@BodegaId,N':',@ArticuloId);
            EXEC @ResultadoBloqueo=sys.sp_getapplock @Resource=@Bloqueo,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
            IF @ResultadoBloqueo<0 THROW 52191,'Hay un movimiento de inventario en curso para una referencia de la apertura.',1;
            IF EXISTS(SELECT 1 FROM inv.SaldoArticuloBodega WITH(HOLDLOCK)
                WHERE EmpresaId=@EmpresaId AND BodegaId=@BodegaId AND ArticuloId=@ArticuloId
                    AND (Existencia<>0 OR ValorTotal<>0 OR UltimoMovimientoId IS NOT NULL))
                OR EXISTS(SELECT 1 FROM inv.MovimientoInventario WITH(HOLDLOCK)
                    WHERE EmpresaId=@EmpresaId AND BodegaId=@BodegaId AND ArticuloId=@ArticuloId)
                OR EXISTS(SELECT 1 FROM inv.MovimientoInventarioArchivo WITH(HOLDLOCK)
                    WHERE EmpresaId=@EmpresaId AND BodegaId=@BodegaId AND ArticuloId=@ArticuloId)
            BEGIN
                SELECT @Error=CONCAT(N'La referencia ',a.Codigo,N' ya tiene saldo o movimientos en la bodega ',b.CodigoInventarioExterno,N'. No se cargó la apertura.')
                FROM inv.Articulo a JOIN inv.Bodega b ON b.EmpresaId=a.EmpresaId AND b.BodegaId=@BodegaId
                WHERE a.EmpresaId=@EmpresaId AND a.ArticuloId=@ArticuloId;
                THROW 52200,@Error,1;
            END;

            SET @Operacion=NEWID();
            DELETE @Detalle;
            INSERT @Detalle EXEC inv.usp_ContabilizarEntrada
                @EmpresaId=@EmpresaId,@BodegaId=@BodegaId,@ArticuloId=@ArticuloId,@PeriodoInventarioId=@PeriodoId,
                @FechaMovimiento=@Ahora,@FechaContable=@FechaContable,@TipoMovimiento='SALDO_INICIAL',
                @ModuloOrigen='INVENTARIO',@TipoDocumentoOrigen='SALDO_INICIAL_EXTERNO',@DocumentoOrigenId=@AperturaId,
                @DocumentoLineaOrigenId=@LineaId,@NumeroDocumento=@Documento,@CantidadEntrada=@Cantidad,
                @CostoUnitarioEntrada=@Costo,@IdempotencyKey=@Operacion,@UsuarioId=@UsuarioId,@CorrelationId=@Correlation;
            UPDATE s SET MovimientoId=d.MovimientoId FROM #Saldos s CROSS JOIN @Detalle d
            WHERE s.LineaId=@LineaId AND d.Existencia=@Cantidad AND d.Valor=@ValorEntrada AND d.YaExistia=0;
            IF @@ROWCOUNT<>1 THROW 52197,'El Kardex de Nexo no confirmó correctamente una línea del saldo inicial.',1;

            SET @Ajuste=@ValorOrigen-@ValorEntrada;
            IF @Ajuste>0
            BEGIN
                SELECT @MovimientoInicialId=MovimientoId FROM #Saldos WHERE LineaId=@LineaId;
                SET @Operacion=NEWID();
                DELETE @Detalle;
                INSERT @Detalle EXEC inv.usp_AjustarValorInventario
                    @EmpresaId=@EmpresaId,@BodegaId=@BodegaId,@ArticuloId=@ArticuloId,@PeriodoInventarioId=@PeriodoId,
                    @FechaMovimiento=@Ahora,@FechaContable=@FechaContable,@TipoDocumentoOrigen='SALDO_INICIAL_EXTERNO',
                    @DocumentoOrigenId=@AperturaId,@DocumentoLineaOrigenId=@LineaId,@NumeroDocumento=@Documento,
                    @ValorAjuste=@Ajuste,@IdempotencyKey=@Operacion,@UsuarioId=@UsuarioId,@CorrelationId=@Correlation,
                    @MovimientoRelacionadoId=@MovimientoInicialId;
                IF NOT EXISTS(SELECT 1 FROM @Detalle WHERE Existencia=@Cantidad AND Valor=@ValorOrigen AND YaExistia=0)
                    THROW 52197,'El ajuste por precisión del saldo inicial no confirmó el valor de origen.',1;
                SET @Movimientos+=1;
            END;
            FETCH NEXT FROM saldos INTO @LineaId,@BodegaId,@ArticuloId,@Cantidad,@Costo,@ValorEntrada,@ValorOrigen;
        END;
        CLOSE saldos;
        DEALLOCATE saldos;

        INSERT inv.UnidadSerializada(EmpresaId,UnidadGuid,ArticuloId,BodegaActualId)
        SELECT @EmpresaId,u.UnidadGuid,s.ArticuloId,s.BodegaId FROM #Series u
        JOIN #Saldos s ON s.IdArticuloExterno=u.IdArticuloExterno AND s.CodigoBodega=u.CodigoBodega;
        INSERT inv.UnidadIdentificador(EmpresaId,UnidadSerializadaId,Tipo,Valor)
        SELECT @EmpresaId,u.UnidadSerializadaId,i.Tipo,i.Valor FROM #Identificadores i
        JOIN inv.UnidadSerializada u ON u.EmpresaId=@EmpresaId AND u.UnidadGuid=i.UnidadGuid;
        INSERT inv.MovimientoInventarioUnidad(EmpresaId,MovimientoInventarioId,UnidadSerializadaId,EstadoPosterior,BodegaPosteriorId)
        SELECT @EmpresaId,s.MovimientoId,u.UnidadSerializadaId,'DISPONIBLE',s.BodegaId
        FROM #Series f JOIN #Saldos s ON s.IdArticuloExterno=f.IdArticuloExterno AND s.CodigoBodega=f.CodigoBodega
        JOIN inv.UnidadSerializada u ON u.EmpresaId=@EmpresaId AND u.UnidadGuid=f.UnidadGuid;
        IF @@ROWCOUNT<>@Series THROW 52199,'No se pudo asociar una unidad serializada con el Kardex del saldo inicial.',1;

        UPDATE inv.SaldoInicialInventarioExterno SET Aplicada=1,Movimientos=@Movimientos
        WHERE EmpresaId=@EmpresaId AND SaldoInicialInventarioExternoId=@AperturaId;
        INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,DocumentoNumero,ValoresPosteriores,AplicacionOrigen)
        VALUES(@EmpresaId,@UsuarioId,'SALDO_INICIAL_INVENTARIO_CARGADO','inv.SaldoInicialInventarioExterno',
            CONVERT(nvarchar(100),@AperturaId),@Documento,
            (SELECT @FechaContable fechaContable,@Movimientos movimientos,@Unidades unidades,@Series series,@Valor valor FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),
            'INVENTARIO');
        COMMIT TRANSACTION;
        SELECT @Movimientos Movimientos,@Unidades Unidades,@Series Series,@Valor Valor,CAST(0 AS bit) YaAplicado;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        IF ERROR_NUMBER() IN(2601,2627) THROW 52199,'El origen contiene registros repetidos o se registró un identificador de unidad en paralelo. No se cargó el saldo inicial.',1;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER TRIGGER inv.TR_MovimientoInventario_Seriales ON inv.MovimientoInventario AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS(SELECT 1 FROM inserted i JOIN inv.Articulo a ON a.EmpresaId=i.EmpresaId AND a.ArticuloId=i.ArticuloId WHERE a.ManejaSerial=1) RETURN;

    IF EXISTS
    (
        SELECT 1 FROM inserted i JOIN inv.Articulo a ON a.EmpresaId=i.EmpresaId AND a.ArticuloId=i.ArticuloId AND a.ManejaSerial=1
        WHERE COALESCE(NULLIF(i.CantidadEntrada,0),i.CantidadSalida)<>FLOOR(COALESCE(NULLIF(i.CantidadEntrada,0),i.CantidadSalida))
    ) THROW 51981,'Los movimientos serializados solo admiten cantidades enteras.',1;

    DECLARE @Asignadas TABLE
    (
        EmpresaId bigint,MovimientoInventarioId bigint,UnidadSerializadaId bigint,
        EstadoAnterior varchar(20),EstadoPosterior varchar(20),
        BodegaAnteriorId bigint,BodegaPosteriorId bigint,UbicacionAnteriorId bigint,UbicacionPosteriorId bigint
    );

    -- Traslados: la misma unidad acompana salida, transito y entrada a destino.
    INSERT @Asignadas
    SELECT i.EmpresaId,i.MovimientoInventarioId,u.UnidadSerializadaId,s.Estado,
        CASE WHEN i.TipoMovimiento='TRASLADO_ENTRADA' THEN 'DISPONIBLE' ELSE 'EN_TRANSITO' END,
        s.BodegaActualId,
        CASE WHEN i.TipoMovimiento='TRASLADO_SALIDA' THEN t.BodegaTransitoId
             WHEN i.TipoMovimiento='TRASLADO_SALIDA_TRANSITO' THEN NULL ELSE i.BodegaId END,
        s.UbicacionActualId,NULL
    FROM inserted i
    JOIN inv.TrasladoLineaUnidad u ON u.EmpresaId=i.EmpresaId AND u.TrasladoLineaId=i.DocumentoLineaOrigenId
    JOIN inv.UnidadSerializada s ON s.EmpresaId=u.EmpresaId AND s.UnidadSerializadaId=u.UnidadSerializadaId
    JOIN inv.Traslado t ON t.EmpresaId=i.EmpresaId AND t.TrasladoId=i.DocumentoOrigenId
    WHERE i.TipoDocumentoOrigen='TRASLADO';

    -- Devolucion al proveedor: la unidad sale definitivamente del inventario.
    INSERT @Asignadas
    SELECT i.EmpresaId,i.MovimientoInventarioId,u.UnidadSerializadaId,s.Estado,'DEVUELTA',s.BodegaActualId,NULL,s.UbicacionActualId,NULL
    FROM inserted i
    JOIN inv.DevolucionProveedorLineaUnidad u ON u.EmpresaId=i.EmpresaId AND u.DevolucionProveedorLineaId=i.DocumentoLineaOrigenId
    JOIN inv.DevolucionProveedorLinea l ON l.EmpresaId=u.EmpresaId AND l.DevolucionProveedorLineaId=u.DevolucionProveedorLineaId
    JOIN inv.RecepcionMercanciaUnidad ru ON ru.EmpresaId=l.EmpresaId AND ru.RecepcionMercanciaLineaId=l.RecepcionMercanciaLineaId AND ru.UnidadSerializadaId=u.UnidadSerializadaId
    JOIN inv.UnidadSerializada s ON s.EmpresaId=u.EmpresaId AND s.UnidadSerializadaId=u.UnidadSerializadaId
    WHERE i.TipoDocumentoOrigen='DEVOLUCION_PROVEEDOR';

    -- Devolucion de venta: solo pueden regresar unidades de la salida original.
    INSERT @Asignadas
    SELECT i.EmpresaId,i.MovimientoInventarioId,u.UnidadSerializadaId,s.Estado,'DISPONIBLE',s.BodegaActualId,i.BodegaId,s.UbicacionActualId,i.UbicacionId
    FROM inserted i
    JOIN inv.DevolucionVentaLineaUnidad u ON u.EmpresaId=i.EmpresaId AND u.DevolucionVentaLineaId=i.DocumentoLineaOrigenId
    JOIN inv.DevolucionVentaLinea l ON l.EmpresaId=u.EmpresaId AND l.DevolucionVentaLineaId=u.DevolucionVentaLineaId
    JOIN inv.MovimientoInventarioUnidad om ON om.EmpresaId=l.EmpresaId AND om.MovimientoInventarioId=l.MovimientoSalidaOriginalId AND om.UnidadSerializadaId=u.UnidadSerializadaId
    JOIN inv.UnidadSerializada s ON s.EmpresaId=u.EmpresaId AND s.UnidadSerializadaId=u.UnidadSerializadaId
    WHERE i.TipoDocumentoOrigen='DEVOLUCION_VENTA';

    -- Salidas ordinarias (venta, consumo o baja) preparadas por el procedimiento serializado.
    INSERT @Asignadas
    SELECT i.EmpresaId,i.MovimientoInventarioId,u.UnidadSerializadaId,s.Estado,
        CASE WHEN i.TipoMovimiento='VENTA' THEN 'VENDIDA' ELSE 'BAJA' END,
        s.BodegaActualId,NULL,s.UbicacionActualId,NULL
    FROM inserted i
    JOIN inv.SolicitudSalidaSerializada q ON q.EmpresaId=i.EmpresaId AND q.IdempotencyKey=i.IdempotencyKey AND q.Estado='PENDIENTE'
    JOIN inv.SolicitudSalidaSerializadaUnidad u ON u.EmpresaId=q.EmpresaId AND u.SolicitudSalidaSerializadaId=q.SolicitudSalidaSerializadaId
    JOIN inv.UnidadSerializada s ON s.EmpresaId=u.EmpresaId AND s.UnidadSerializadaId=u.UnidadSerializadaId
    WHERE i.CantidadSalida>0 AND i.TipoDocumentoOrigen NOT IN('TRASLADO','DEVOLUCION_PROVEEDOR','REVERSA_MOVIMIENTO');

    IF EXISTS
    (
        SELECT 1
        FROM inserted i JOIN inv.Articulo a ON a.EmpresaId=i.EmpresaId AND a.ArticuloId=i.ArticuloId AND a.ManejaSerial=1
        WHERE NOT (i.TipoDocumentoOrigen='RECEPCION_MERCANCIA' AND i.CantidadEntrada>0)
          AND i.TipoDocumentoOrigen<>'REVERSA_MOVIMIENTO'
          -- La apertura vincula sus unidades en la misma transacción del Kardex.
          AND NOT (i.TipoDocumentoOrigen='SALDO_INICIAL_EXTERNO' AND i.TipoMovimiento='SALDO_INICIAL' AND i.CantidadEntrada>0
              AND EXISTS(SELECT 1 FROM inv.SaldoInicialInventarioExterno a
                  WHERE a.EmpresaId=i.EmpresaId AND a.SaldoInicialInventarioExternoId=i.DocumentoOrigenId
                    AND a.Correlacion=i.CorrelationId AND a.PeriodoInventarioId=i.PeriodoInventarioId
                    AND a.FechaContable=i.FechaContable AND a.Aplicada=0))
          AND (SELECT COUNT(*) FROM @Asignadas x WHERE x.EmpresaId=i.EmpresaId AND x.MovimientoInventarioId=i.MovimientoInventarioId)
              <>CONVERT(int,COALESCE(NULLIF(i.CantidadEntrada,0),i.CantidadSalida))
    ) THROW 51982,'Debe asignar exactamente una unidad serializada por cada unidad del movimiento.',1;

    IF EXISTS
    (
        SELECT 1 FROM @Asignadas x
        JOIN inserted i ON i.EmpresaId=x.EmpresaId AND i.MovimientoInventarioId=x.MovimientoInventarioId
        JOIN inv.UnidadSerializada s ON s.EmpresaId=x.EmpresaId AND s.UnidadSerializadaId=x.UnidadSerializadaId
        WHERE s.ArticuloId<>i.ArticuloId OR
              (i.TipoMovimiento='TRASLADO_SALIDA' AND (s.Estado<>'DISPONIBLE' OR s.BodegaActualId<>i.BodegaId)) OR
              (i.TipoMovimiento='TRASLADO_ENTRADA_TRANSITO' AND (s.Estado<>'EN_TRANSITO' OR s.BodegaActualId<>i.BodegaId)) OR
              (i.TipoMovimiento='TRASLADO_SALIDA_TRANSITO' AND (s.Estado<>'EN_TRANSITO' OR s.BodegaActualId<>i.BodegaId)) OR
              (i.TipoMovimiento='TRASLADO_ENTRADA' AND s.Estado<>'EN_TRANSITO') OR
              (i.TipoDocumentoOrigen='DEVOLUCION_PROVEEDOR' AND (s.Estado<>'DISPONIBLE' OR s.BodegaActualId<>i.BodegaId)) OR
              (i.TipoDocumentoOrigen='DEVOLUCION_VENTA' AND s.Estado<>'VENDIDA') OR
              (i.CantidadSalida>0 AND i.TipoDocumentoOrigen NOT IN('TRASLADO','DEVOLUCION_PROVEEDOR','REVERSA_MOVIMIENTO') AND (s.Estado<>'DISPONIBLE' OR s.BodegaActualId<>i.BodegaId))
    ) THROW 51983,'Una unidad serializada no corresponde al articulo, estado o bodega del movimiento.',1;

    INSERT inv.MovimientoInventarioUnidad
    (EmpresaId,MovimientoInventarioId,UnidadSerializadaId,EstadoAnterior,EstadoPosterior,BodegaAnteriorId,BodegaPosteriorId,UbicacionAnteriorId,UbicacionPosteriorId)
    SELECT EmpresaId,MovimientoInventarioId,UnidadSerializadaId,EstadoAnterior,EstadoPosterior,BodegaAnteriorId,BodegaPosteriorId,UbicacionAnteriorId,UbicacionPosteriorId
    FROM @Asignadas;

    UPDATE s SET Estado=x.EstadoPosterior,BodegaActualId=x.BodegaPosteriorId,UbicacionActualId=x.UbicacionPosteriorId
    FROM inv.UnidadSerializada s
    JOIN @Asignadas x ON x.EmpresaId=s.EmpresaId AND x.UnidadSerializadaId=s.UnidadSerializadaId;

    UPDATE q SET Estado='CONSUMIDA',ConsumidoEnUtc=SYSUTCDATETIME()
    FROM inv.SolicitudSalidaSerializada q JOIN inserted i ON i.EmpresaId=q.EmpresaId AND i.IdempotencyKey=q.IdempotencyKey
    WHERE q.Estado='PENDIENTE';
END;
GO

IF NOT EXISTS(SELECT 1 FROM core.SchemaMigration WHERE MigrationId='106_saldo_inicial_inventario_externo')
    INSERT core.SchemaMigration(MigrationId,Descripcion)
    VALUES('106_saldo_inicial_inventario_externo',N'Apertura operativa del saldo inicial externo con Kardex y unidades serializadas');
COMMIT TRANSACTION;
GO
