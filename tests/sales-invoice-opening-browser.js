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
      apiRequest = (request, init) => new Promise((resolve, reject) => window.pendingInvoiceRequests.push({ request, init, resolve, reject }));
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
      articulos: [], seriales: [], conceptos: [{id:9,codigo:'FIN',nombre:'Financiación',cuentaIngresoZeus:'413502001'}],
      bodegas: [
        { id: 22, codigo: '15', nombre: 'Principal', sucursalId: 6, centroCosto: 'P1' },
        { id: 23, codigo: '16', nombre: 'Centro', sucursalId: 7, centroCosto: 'C2' }
      ], anticipos: [],
      maxDescuentoVentaPct: 10, busquedaArticulos: true,
      ...(remoteCustomers ? { busquedaClientes: true, clientes: [] } : { clientes: [customer] })
    };
    await complete('/options?incluirInventario=false&incluirClientes=false', opts);
    assert.equal(await field('sucursalId').count(), 0);
    assert.equal(await field('bodegaCarteraId').count(), 0);
    await field('bodegaId').selectOption('22');
    assert.match(await invoice.locator('[data-general-center-hint]').textContent(), /P1/);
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
    const picker = page.locator('.customer-catalog-dialog');
    await invoice.locator('[data-find-article]').click();
    await picker.locator('[data-catalog-query]').fill('VIN123');
    const article = {id:1,codigo:'M1',descripcion:'Moto',bodegaId:22,bodegaCodigo:'15',bodega:'Principal',sucursalId:6,
      inventario:true,existencia:1,serial:true,precioListaConIva:100000,iva:19};
    await complete('/article-search?sucursalId=6&q=VIN123', {items:[
      { article,exactSerialId:101 },
      { article:{...article,bodegaId:23,sucursalId:7,bodega:'Centro'} }
    ]});
    assert.equal(await picker.locator('[data-result="1"]').isDisabled(),true);
    await picker.locator('[data-result="0"]').click();
    assert.match(await invoice.locator('.customer-serial-count').textContent(),/1 de 1/);
    if(remoteCustomers){
      await field('bodegaId').selectOption('23');
      assert.match(await invoice.locator('[data-general-center-hint]').textContent(), /C2/);
      assert.equal(await invoice.locator('.customer-serial-count').count(),0);
      await invoice.locator('[data-remove]').click();
      await invoice.locator('[data-add-concept]').click();
      await invoice.locator('[data-find-concept]').click();
      await picker.locator('[data-catalog-query]').fill('FIN');
      await picker.locator('[data-result="0"]').click();
      await invoice.locator('[data-concept-value]').fill('5000');
    }
    await submit.click();
    if(!remoteCustomers)await complete('/article-details?sucursalId=6',{articulos:[article],seriales:[{id:101,articuloId:1,bodegaId:22,tipo:'VIN',valor:'VIN123'}]});
    await complete('/options?incluirInventario=false&incluirClientes=false',opts);
    await page.waitForFunction(()=>window.pendingInvoiceRequests.some(x=>x.request.endsWith('/sales-invoices')));
    const body=await page.evaluate(()=>JSON.parse(window.pendingInvoiceRequests.find(x=>x.request.endsWith('/sales-invoices')).init.body));
    assert.equal(body.sucursalId,remoteCustomers?7:6,'La ruta contable corresponde a la bodega elegida');
    assert.equal(body.bodegaCarteraId,remoteCustomers?23:null,'Las facturas de conceptos usan la misma bodega');
    if(remoteCustomers)assert.deepEqual(body.lineas,[]);
    else{
      assert.equal(body.lineas[0].bodegaId,22);
      assert.deepEqual(body.lineas[0].unidadesSerializadas,[101]);
    }
  } finally {
    await page.close();
  }
}

(async () => {
  const browser = await chromium.launch({ headless: true, channel: 'chrome' });
  try {
    await verifyOpening(browser, false);
    await verifyOpening(browser, true);
    console.log('Factura de venta: apertura, clientes, una bodega por factura, seriales, centro de costo y conceptos verificados.');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
