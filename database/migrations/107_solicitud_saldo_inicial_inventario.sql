SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS(SELECT 1 FROM core.SchemaMigration WITH(UPDLOCK,HOLDLOCK)
              WHERE MigrationId='107_solicitud_saldo_inicial_inventario')
BEGIN
    CREATE TABLE inv.SolicitudSaldoInicialInventario (
        EmpresaId bigint NOT NULL,
        SolicitudId uniqueidentifier NOT NULL,
        FechaContable date NOT NULL,
        UsuarioId bigint NOT NULL,
        Servidor nvarchar(150) COLLATE Latin1_General_100_CI_AS NOT NULL,
        [Base] nvarchar(128) COLLATE Latin1_General_100_CI_AS NOT NULL,
        Estado varchar(24) NOT NULL,
        Token uniqueidentifier NULL,
        OcupadaHastaUtc datetime2(7) NULL,
        Resultado nvarchar(max) NULL,
        Error nvarchar(1500) NULL,
        ActualizadoEnUtc datetime2(7) NOT NULL
            CONSTRAINT DF_SolicitudSaldoInicialInventario_Actualizado DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_SolicitudSaldoInicialInventario PRIMARY KEY(EmpresaId),
        CONSTRAINT FK_SolicitudSaldoInicialInventario_Empresa FOREIGN KEY(EmpresaId) REFERENCES core.Empresa(EmpresaId),
        CONSTRAINT FK_SolicitudSaldoInicialInventario_Usuario FOREIGN KEY(UsuarioId) REFERENCES seg.Usuario(UsuarioId),
        CONSTRAINT CK_SolicitudSaldoInicialInventario_Estado
            CHECK(Estado IN('PENDIENTE','PROCESANDO','COMPLETADO','REQUIERE_REVISION')),
        CONSTRAINT CK_SolicitudSaldoInicialInventario_Resultado CHECK(Resultado IS NULL OR ISJSON(Resultado)=1)
    );
    CREATE INDEX IX_SolicitudSaldoInicialInventario_Trabajo
        ON inv.SolicitudSaldoInicialInventario(Estado,OcupadaHastaUtc,ActualizadoEnUtc)
        INCLUDE(SolicitudId);
    EXEC(N'ALTER SECURITY POLICY seg.EmpresaSecurityPolicy
        ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.SolicitudSaldoInicialInventario,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.SolicitudSaldoInicialInventario AFTER INSERT,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON inv.SolicitudSaldoInicialInventario AFTER UPDATE;');
    INSERT core.SchemaMigration(MigrationId,Descripcion)
    VALUES('107_solicitud_saldo_inicial_inventario',N'Solicitud durable y seguimiento de la apertura de inventario por empresa');
END;
COMMIT TRANSACTION;
GO
