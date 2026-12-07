SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
DECLARE @BypassAnterior sql_variant=SESSION_CONTEXT(N'BypassRls');
BEGIN TRY
    EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WITH(UPDLOCK,HOLDLOCK)
                   WHERE MigrationId='103_nexo_inventory_accounting_only')
    BEGIN
        IF EXISTS(SELECT 1 FROM core.ZeusEnvio WITH(UPDLOCK,HOLDLOCK)
                  WHERE InventarioNativo=1 AND Estado='ENVIANDO')
            THROW 52167,'Hay una entrada de inventario en envío. Confirma su estado antes de cambiar la integración.',1;

        UPDATE core.ZeusConfiguracion
        SET Configuracion=JSON_MODIFY(Configuracion,'$.EntradasDesdeInventario',NULL),
            Version=Version+1,ActualizadoEnUtc=SYSUTCDATETIME()
        WHERE JSON_VALUE(Configuracion,'$.EntradasDesdeInventario') IS NOT NULL;

        DECLARE @Cambio TABLE(EmpresaId bigint,EnvioId bigint,Estado varchar(20));
        UPDATE core.ZeusEnvio
        SET InventarioNativo=0,SnapshotInventario=NULL,Estado='REQUIERE_REVISION',
            Error=N'Entrada registrada en Nexo. Reintenta el envío del comprobante a contabilidad.',
            ActualizadoEnUtc=SYSUTCDATETIME()
        OUTPUT inserted.EmpresaId,inserted.ZeusEnvioId,inserted.Estado INTO @Cambio
        WHERE InventarioNativo=1 AND Intentos=0 AND Estado IN('PENDIENTE','REQUIERE_REVISION','RECHAZADO')
          AND ConsecutivoInventario IS NULL AND Fuente IS NULL AND Documento IS NULL;

        -- Antes de reutilizar una entrada con intentos previos debe confirmarse su resultado.
        UPDATE core.ZeusEnvio
        SET Estado='INCIERTO',Error=N'Confirma el resultado del envío anterior en Seguimiento.',
            ActualizadoEnUtc=SYSUTCDATETIME()
        OUTPUT inserted.EmpresaId,inserted.ZeusEnvioId,inserted.Estado INTO @Cambio
        WHERE InventarioNativo=1 AND Estado IN('PENDIENTE','REQUIERE_REVISION','RECHAZADO');

        INSERT audit.Evento(EmpresaId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
        SELECT c.EmpresaId,'ZEUS_CAMBIO_RUTA_ENTRADA','core.ZeusEnvio',CONVERT(nvarchar(100),c.EnvioId),
               (SELECT c.Estado estado FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'ZEUS'
        FROM @Cambio c;

        INSERT core.SchemaMigration(MigrationId,Descripcion)
        VALUES('103_nexo_inventory_accounting_only',N'Inventario operado en Nexo con envío del comprobante a contabilidad');
    END;
    COMMIT TRANSACTION;
    EXEC sys.sp_set_session_context @key=N'BypassRls',@value=@BypassAnterior;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    EXEC sys.sp_set_session_context @key=N'BypassRls',@value=@BypassAnterior;
    THROW;
END CATCH;
GO
