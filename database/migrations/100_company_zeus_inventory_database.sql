SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WHERE MigrationId = '100_company_zeus_inventory_database')
BEGIN
    ALTER TABLE core.ZeusConexion ADD BaseDatosInventario sysname NULL;

    INSERT core.SchemaMigration (MigrationId, Descripcion)
    VALUES ('100_company_zeus_inventory_database', N'Base de datos de inventario en la conexión por empresa');
END;
COMMIT;
GO
