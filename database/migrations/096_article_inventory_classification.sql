SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
BEGIN TRANSACTION;
IF COL_LENGTH('inv.Articulo','TipoInventario') IS NULL
    EXEC(N'ALTER TABLE inv.Articulo ADD TipoInventario varchar(20) NOT NULL CONSTRAINT DF_Articulo_TipoInventario DEFAULT ''SIN_CLASIFICAR'' WITH VALUES');
IF COL_LENGTH('inv.Articulo','MarcaId') IS NULL
    EXEC(N'ALTER TABLE inv.Articulo ADD MarcaId bigint NULL');
IF NOT EXISTS(SELECT 1 FROM sys.check_constraints WHERE name='CK_Articulo_TipoInventario' AND parent_object_id=OBJECT_ID('inv.Articulo'))
    EXEC(N'ALTER TABLE inv.Articulo ADD CONSTRAINT CK_Articulo_TipoInventario CHECK(TipoInventario IN(''SIN_CLASIFICAR'',''MOTO'',''ELECTRO'',''REPUESTO'',''OTRO''))');
IF NOT EXISTS(SELECT 1 FROM sys.foreign_keys WHERE name='FK_Articulo_Marca' AND parent_object_id=OBJECT_ID('inv.Articulo'))
    EXEC(N'ALTER TABLE inv.Articulo ADD CONSTRAINT FK_Articulo_Marca FOREIGN KEY(EmpresaId,MarcaId) REFERENCES inv.Marca(EmpresaId,MarcaId)');
