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
      contentType: 'text/html',
      body: html.replace(/<script[\s\S]*?<\/script>/g, '').replace(/<link[^>]*>/g, '')
    }));
    await page.goto('http://nexo.test/');
    for (const file of ['styles.css', 'navigation.css', 'home-dashboard.css']) {
      await page.addStyleTag({ path: path.join(publicDir, file) });
    }
    for (const file of ['app.js', 'navigation.js', 'home-dashboard.js']) {
      await page.addScriptTag({ path: path.join(publicDir, file) });
    }
    await page.evaluate(() => {
      state.runtimeMode = 'demo';
      state.erpSession = { api: false, company: { id: 'demo', name: 'Prueba' } };
      document.querySelector('#loginView').hidden = true;
      document.querySelector('#erpShell').hidden = false;
    });

    const home = page.locator('#homeDashboardModule');
    const openHome = () => page.getByRole('button', { name: 'Inicio', exact: true }).click();
    const xml = page.getByRole('region', { name: 'Carga de XML' });
    await openHome();
    await home.waitFor();
    await page.getByRole('button', { name: 'Compras', exact: true }).click();
    await page.getByRole('button', { name: 'Registrar desde XML', exact: true }).click();
    assert.equal(await home.isVisible(), false, 'Registrar desde XML debe cerrar Inicio');
    await xml.getByRole('button', { name: 'Seleccionar archivo XML' }).waitFor();

    await openHome();
    await home.getByRole('button', { name: 'Entrada de mercancía' }).click();
    assert.equal(await home.isVisible(), false, 'El acceso directo del tablero debe cerrar Inicio');
    await xml.getByRole('button', { name: 'Seleccionar archivo XML' }).waitFor();
    console.log('Inicio abre el registro XML desde el menú Compras y desde el acceso directo.');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
