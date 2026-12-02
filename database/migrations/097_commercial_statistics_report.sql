SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS(SELECT 1 FROM core.SchemaMigration WHERE MigrationId='097_commercial_statistics_report')
BEGIN
    INSERT seg.Permiso(Codigo,Modulo,Accion,Nombre,EsCritico)
    SELECT 'INFORMES.COMPRAS_VENTAS.CONSULTAR','INFORMES','CONSULTAR',N'Consultar, imprimir y descargar estadístico de compras y ventas',0
    WHERE NOT EXISTS(SELECT 1 FROM seg.Permiso WHERE Codigo='INFORMES.COMPRAS_VENTAS.CONSULTAR');
    INSERT seg.RolPermiso(RolId,PermisoId)
    SELECT r.RolId,p.PermisoId FROM seg.Rol r CROSS JOIN seg.Permiso p
    WHERE r.Codigo IN('ADMIN','CONTADOR') AND p.Codigo='INFORMES.COMPRAS_VENTAS.CONSULTAR'
      AND NOT EXISTS(SELECT 1 FROM seg.RolPermiso rp WHERE rp.RolId=r.RolId AND rp.PermisoId=p.PermisoId);
    INSERT core.SchemaMigration(MigrationId,Descripcion) VALUES('097_commercial_statistics_report',N'Permiso de estadístico comercial por punto de venta de Nexo');
END;
COMMIT;
GO
