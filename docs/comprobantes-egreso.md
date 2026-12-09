# Comprobantes de egreso — contabilización definitiva (059)

Integración Zeus → Seguimiento reúne entradas y egresos, con tipo de documento,
estado, error, intentos y comprobante Zeus. Envíos pendientes utiliza la misma consulta,
excluyendo los contabilizados en el servidor antes de paginar. Los rechazados permiten
reintentar solo Zeus; los inciertos requieren conciliación, nunca reenvío automático.
Cada usuario consulta los tipos de documento permitidos por sus permisos de compras o tesorería.

Tesorería → Comprobantes de egreso abre directamente Nuevo egreso. El buscador consulta
comprobantes guardados por CE, nombre/identificación del beneficiario o documento Zeus,
con resultados paginados de 50 registros y filtro conservado. No carga el historial al abrir.
No existe opción de guardar borrador
ni editar un egreso contabilizado. Los endpoints antiguos `disbursement-drafts` ya no se
registran; la tabla 058 se conserva para no destruir datos anteriores, sin convertirlos
automáticamente en pagos. Los borradores de entrada de mercancía no se modifican.

Permiso nuevo y crítico: `TESORERIA.EGRESO.CONTABILIZAR`. No se concede implícitamente
a quienes solo podían preparar borradores. El superadministrador conserva acceso.

Configuración inicial: fuente EGRESO por sucursal en Integración Zeus. En
Integración Zeus → Configuración de empresa → Caja / banco por sucursal se configuran
la cuenta y el medio del catálogo MONEDAS de Zeus para
EFECTIVO / TRANSFERENCIA / CHEQUE. Se consulta el plan real; no se permite cambiar la
cuenta de salida al registrar un pago. Esa configuración requiere administración de seguridad.
Las cuentas de caja/banco están integradas en la primera sección junto a las fuentes.
El único botón «Guardar configuración de empresa» guarda la configuración general y
los cambios bancarios pendientes de las sucursales/medios editados. Si falla un guardado
bancario después del general, se informa el resultado parcial y se conservan los pendientes.

Al escoger proveedor se consultan todas sus facturas pendientes del ERP. Se seleccionan
las facturas y se modifica el importe propuesto para hacer abonos. Máximo 100 aplicaciones
o gastos por comprobante, COP y dos decimales. La cuenta por pagar, tipo, número y unidad
de negocio se recuperan del snapshot de la entrada contabilizada en Zeus, no de cuentas
digitadas ni de la configuración actual si cambió. Una obligación sin entrada confirmada
en Zeus requiere conciliar su origen antes de pagar por esta integración.

La API valida período abierto, proveedor y sucursal activos, cuentas, fuente tipo 003,
medio de pago antes del registro ERP. El importe se valida contra el saldo pendiente del ERP.
En una transacción serializable crea
el CE-id, líneas débito/crédito, pagos en `cxp.MovimientoProveedor`, reduce saldos y deja
el envío durable pendiente. La GUID evita duplicados; el egreso es inmutable. No ejecuta
transferencias bancarias: registra contablemente el desembolso realizado.

El despachador usa `Zeus:Enabled=true` y el contrato existente `spWSG_Contabilidad` Iden 16.
Envía proveedor (`CLIPRV`), tercero (`NITTRA`), número (`NUMEFAC`), tipo (`TIPOFAC`),
vencimiento (`VENCEFAC`) y valor del abono (`VALORTRA`), además de cuenta, referencia y BU.
Verifica DOCUMENT y TRANSAC por factura. Zeus es responsable de aplicar su cartera:
no se exige consultar ni observar una variación inmediata de `Facturas_Bu.Sactfac`.
NO llama por su cuenta a SpPagosACartera ni escribe directamente saldos Zeus.
Un error del procedimiento o movimientos que no coinciden sí revierten el envío.
Reintentar solo Zeus nunca vuelve a aplicar el pago ERP. Los resultados inciertos se
concilian por clave, no se reenvían automáticamente. No se marcan contabilizados por
el mero hecho de existir un comprobante.

En los gastos directos se selecciona una cuenta de detalle y, cuando aplica, se reparte
el valor entre centros de costo activos del catálogo de Zeus. Los porcentajes deben sumar
100 %. Zeus recibe un débito por centro en la misma cuenta y un solo crédito por el egreso.
Nexo distribuye los centavos de redondeo para que el total coincida con el valor del gasto.
Las compras con impuestos se causan antes y se pagan como obligaciones.

Pruebas: `npm run test:egresos` crea una base LocalDB desechable con esquema ERP completo
y un doble SQL explícito de Zeus (`tests/egreso-zeus-fixture.sql`). Prueba pagos parciales,
totales, duplicados, aislamiento, bloqueos, confirmación sin depender del acumulado de cartera,
reenvío e inmutabilidad. No es una ejecución de los procedimientos originales cifrados.
La primera prueba contra Zeus real queda pendiente hasta ejecutar desde el backend
remoto que tiene su conexión. No se hicieron pagos reales en el despliegue de este cambio.

El script de reinicio reconoce las tablas 058 y 059. Esta implementación no instala ni
modifica procedimientos de Zeus externo. El diagnóstico de solo lectura permanece en
`database/scripts/inspect-zeus-disbursements.sql` para revisar diferencias del contrato real.
