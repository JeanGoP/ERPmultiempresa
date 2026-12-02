SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS(SELECT 1 FROM core.SchemaMigration WHERE MigrationId='098_sales_profitability_report')
BEGIN
    INSERT seg.Permiso(Codigo,Modulo,Accion,Nombre,EsCritico)
    SELECT 'INFORMES.VENTAS.CONSULTAR','INFORMES','CONSULTAR',N'Consultar, imprimir y descargar ventas y baja utilidad',0
    WHERE NOT EXISTS(SELECT 1 FROM seg.Permiso WHERE Codigo='INFORMES.VENTAS.CONSULTAR');
    INSERT seg.RolPermiso(RolId,PermisoId)
    SELECT r.RolId,p.PermisoId FROM seg.Rol r CROSS JOIN seg.Permiso p
    WHERE r.Codigo IN('ADMIN','CONTADOR') AND p.Codigo='INFORMES.VENTAS.CONSULTAR'
      AND NOT EXISTS(SELECT 1 FROM seg.RolPermiso rp WHERE rp.RolId=r.RolId AND rp.PermisoId=p.PermisoId);
    INSERT core.SchemaMigration(MigrationId,Descripcion) VALUES('098_sales_profitability_report',N'Permiso de informe de ventas y baja utilidad con margen al consultar');
END;
COMMIT;
GO
