SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WITH(UPDLOCK,HOLDLOCK)
               WHERE MigrationId='104_zeus_inventory_article_tracking')
BEGIN
    CREATE TABLE core.ZeusArticuloEnvio (
        EmpresaId bigint NOT NULL,
        IntentoId uniqueidentifier NOT NULL,
        Codigo nvarchar(50) NOT NULL,
        Descripcion nvarchar(1000) NOT NULL,
        Presentacion nvarchar(150) NULL,
        Origen varchar(15) NOT NULL,
        Referencia nvarchar(120) NULL,
        Estado varchar(24) NOT NULL,
        Detalle nvarchar(1000) NULL,
        FechaUtc datetime2 NOT NULL CONSTRAINT DF_ZeusArticuloEnvio_FechaUtc DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_ZeusArticuloEnvio PRIMARY KEY (EmpresaId,IntentoId,Codigo),
        CONSTRAINT FK_ZeusArticuloEnvio_Empresa FOREIGN KEY(EmpresaId) REFERENCES core.Empresa(EmpresaId),
        CONSTRAINT CK_ZeusArticuloEnvio_Origen CHECK (Origen IN('MAESTROS','ENTRADA_XML')),
        CONSTRAINT CK_ZeusArticuloEnvio_Estado CHECK (Estado IN('EN_PROCESO','CONFIRMADO','YA_EXISTIA','REQUIERE_REVISION'))
    );
    CREATE INDEX IX_ZeusArticuloEnvio_Seguimiento
        ON core.ZeusArticuloEnvio(EmpresaId,FechaUtc DESC,IntentoId DESC,Codigo);
    EXEC(N'ALTER SECURITY POLICY seg.EmpresaSecurityPolicy
        ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.ZeusArticuloEnvio,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.ZeusArticuloEnvio AFTER INSERT,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.ZeusArticuloEnvio AFTER UPDATE;');
    INSERT core.SchemaMigration(MigrationId,Descripcion)
    VALUES('104_zeus_inventory_article_tracking',N'Seguimiento por empresa de las altas de artículos en inventario externo');
END;
COMMIT;
GO
