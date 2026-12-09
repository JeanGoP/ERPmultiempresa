const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const publicDir = path.resolve(__dirname, '../public');
const html = fs.readFileSync(path.join(publicDir, 'index.html'), 'utf8')
  .replace(/<script[\s\S]*?<\/script>/g, '').replace(/<link[^>]*>/g, '');
const customer = { id: 21, nombre: 'María Cliente', identificacion: '000321', zeusEstado: 'SINCRONIZADO' };

async function verifyOpening(browser, remoteCustomers) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  try {
    await page.route('http://localhost/', route => route.fulfill({ contentType: 'text/html', body: html }));
    await page.goto('http://localhost/');
    for (const file of ['styles.css', 'navigation.css', 'disbursements.css']) {
      await page.addStyleTag({ path: path.join(publicDir, file) });
    }
    for (const file of ['app.js', 'customer-catalog-search.js', 'customer-money-input.js', 'customer-documents.js', 'navigation.js']) {
      await page.addScriptTag({ path: path.join(publicDir, file) });
    }
    await page.evaluate(() => {
      state.erpSession = { api: true, superAdmin: true, company: { id: 3, name: 'Motocentro' } };
      document.querySelector('#loginView').hidden = true;
      document.querySelector('#erpShell').hidden = false;
      window.pendingInvoiceRequests = [];
      apiRequest = request => new Promise((resolve, reject) => window.pendingInvoiceRequests.push({ request, resolve, reject }));
    });
    await page.getByRole('button', { name: 'Ventas', exact: true }).click();
    await page.getByRole('button', { name: 'Facturas de venta', exact: true }).click();
    const invoice = page.locator('.customer-documents-dialog');
    const field = name => invoice.locator(`[name="${name}"]`);
    const submit = invoice.getByRole('button', { name: 'Emitir factura o solicitar autorización' });
    const complete = async (part, result, error = '') => {
      await page.waitForFunction(fragment => window.pendingInvoiceRequests.some(item => item.request.includes(fragment)), part);
      await page.evaluate(({ part, result, error }) => {
        const index = window.pendingInvoiceRequests.findIndex(item => item.request.includes(part));
        const [request] = window.pendingInvoiceRequests.splice(index, 1);
        if (error) request.reject(new Error(error));
        else request.resolve(result);
      }, { part, result, error });
    };

    await invoice.getByRole('heading', { name: 'Nueva factura de venta' }).waitFor({ timeout: 3000 });
    assert.equal(await submit.isEnabled(), false);
    await field('numero').fill('FV-PRUEBA');
    await field('observacion').fill('Texto escrito mientras llegan los catálogos');

    await complete('/accounting-dimensions', { cuentasRequierenCentroCosto: [], centrosCosto: [] });
    assert.equal(await submit.isEnabled(), false, 'Las dimensiones por sí solas no habilitan la emisión');
    const opts = {
      sucursales: [{ id: 6, codigo: '01', nombre: 'Montelíbano' }], articulos: [], seriales: [], conceptos: [],
      bodegas: [{ id: 22, codigo: '15', nombre: 'Principal', sucursalId: 6 }], anticipos: [],
      maxDescuentoVentaPct: 10, busquedaArticulos: true,
      ...(remoteCustomers ? { busquedaClientes: true, clientes: [] } : { clientes: [customer] })
    };
    await complete('/options?incluirInventario=false&incluirClientes=false', opts);
    await field('sucursalId').selectOption('6');
    if (remoteCustomers) {
      await complete('/portfolio-types', null, 'Consulta de cartera interrumpida en la prueba.');
      const retry = invoice.locator('[data-retry-invoice-setup="portfolio"]');
      await retry.waitFor();
      assert.equal(await submit.isEnabled(), false);
      await retry.click();
    }
    await complete('/portfolio-types', [{ codigo: 'MOTO', nombre: 'Motos', activo: true }]);
    await field('claseCartera').selectOption('MOTO');
    assert.equal(await field('numero').inputValue(), 'FV-PRUEBA');
    assert.equal(await field('observacion').inputValue(), 'Texto escrito mientras llegan los catálogos');
    assert.equal(await submit.isEnabled(), true);

    const client = invoice.getByRole('combobox', { name: 'Cliente' });
    if (remoteCustomers) {
      await client.fill('ma');
      await page.waitForFunction(() => window.pendingInvoiceRequests.some(item => item.request.endsWith('/customer-search?q=ma')));
    }
    await client.fill('Maria');
    if (remoteCustomers) {
      await complete('/customer-search?q=Maria', { items: [customer] });
      await complete('/customer-search?q=ma', { items: [{ ...customer, id: 22, nombre: 'Resultado obsoleto' }] });
    }
    await invoice.getByRole('option', { name: /María Cliente/ }).click();
    assert.equal(await field('clienteId').inputValue(), '21');
    assert.equal(await invoice.getByText('Resultado obsoleto', { exact: true }).count(), 0);
    await complete('/advances?clienteId=21', { items: [] });
  } finally {
    await page.close();
  }
}

(async () => {
  const browser = await chromium.launch({ headless: true, channel: 'chrome' });
  try {
    await verifyOpening(browser, false);
    await verifyOpening(browser, true);
    console.log('Factura de venta: formulario inmediato, catálogos independientes, datos preservados y búsqueda de clientes compatible.');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
