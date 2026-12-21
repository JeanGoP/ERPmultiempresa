# Fuentes automáticas de Zeus

Integración contable → Configuración de empresa permite definir una fuente general para las entradas de mercancía. Al activarla, se guardan la fuente, la serie, la unidad de negocio y el tipo de documento una sola vez para toda la empresa. En la entrada se elige la bodega que recibe el inventario.

En Fuentes por sucursal, cada fila define la sucursal, el movimiento, la fuente, la serie, la unidad de negocio y el tipo de documento. Las reglas antiguas sin unidad de negocio o tipo propios heredan los valores generales anteriores. Si la fuente general de entradas se desactiva, Nexo vuelve a usar la configuración de entradas previamente guardada.

Las sucursales se crean en Datos maestros → Sucursales (código, nombre y estado). Las reglas seleccionan una sucursal activa de la empresa mediante su ID; no admiten nombres libres ni IDs de otras empresas. Se pueden editar sucursales, pero no desactivar las que tengan reglas asignadas. La administración requiere el permiso de administración de seguridad. Una asignación antigua por nombre debe guardarse con el selector antes de renombrar esa sucursal.

- Una fuente general de Entrada de mercancía activa se usa para todas las bodegas de la empresa. Las fuentes de los demás movimientos se resuelven por sucursal y movimiento.
- Una sucursal puede tener varias bodegas. Cada bodega se asigna a una sucursal activa desde Datos maestros → Bodegas → Editar. No se infieren asignaciones para bodegas existentes.
- Al contabilizar, todas las bodegas deben tener sucursal. Si hay una sola sucursal entre todas las líneas, se toma automáticamente. Si hay varias, el formulario exige seleccionar cuál registra la entrada entre las participantes. El servidor vuelve a comprobar la distribución en la misma transacción del ERP.
- La sucursal con la que se registró la entrada queda guardada en `inv.RecepcionMercancia.SucursalId`, independiente de traslados o reasignaciones posteriores de bodegas.
- Los comprobantes de entrada ya preparados conservan la fuente y la serie registradas al preparar el envío.
- Las antiguas listas de usuarios se conservan solo para leer snapshots históricos; no se usan al resolver fuentes nuevas y se vacían al guardar configuración. No cambia los permisos de contabilización.
- Facturación, recibos de caja y egresos son configuraciones preparatorias; no activan módulos ni contabilizaciones aún no implementados.
- Las fuentes y series deben corresponder a las existentes en Zeus; no se crean allí ni se consulta automáticamente su catálogo.

Persistencia: migración 055_company_branches crea core.Sucursal con aislamiento RLS y códigos/nombres únicos por empresa. Incorpora nombres de sucursal de reglas existentes con códigos S1, S2, etc., sin alterar configuraciones ni snapshots anteriores. Las nuevas reglas guardan SucursalId en el JSON de core.ZeusConfiguracion; los comprobantes conservan su fuente y sucursal histórica. Crear y editar sucursales genera auditoría.

Migración 056_receipt_branch_routing agrega SucursalId a bodegas y entradas, con claves foráneas por empresa y protección contra cambios de la sucursal contable ya guardada. No modifica entradas anteriores ni asigna sus sucursales retroactivamente.
