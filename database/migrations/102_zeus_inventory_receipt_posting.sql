SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WHERE MigrationId='102_zeus_inventory_receipt_posting')
BEGIN
    ALTER TABLE core.ZeusEnvio ADD
        InventarioNativo bit NOT NULL CONSTRAINT DF_ZeusEnvio_InventarioNativo DEFAULT 0,
        SnapshotInventario nvarchar(max) NULL,
        ConsecutivoInventario numeric(18,0) NULL;

    EXEC(N'ALTER TABLE core.ZeusEnvio ADD CONSTRAINT CK_ZeusEnvio_InventarioNativo CHECK (
      (InventarioNativo=0 AND SnapshotInventario IS NULL AND ConsecutivoInventario IS NULL)
      OR (InventarioNativo=1 AND Snapshot IS NULL
        AND (SnapshotInventario IS NULL OR ISJSON(SnapshotInventario)=1)
        AND (ConsecutivoInventario IS NULL OR ConsecutivoInventario>0)
        AND (Estado<>''CONTABILIZADO'' OR ConsecutivoInventario IS NOT NULL)));');

    INSERT core.SchemaMigration(MigrationId,Descripcion)
      VALUES('102_zeus_inventory_receipt_posting',N'Ruta única de integración para entradas contabilizadas desde inventario');
END;
COMMIT;
GO
