const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

(async () => {
  const publicDir = path.resolve(__dirname, '../public');
  const browser = await chromium.launch({ headless: true, channel: 'chrome' });
  try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    const html = fs.readFileSync(path.join(publicDir, 'index.html'), 'utf8');
    await page.route('http://nexo.test/', route => route.fulfill({
      contentType: 'text/html', body: html.replace(/<script[\s\S]*?<\/script>/g, '').replace(/<link[^>]*>/g, '')
    }));
    await page.goto('http://nexo.test/');
    for (const file of ['styles.css', 'navigation.css', 'cash-report.css', 'inventory-article-catalog.css']) {
      await page.addStyleTag({ path: path.join(publicDir, file) });
    }
    await page.addScriptTag({ path: path.join(publicDir, 'app.js') });
    await page.evaluate(() => {
      state.runtimeMode = 'api';
      state.erpSession = { api: true, superAdmin: false, company: { id: 3, name: 'MOTOCENTRO' } };
      state.apiContext = { permissionCodes: new Set(), masterData: {articles: [], units: [], suppliers: [], mappings: [], branches: [], brands: []} };
      document.querySelector('#loginView').hidden = true;
      document.querySelector('#erpShell').hidden = false;
      window.calls = [];
      window.pendingResponses = {};
      window.openingJobs = {};
      window.masterArticles = {};
      apiRequest = async (target, options) => {
        const url = new URL(target, 'http://test');
        const q = url.searchParams.get('q');
        const pagina = Number(url.searchParams.get('pagina'));
        const company = url.pathname.split('/')[4];
        const result = (items, hayMas = false) => ({ items, pagina, tamanoPagina: 50, hayMas });
        calls.push({ route: url.pathname, method: options.method || 'GET', q, pagina, cache: options.cache, signal: options.signal, body: options.body });
        if (url.pathname.endsWith('/master-data/articles')) return masterArticles[company] || [];
        if (url.pathname.endsWith('/master-data/units')) return [{ unidadMedidaId: 1, codigo: 'UND', nombre: 'Unidad', activa: true }];
        if (url.pathname.endsWith('/opening-balance')) {
          if (options.method === 'POST') {
            const { fechaContable } = JSON.parse(options.body);
            openingJobs[company] = { estado: 'PENDIENTE', fechaContable, error: null, resultado: null };
          }
          return openingJobs[company] ?? null;
        }
        if (options.method === 'POST') {
          return new Promise((resolve, reject) => {
            window.completeCatalogImport = () => {
              masterArticles[company] = [
                { articuloId: 1, codigo: 'LOCAL-1', descripcion: 'Local', unidadBaseId: 1, activo: true, tipo: 'INVENTARIO', manejaInventario: true },
                { articuloId: 2, codigo: 'IMP-001', descripcion: 'Repuesto importado', unidadBaseId: 1, activo: true, tipo: 'INVENTARIO', manejaInventario: true, manejaSerial: false },
                { articuloId: 3, codigo: 'IMP-002', descripcion: 'Repuesto con series', unidadBaseId: 1, activo: false, tipo: 'INVENTARIO', manejaInventario: true, manejaSerial: true },
              ];
              resolve({ total: 112, creados: 100, actualizados: 4, vinculados: 8 });
            };
            window.rejectCatalogImport = () => reject(new Error('La base de inventario no está disponible.'));
          });
        }
        if (company === '4') throw new Error('Configura la base de datos de inventario en Empresas.');
        if (q === 'ausente') return result([]);
        if (q === 'primero' || q === 'segundo & nuevo') {
          return new Promise(resolve => { pendingResponses[q] = () => resolve(result([{ codigo: q }])); });
        }
        if (pagina === 2) return result([{ codigo: '00051', descripcion: 'Artículo B', manejaSeries: true, activo: false }]);
        return result([{ codigo: '00001', descripcion: '<img src=x>', codigoBarras: '0100', presentacion: 'Caja', manejaSeries: false, activo: true }], true);
      };
      applyAccessControls();
    });
    for (const file of ['inventory-article-catalog.js', 'navigation.js']) {
      await page.addScriptTag({ path: path.join(publicDir, file) });
    }

    const nav = '#inventoryArticleCatalogNav';
    const module = page.locator('#inventoryArticleCatalogModule');
    const rows = module.locator('tbody');
    const search = module.getByRole('searchbox');
    const status = module.locator('#inventoryArticleCatalogStatus');
    const master = page.locator('#masterDataModule');
    const importButton = master.getByRole('button', { name: /Importar catálogo|Importando catálogo/ });
    const importStatus = master.locator('#masterNotice');
    const masterRows = master.locator('tbody');
    const masterSearch = master.getByRole('searchbox');
    const openingButton = module.locator('#inventoryArticleCatalogOpening');
    const openingForm = module.locator('#inventoryArticleCatalogOpeningForm');
    const openingDate = openingForm.getByLabel('Fecha contable');
    const openingSubmit = openingForm.getByRole('button', { name: 'Confirmar saldo inicial' });
    const openingStatus = module.locator('#inventoryArticleCatalogOpeningStatus');
    const inventoryTab = page.locator('[data-module="inventory"]');
    const opened = () => page.evaluate(selector => document.querySelector(selector).click(), nav);
    const openArticleMaster = () => page.evaluate(() => document.querySelector('[data-master-view="articles"]').click());

    await opened();
    assert.equal(await page.evaluate(() => calls.length), 0, 'Acceso sin permiso bloqueado');
    await page.evaluate(() => {
      state.apiContext.permissionCodes.add('MAESTROS.INVENTARIO.ADMINISTRAR');
      applyAccessControls();
    });
    await inventoryTab.click();
    await page.getByRole('button', { name: 'Catálogo de inventario', exact: true }).click();
    await module.getByRole('heading', { name: 'Catálogo de inventario', exact: true }).waitFor();
    await rows.getByText('00001', { exact: true }).waitFor();
    assert.equal(await module.getByRole('button', { name: 'Importar catálogo a Nexo' }).count(), 0);
    assert.equal(await openingButton.isVisible(), false, 'Consultar inventario no autoriza una apertura');
    assert.deepEqual(await rows.locator('td').allTextContents(), ['00001', '<img src=x>', '0100', 'Caja', 'No', 'Activo']);
    assert.equal(await rows.locator('img').count(), 0);
    await module.getByRole('button', { name: 'Siguiente' }).click();
    await rows.getByText('00051', { exact: true }).waitFor();
    assert.deepEqual(await rows.locator('td').allTextContents(), ['00051', 'Artículo B', '—', '—', 'Sí', 'Inactivo']);
    assert.equal(await module.getByRole('button', { name: 'Siguiente' }).isDisabled(), true);

    await page.evaluate(() => state.apiContext.permissionCodes.add('MAESTROS.ARTICULO.ADMINISTRAR'));
    await opened();
    assert.equal(await openingButton.isVisible(), false, 'Importar el maestro no autoriza aplicar el saldo inicial');
    assert.equal(await page.evaluate(() => calls.some(call => call.route.endsWith('/opening-balance'))), false);
    await openArticleMaster();
    await master.getByRole('heading', { name: 'Artículos y servicios', exact: true }).waitFor();
    await masterSearch.fill('repuesto');
    assert.equal(await page.evaluate(() => calls.some(call => call.method === 'POST')), false);
    await importButton.click();
    await importStatus.getByText(/Importando a Nexo/).waitFor();
    assert.equal(await importButton.isDisabled(), true);
    assert.deepEqual(await page.evaluate(() => calls.filter(call => call.method === 'POST').map(({ route, q, pagina }) => ({ route, q, pagina }))), [
      { route: '/api/v1/companies/3/inventory/article-catalog/import', q: null, pagina: 0 },
    ]);
    await page.evaluate(() => completeCatalogImport());
    await importStatus.getByText('Importación completa. 112 revisados, 100 creados, 4 actualizados y 8 vinculados.').waitFor();
    await masterRows.getByRole('row').filter({ hasText: /IMP-001.*UND/ }).waitFor();
    await masterRows.getByRole('row').filter({ hasText: /IMP-002.*Serial.*Inactivo/ }).waitFor();
    assert.equal(await master.locator('#masterStats [data-master-view="articles"] strong').textContent(), '3');
    assert.equal(await masterSearch.inputValue(), 'repuesto');
    assert.equal(await masterRows.getByText('LOCAL-1').count(), 0);
    await importButton.click();
    await page.evaluate(() => rejectCatalogImport());
    await importStatus.getByText('La base de inventario no está disponible.').waitFor();
    assert.match(await importStatus.getAttribute('class'), /\berror\b/);
    assert.equal(await importButton.isEnabled(), true);

    await page.evaluate(() => state.apiContext.permissionCodes.add('INVENTARIO.CONTEO.APLICAR'));
    await opened();
    await search.fill('repuesto');
    await search.press('Enter');
    await rows.getByText('00001', { exact: true }).waitFor();
    await module.getByRole('button', { name: 'Siguiente' }).click();
    await rows.getByText('00051', { exact: true }).waitFor();
    await openingButton.click();
    await openingForm.waitFor();
    await openingSubmit.click();
    assert.equal(await page.evaluate(() => calls.some(call => call.method === 'POST' && call.route.endsWith('/opening-balance'))), false);
    await openingDate.fill('2026-11-30');
    const dismissOpening = page.waitForEvent('dialog').then(async dialog => {
      assert.match(dialog.message(), /2026-11-30.*cantidades, los costos y las series.*una sola vez/);
      await dialog.dismiss();
    });
    await Promise.all([dismissOpening, openingSubmit.click()]);
    assert.equal(await page.evaluate(() => calls.some(call => call.method === 'POST' && call.route.endsWith('/opening-balance'))), false);
    const confirmOpening = page.waitForEvent('dialog').then(dialog => dialog.accept());
    await Promise.all([confirmOpening, openingSubmit.click()]);
    await openingStatus.getByText(/Carga de saldo inicial en espera/).waitFor();
    assert.equal(await openingSubmit.isDisabled(), true);
    const openingCalls = await page.evaluate(() => calls.filter(call => call.method === 'POST' && call.route.endsWith('/opening-balance')));
    assert.deepEqual(openingCalls.map(call => [call.route, JSON.parse(call.body)]), [
      ['/api/v1/companies/3/inventory/article-catalog/opening-balance', { fechaContable: '2026-11-30' }],
    ]);
    await page.evaluate(() => { openingJobs[3].estado = 'PROCESANDO'; });
    await openingStatus.getByText(/Importando el catálogo y cargando el saldo/).waitFor();
    await module.getByRole('button', { name: 'Anterior' }).click();
    await rows.getByText('00001', { exact: true }).waitFor();
    await module.getByRole('button', { name: 'Siguiente' }).click();
    await rows.getByText('00051', { exact: true }).waitFor();
    assert.equal(await search.inputValue(), 'repuesto');
    await page.evaluate(() => Object.assign(openingJobs[3], { estado: 'REQUIERE_REVISION', error: 'No hay un período abierto para esa fecha.' }));
    await openingStatus.getByText('No hay un período abierto para esa fecha.').waitFor();
    assert.equal(await openingStatus.getAttribute('data-error'), 'true');
    assert.equal(await openingSubmit.isEnabled(), true);
    assert.equal(await openingDate.inputValue(), '2026-11-30');

    await openingDate.fill('2026-12-07');
    const confirmAnotherOpening = page.waitForEvent('dialog').then(dialog => dialog.accept());
    await Promise.all([confirmAnotherOpening, openingSubmit.click()]);
    await openingStatus.getByText(/Carga de saldo inicial en espera/).waitFor();
    await page.evaluate(() => {
      hideWorkspaces();
      state.erpSession.company = { id: 4 };
    });
    await opened();
    await status.getByText('Configura la base de datos de inventario en Empresas.').waitFor();
    assert.equal(await openingStatus.isVisible(), false);
    const statusReads = () => page.evaluate(() => calls.filter(call => call.method === 'GET' && call.route.includes('/3/inventory/article-catalog/opening-balance')).length);
    const readsBeforeSwitch = await statusReads();
    await page.evaluate(() => Object.assign(openingJobs[3], {
      estado: 'COMPLETADO', resultado: { movimientos: 112, unidades: 250, series: 32, valor: 12500.50, yaAplicado: false },
    }));
    await page.waitForTimeout(2100);
    assert.equal(await statusReads(), readsBeforeSwitch, 'La consulta de progreso se detiene al cambiar de empresa');
    await page.evaluate(() => {
      hideWorkspaces();
      state.erpSession.company = { id: 3 };
    });
    await opened();
    await openingStatus.getByText(/Saldo inicial registrado en Nexo.*112 movimientos, 250 unidades, 32 series/).waitFor();
    await rows.getByText('00001', { exact: true }).waitFor();
    assert.equal(await openingForm.isVisible(), false);
    assert.equal(await openingButton.isDisabled(), true);

    await search.fill('primero');
    await page.waitForFunction(() => pendingResponses.primero);
    await search.fill('segundo & nuevo');
    await page.waitForFunction(() => pendingResponses['segundo & nuevo']);
    await page.evaluate(() => pendingResponses['segundo & nuevo']());
    await rows.getByText('segundo & nuevo', { exact: true }).waitFor();
    await page.evaluate(() => pendingResponses.primero());
    assert.equal(await rows.getByText('primero', { exact: true }).count(), 0);
    assert.deepEqual(await page.evaluate(() => calls.slice(-2).map(call => [call.pagina, call.signal.aborted])), [[1, true], [1, false]]);

    await search.fill('ausente');
    await search.press('Enter');
    await rows.getByText('No se encontraron artículos para esta búsqueda.').waitFor();
    await page.setViewportSize({ width: 390, height: 844 });
    assert.ok(await module.evaluate(node => node.getBoundingClientRect().right <= innerWidth));

    await search.fill('primero');
    await page.waitForFunction(() => calls.filter(call => call.q === 'primero').length === 2);
    await openArticleMaster();
    await importButton.click();
    await importStatus.getByText(/Importando a Nexo/).waitFor();
    await page.evaluate(() => {
      hideWorkspaces();
      state.erpSession.company = { id: 4 };
    });
    await opened();
    await status.getByText('Configura la base de datos de inventario en Empresas.').waitFor();
    await page.evaluate(() => {
      pendingResponses.primero();
      completeCatalogImport();
    });
    assert.equal(await rows.getByText('primero', { exact: true }).count(), 0);
    assert.equal(await importStatus.isVisible(), false);
    assert.equal(await search.inputValue(), '');
    await module.getByRole('button', { name: 'Reintentar' }).waitFor();
    assert.ok(await page.evaluate(() => calls.filter(call => call.method === 'GET').every(call => /^\/api\/v1\/companies\/\d+\/(?:inventory\/article-catalog(?:\/opening-balance)?|master-data\/(?:articles|units))$/.test(call.route) && call.cache === 'no-store')));
    console.log('Navegador: importación y filas en Maestros, consulta y saldo inicial en Inventarios.');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
