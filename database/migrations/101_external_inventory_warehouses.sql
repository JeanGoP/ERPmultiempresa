SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM core.SchemaMigration WHERE MigrationId = '101_external_inventory_warehouses')
BEGIN
    ALTER TABLE inv.Bodega ADD
        ServidorInventarioExterno nvarchar(150) NULL,
        BaseInventarioExterno sysname NULL,
        CodigoInventarioExterno nvarchar(30) COLLATE Latin1_General_100_CI_AS NULL;

    EXEC(N'ALTER TABLE inv.Bodega ADD CONSTRAINT CK_Bodega_InventarioExterno CHECK (
         (ServidorInventarioExterno IS NULL AND BaseInventarioExterno IS NULL AND CodigoInventarioExterno IS NULL)
         OR (ServidorInventarioExterno IS NOT NULL AND BaseInventarioExterno IS NOT NULL AND CodigoInventarioExterno IS NOT NULL));');
    EXEC(N'CREATE UNIQUE INDEX UX_Bodega_InventarioExterno
        ON inv.Bodega(EmpresaId, ServidorInventarioExterno, BaseInventarioExterno, CodigoInventarioExterno)
        WHERE CodigoInventarioExterno IS NOT NULL;');

    INSERT core.SchemaMigration (MigrationId, Descripcion)
    VALUES ('101_external_inventory_warehouses', N'Vinculos explícitos de bodegas con el catálogo de inventario externo');
END;
COMMIT;
GO
