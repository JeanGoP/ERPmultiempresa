# Puntos de venta y fuentes automáticas de Zeus

Cada bodega activa de Zeus Inventario es un punto de venta de la empresa. En **Inventario → Bodegas** se consulta el catálogo y se pueden ajustar las opciones locales de ubicaciones y tránsito. El nombre, el código y el estado vienen de Zeus. Nexo solo lee ese catálogo externo.

La primera carga de la empresa sincroniza los puntos si el usuario administra inventario o permisos. **Actualizar catálogo** repite la sincronización. Si no hay conexión de inventario, revísala en **Empresas → Conexiones SQL**. Los demás usuarios pueden elegir las bodegas ya sincronizadas. Las bajas se conservan para consulta histórica.

## Configuración de empresa

En **Integración contable → Configuración de empresa** se definen las fuentes y los medios de pago.

- La fuente general de entrada de mercancía aplica a toda la empresa. En cada entrada se eligen las bodegas de destino. Si hay varias, cada línea conserva su destino y la entrada usa la fuente general. Si se desactiva esta opción, una entrada de bodega única puede usar la regla anterior.
- Facturación, recibos, egresos y notas de cartera usan el punto de venta elegido. Los traslados toman la fuente de la bodega de origen. Para cada bodega y movimiento se configura la fuente, la serie, la unidad de negocio y el tipo de documento. Las cuentas de caja y banco se asignan por bodega y medio de pago.
- La fuente y la serie deben existir en Zeus. Los comprobantes ya preparados conservan los valores guardados al preparar el envío.
- **Fuentes anteriores sin bodega** muestra reglas pendientes de asociar. Para usarlas, configura la regla en la bodega correspondiente. Guardar las demás reglas conserva las anteriores.

## Compatibilidad con documentos anteriores

La migración 108 crea la vista inv.vPuntoVentaBodega y el procedimiento inv.usp_SincronizarPuntosBodega. Se conserva SucursalId como identificador interno para las claves históricas y los contratos de la API. Cada bodega vinculada tiene una clave propia. Si varias compartían una clave, cada una recibe una copia independiente de sus fuentes y cuentas. Una clave anterior sin vínculo solo se recupera automáticamente si coinciden código y nombre. La migración convierte una combinación única y válida de entrada en fuente general si la empresa aún no tenía una.

La sincronización identifica cada bodega por empresa, servidor, base de inventario y código de Zeus. Los cambios de nombre y las bajas conservan la identidad. La actualización se registra en auditoría y no modifica existencias ni documentos.
