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
    await page.setContent(html.replace(/<script[\s\S]*?<\/script>/g, '').replace(/<link[^>]*>/g, ''));
    for (const file of ['styles.css', 'navigation.css', 'cash-report.css', 'inventory-article-catalog.css']) {
      await page.addStyleTag({ path: path.join(publicDir, file) });
    }
    await page.addScriptTag({ path: path.join(publicDir, 'app.js') });
    await page.evaluate(() => {
      state.runtimeMode = 'api';
      state.erpSession = { api: true, superAdmin: false, company: { id: 3, name: 'MOTOCENTRO' } };
      state.apiContext = { permissionCodes: new Set() };
      document.querySelector('#loginView').hidden = true;
      document.querySelector('#erpShell').hidden = false;
      window.calls = [];
      window.pendingResponses = {};
      apiRequest = async (target, options) => {
        const url = new URL(target, 'http://test');
        const q = url.searchParams.get('q');
        const pagina = Number(url.searchParams.get('pagina'));
        const company = url.pathname.split('/')[4];
        const result = (items, hayMas = false) => ({ items, pagina, tamanoPagina: 50, hayMas });
        calls.push({ route: url.pathname, q, pagina, cache: options.cache, signal: options.signal });
        if (company === '4') throw new Error('Configura la base de datos de inventario en Empresas.');
        if (q === 'ausente') return result([]);
        if (q === 'primero' || q === 'segundo & nuevo') {
          return new Promise(resolve => { pendingResponses[q] = () => resolve(result([{ codigo: q }])); });
        }
        if (pagina === 2) return result([{ codigo: '00051', descripcion: 'Artículo B', activo: false }]);
        return result([{ codigo: '00001', descripcion: '<img src=x>', codigoBarras: '0100', presentacion: 'Caja', activo: true }], true);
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
    const status = module.getByRole('status');
    const inventoryTab = page.locator('[data-module="inventory"]');
    const opened = () => page.evaluate(selector => document.querySelector(selector).click(), nav);

    await opened();
    assert.equal(await page.evaluate(() => calls.length), 0, 'Acceso sin permiso bloqueado');
    await page.evaluate(() => {
      state.apiContext.permissionCodes.add('MAESTROS.INVENTARIO.ADMINISTRAR');
      applyAccessControls();
    });
    await inventoryTab.click();
    await page.getByRole('button', { name: 'Artículos de inventario', exact: true }).click();
    await rows.getByText('00001', { exact: true }).waitFor();
    assert.deepEqual(await rows.locator('td').allTextContents(), ['00001', '<img src=x>', '0100', 'Caja', 'Activo']);
    assert.equal(await rows.locator('img').count(), 0);
    await module.getByRole('button', { name: 'Siguiente' }).click();
    await rows.getByText('00051', { exact: true }).waitFor();
    assert.deepEqual(await rows.locator('td').allTextContents(), ['00051', 'Artículo B', '—', '—', 'Inactivo']);
    assert.equal(await module.getByRole('button', { name: 'Siguiente' }).isDisabled(), true);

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
    await page.evaluate(() => {
      hideWorkspaces();
      state.erpSession.company = { id: 4 };
    });
    await opened();
    await status.getByText('Configura la base de datos de inventario en Empresas.').waitFor();
    await page.evaluate(() => pendingResponses.primero());
    assert.equal(await rows.getByText('primero', { exact: true }).count(), 0);
    assert.equal(await search.inputValue(), '');
    await module.getByRole('button', { name: 'Reintentar' }).waitFor();
    assert.ok(await page.evaluate(() => calls.every(call => /^\/api\/v1\/companies\/\d+\/inventory\/article-catalog$/.test(call.route) && call.cache === 'no-store')));
    console.log('Catálogo de inventario en navegador: permisos, datos externos, paginación, búsqueda, cambio de empresa y reintento.');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
