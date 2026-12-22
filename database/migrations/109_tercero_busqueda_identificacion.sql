SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WITH (UPDLOCK,HOLDLOCK)
               WHERE MigrationId='109_tercero_busqueda_identificacion')
BEGIN
    -- La importación identifica al tercero antes de comparar el tipo de documento.
    -- Acota los bloqueos de rango de UPDLOCK, HOLDLOCK al número de cada empresa.
    IF CONVERT(int,SERVERPROPERTY('EngineEdition')) IN (3,5,8)
        EXEC(N'CREATE NONCLUSTERED INDEX IX_Tercero_Empresa_Numero
            ON ter.Tercero(EmpresaId,NumeroIdentificacion) INCLUDE(TipoIdentificacion)
            WITH (ONLINE=ON, MAXDOP=1)');
    ELSE
        CREATE NONCLUSTERED INDEX IX_Tercero_Empresa_Numero
            ON ter.Tercero(EmpresaId,NumeroIdentificacion) INCLUDE(TipoIdentificacion);

    INSERT core.SchemaMigration(MigrationId,Descripcion)
    VALUES('109_tercero_busqueda_identificacion',N'Búsqueda de terceros por empresa y número en la importación de clientes');
END;
COMMIT TRANSACTION;
GO