-- Sólo copia categorías y marcas ya confirmadas de la referencia exacta de la misma empresa.
-- La ausencia de datos permanece explícita; no se infiere por serial, texto parcial ni proveedor.
DECLARE @PreviousBypass sql_variant=SESSION_CONTEXT(N'BypassRls');
EXEC sys.sp_set_session_context @key=N'BypassRls',@value=1;
EXEC(N'UPDATE a SET TipoInventario=CASE UPPER(LTRIM(RTRIM(c.Categoria))) COLLATE Latin1_General_100_CI_AI
    WHEN ''MOTO'' THEN ''MOTO'' WHEN ''MOTOS'' THEN ''MOTO'' WHEN ''MOTOCICLETAS'' THEN ''MOTO''
    WHEN ''ELECTRO'' THEN ''ELECTRO'' WHEN ''ELECTRODOMESTICO'' THEN ''ELECTRO'' WHEN ''ELECTRODOMESTICOS'' THEN ''ELECTRO''
    WHEN ''REPUESTO'' THEN ''REPUESTO'' WHEN ''REPUESTOS'' THEN ''REPUESTO'' ELSE a.TipoInventario END,
    MarcaId=COALESCE(a.MarcaId,m.MarcaId)
  FROM inv.Articulo a JOIN inv.CatalogoMarcaDescripcion c ON c.EmpresaId=a.EmpresaId AND c.Referencia=a.Codigo AND c.Habilitada=1
  JOIN inv.Marca m ON m.EmpresaId=c.EmpresaId AND m.MarcaId=c.MarcaId AND m.Activa=1
  WHERE a.TipoInventario=''SIN_CLASIFICAR'';');
EXEC sys.sp_set_session_context @key=N'BypassRls',@value=@PreviousBypass;
GO
CREATE OR ALTER PROCEDURE inv.usp_GuardarArticulo
    @EmpresaId bigint,@Codigo nvarchar(50),@Descripcion nvarchar(300),@Tipo varchar(20),@UnidadBaseId bigint,
    @ManejaInventario bit,@ManejaLote bit=0,@ManejaSerial bit=0,@RequiereVencimiento bit=0,
    @PesoBaseKg decimal(20,8)=NULL,@VolumenBaseM3 decimal(20,10)=NULL,@UsuarioId bigint,
    @PorcentajeIvaVenta decimal(9,4)=NULL,@PrecioListaConIva decimal(18,2)=NULL,
    @TipoInventario varchar(20)=NULL,@MarcaId bigint=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @Tipo NOT IN('INVENTARIO','SERVICIO','ACTIVO_FIJO','CONCEPTO') THROW 52003,'El tipo de articulo no es valido.',1;
    IF @Tipo='SERVICIO' AND @ManejaInventario=1 THROW 52004,'Un servicio no puede manejar inventario.',1;
    IF @PorcentajeIvaVenta IS NOT NULL AND (@PorcentajeIvaVenta<0 OR @PorcentajeIvaVenta>100) THROW 52031,'El IVA de venta debe estar entre 0 y 100 por ciento.',1;
    IF @PrecioListaConIva IS NOT NULL AND @PrecioListaConIva<=0 THROW 52032,'El precio de lista con IVA debe ser positivo.',1;
    IF @TipoInventario IS NOT NULL AND @TipoInventario NOT IN('SIN_CLASIFICAR','MOTO','ELECTRO','REPUESTO','OTRO') THROW 52470,'Selecciona un tipo de inventario valido.',1;
    IF @MarcaId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM inv.Marca WHERE EmpresaId=@EmpresaId AND MarcaId=@MarcaId) THROW 52471,'La marca no pertenece a esta empresa.',1;
    IF NOT EXISTS(SELECT 1 FROM inv.UnidadMedida WHERE EmpresaId=@EmpresaId AND UnidadMedidaId=@UnidadBaseId AND Activa=1) THROW 52005,'La unidad base no existe o esta inactiva.',1;
    BEGIN TRANSACTION; DECLARE @Id bigint,@Creado bit=0;
    SELECT @Id=ArticuloId FROM inv.Articulo WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@EmpresaId AND Codigo=@Codigo;
    IF @Id IS NULL
    BEGIN
        INSERT inv.Articulo(EmpresaId,Codigo,Descripcion,Tipo,ManejaInventario,UnidadBaseId,ManejaLote,ManejaSerial,RequiereVencimiento,PesoBaseKg,VolumenBaseM3,PorcentajeIvaVenta,PrecioListaConIva,TipoInventario,MarcaId)
        VALUES(@EmpresaId,@Codigo,@Descripcion,@Tipo,@ManejaInventario,@UnidadBaseId,@ManejaLote,@ManejaSerial,@RequiereVencimiento,@PesoBaseKg,@VolumenBaseM3,@PorcentajeIvaVenta,@PrecioListaConIva,COALESCE(@TipoInventario,'SIN_CLASIFICAR'),@MarcaId);
        SET @Id=SCOPE_IDENTITY(); SET @Creado=1;
    END
    ELSE UPDATE inv.Articulo SET Descripcion=@Descripcion,Tipo=@Tipo,ManejaInventario=@ManejaInventario,
        UnidadBaseId=@UnidadBaseId,ManejaLote=@ManejaLote,ManejaSerial=@ManejaSerial,RequiereVencimiento=@RequiereVencimiento,
        PesoBaseKg=@PesoBaseKg,VolumenBaseM3=@VolumenBaseM3,PorcentajeIvaVenta=@PorcentajeIvaVenta,PrecioListaConIva=@PrecioListaConIva,
        TipoInventario=COALESCE(@TipoInventario,TipoInventario),MarcaId=COALESCE(@MarcaId,MarcaId),Activo=1 WHERE EmpresaId=@EmpresaId AND ArticuloId=@Id;
    IF NOT EXISTS(SELECT 1 FROM inv.ArticuloUnidad WHERE EmpresaId=@EmpresaId AND ArticuloId=@Id AND UnidadMedidaId=@UnidadBaseId)
        INSERT inv.ArticuloUnidad(EmpresaId,ArticuloId,UnidadMedidaId,FactorAUnidadBase,EsUnidadCompra,EsUnidadVenta) VALUES(@EmpresaId,@Id,@UnidadBaseId,1,1,1);
    INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,AplicacionOrigen)
    VALUES(@EmpresaId,@UsuarioId,CASE WHEN @Creado=1 THEN 'ARTICULO_CREADO' ELSE 'ARTICULO_ACTUALIZADO' END,'inv.Articulo',CONVERT(nvarchar(100),@Id),'MAESTROS');
    COMMIT; SELECT @Id ArticuloId,@Creado Creado;
END;
GO
IF NOT EXISTS(SELECT 1 FROM core.SchemaMigration WHERE MigrationId='096_article_inventory_classification')
BEGIN
    INSERT seg.Permiso(Codigo,Modulo,Accion,Nombre,EsCritico)
    SELECT 'INVENTARIO.CONSOLIDADO.CONSULTAR','INVENTARIO','CONSULTAR',N'Consultar, imprimir y descargar inventario consolidado',0
    WHERE NOT EXISTS(SELECT 1 FROM seg.Permiso WHERE Codigo='INVENTARIO.CONSOLIDADO.CONSULTAR');
    INSERT seg.RolPermiso(RolId,PermisoId)
    SELECT r.RolId,p.PermisoId FROM seg.Rol r CROSS JOIN seg.Permiso p
    WHERE r.Codigo IN('ADMIN','CONTADOR') AND p.Codigo='INVENTARIO.CONSOLIDADO.CONSULTAR'
      AND NOT EXISTS(SELECT 1 FROM seg.RolPermiso rp WHERE rp.RolId=r.RolId AND rp.PermisoId=p.PermisoId);
    INSERT core.SchemaMigration(MigrationId,Descripcion) VALUES('096_article_inventory_classification',N'Tipo comercial de inventario y marca explícita por artículo y empresa');
END;
COMMIT;
GO
