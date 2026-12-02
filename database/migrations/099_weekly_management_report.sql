SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WHERE MigrationId = '099_weekly_management_report')
BEGIN
    CREATE TABLE core.InformeSemanalEmpresa (
        EmpresaId bigint NOT NULL CONSTRAINT PK_InformeSemanalEmpresa PRIMARY KEY,
        Version bigint NOT NULL,
        Correspondencias nvarchar(max) NOT NULL,
        ActualizadoPor bigint NOT NULL,
        ActualizadoEnUtc datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_InformeSemanalEmpresa_Empresa FOREIGN KEY (EmpresaId) REFERENCES core.Empresa(EmpresaId),
        CONSTRAINT FK_InformeSemanalEmpresa_Usuario FOREIGN KEY (ActualizadoPor) REFERENCES seg.Usuario(UsuarioId),
        CONSTRAINT CK_InformeSemanalEmpresa_Datos CHECK (Version > 0 AND ISJSON(Correspondencias) = 1)
    );

    CREATE TABLE core.InformeSemanalPeriodo (
        EmpresaId bigint NOT NULL,
        Tipo char(1) NOT NULL,
        Fecha date NOT NULL,
        Domingos bit NOT NULL,
        Valores nvarchar(max) NOT NULL,
        ActualizadoPor bigint NOT NULL,
        ActualizadoEnUtc datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_InformeSemanalPeriodo PRIMARY KEY (EmpresaId, Tipo, Fecha, Domingos),
        CONSTRAINT FK_InformeSemanalPeriodo_Empresa FOREIGN KEY (EmpresaId) REFERENCES core.InformeSemanalEmpresa(EmpresaId),
        CONSTRAINT FK_InformeSemanalPeriodo_Usuario FOREIGN KEY (ActualizadoPor) REFERENCES seg.Usuario(UsuarioId),
        CONSTRAINT CK_InformeSemanalPeriodo_Datos CHECK (ISJSON(Valores) = 1 AND (Tipo = 'C' OR (Tipo = 'M' AND DAY(Fecha) = 1)))
    );

    EXEC(N'ALTER SECURITY POLICY seg.EmpresaSecurityPolicy
        ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.InformeSemanalEmpresa,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.InformeSemanalEmpresa AFTER INSERT,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.InformeSemanalEmpresa AFTER UPDATE,
        ADD FILTER PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.InformeSemanalPeriodo,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.InformeSemanalPeriodo AFTER INSERT,
        ADD BLOCK PREDICATE seg.fn_EmpresaAccess(EmpresaId) ON core.InformeSemanalPeriodo AFTER UPDATE;');

    INSERT seg.Permiso (Codigo, Modulo, Accion, Nombre, EsCritico)
    SELECT p.Codigo, 'INFORMES', p.Accion, p.Nombre, 0
    FROM (VALUES
        ('INFORMES.SEMANAL.CONSULTAR', 'CONSULTAR', N'Consultar, imprimir y descargar el reporte semanal'),
        ('INFORMES.SEMANAL.EDITAR', 'EDITAR', N'Editar metas y datos complementarios del reporte semanal')
    ) p(Codigo, Accion, Nombre)
    WHERE NOT EXISTS (SELECT 1 FROM seg.Permiso actual WHERE actual.Codigo = p.Codigo);

    INSERT seg.RolPermiso (RolId, PermisoId)
    SELECT r.RolId, p.PermisoId FROM seg.Rol r CROSS JOIN seg.Permiso p
    WHERE r.Codigo IN ('ADMIN', 'CONTADOR') AND p.Codigo IN ('INFORMES.SEMANAL.CONSULTAR', 'INFORMES.SEMANAL.EDITAR')
      AND NOT EXISTS (SELECT 1 FROM seg.RolPermiso rp WHERE rp.RolId = r.RolId AND rp.PermisoId = p.PermisoId);

    INSERT core.SchemaMigration (MigrationId, Descripcion)
    VALUES ('099_weekly_management_report', N'Metas, correspondencias Zeus, capturas y permisos del reporte semanal');
END;
COMMIT;
GO
