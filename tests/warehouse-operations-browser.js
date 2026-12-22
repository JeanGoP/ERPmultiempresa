// Pruebas con datos simulados en el navegador. No se envían movimientos al ERP.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');
const root = path.resolve(__dirname, '../public');
const html = fs.readFileSync(path.join(root, 'index.html'), 'utf8')
  .replace(/<script[\s\S]*?<\/script>/g, '').replace(/<link[^>]*>/g, '');

(async () => {
  const browser = await chromium.launch({ headless: true, channel: 'chrome' });
  try {
    const page = await browser.newPage();
    await page.route('http://localhost/', route => route.fulfill({ contentType: 'text/html', body: html }));
    await page.goto('http://localhost/');
    for (const file of ['app.js', 'kardex-documents.js', 'sales-invoice-print.js', 'customer-catalog-search.js', 'customer-money-input.js', 'customer-documents.js', 'disbursements.js', 'inventory-origin.js']) {
      await page.addScriptTag({ path: path.join(root, file) });
    }
    await page.evaluate(() => {
      state.erpSession = { api:true, superAdmin:true, company:{id:3, name:'Prueba'} };
      state.apiContext = { warehouses:[
        {bodegaId:22, codigo:'15', nombre:'Principal'},
        {bodegaId:23, codigo:'16', nombre:'Centro'},
        {bodegaId:24, codigo:'17', nombre:'Tránsito', esTransito:true}
      ] };
      const sucursales = [{ id:6,codigo:'15',nombre:'Principal' }, { id:7,codigo:'16',nombre:'Centro' }];
      const cuentas = sucursales.map(x=>({ sucursalId:x.id, medioPago:'TRANSFERENCIA', cuenta:'1110'+x.codigo, nombre:x.nombre }));
      apiRequest = async url => {
        if(url.endsWith('/distribution'))return [
          { recepcionMercanciaLineaId:10, bodegaId:22, codigo:'A', cantidad:1, descripcion:'Primera' },
          { recepcionMercanciaLineaId:11, bodegaId:23, codigo:'B', cantidad:1, descripcion:'Segunda' }
        ];
        if(url.endsWith('/options'))return {sucursales, cuentas, beneficiarios:[], facturas:[], clientes:[], anticipos:[]};
        if(url.endsWith('/disbursements/accounts'))return cuentas;
        if(url.endsWith('/accounts')||url.endsWith('/withholding-accounts')||url.endsWith('/portfolio-types'))return [];
        if(url.endsWith('/sales-invoices/9'))return {
          header:{numero:'FV-9',sucursalCodigo:'01',sucursal:'Anterior',cliente:'Cliente'},
          articulos:sucursales.map(x=>({codigo:'R',descripcion:'Repuesto',bodegaCodigo:x.codigo,bodega:x.nombre,cantidad:1,base:100,iva:19})),
          conceptos:[],anticipos:[],cuotas:[]
        };
        if(url.endsWith('/refinancings')||url.endsWith('/refinancing-payments'))return {items:[]};
        throw new Error('Petición inesperada '+url);
      };
      window.distribution = chooseReceiptWarehouses('/distribution');
    });
    const form = page.locator('.origin-dialog form');
    const general = form.locator('select').first();
    assert.equal(await form.locator('select').count(),3,'Solo bodega general y una por línea');
    assert.equal(await general.inputValue(),'','Sin bodega general con destinos diferentes');
    assert.equal(await general.locator('option').count(),3,'Excluye tránsito');
    await general.selectOption('23');
    assert.equal(await form.getByLabel('Bodega para A').inputValue(),'23');
    await form.getByLabel('Bodega para B').selectOption('22');
    await form.locator('button[type=submit]').click();
    assert.deepEqual(await page.evaluate(()=>window.distribution),{bodegas:[
      {recepcionMercanciaLineaId:10,bodegaId:23},{recepcionMercanciaLineaId:11,bodegaId:22}
    ]});
    for(const [nav,rootSelector,hint,reset] of [
      ['cashReceiptsNav','.customer-documents-dialog','[data-account-hint]','resetCustomerDocuments'],
      ['disbursementsNav','#disbursementDialog','[data-account]','resetEgresos']
    ]){
      await page.evaluate(id=>document.getElementById(id).click(),nav);
      const modal=page.locator(rootSelector);
      const warehouse=modal.getByLabel('Bodega / punto de venta');
      await warehouse.selectOption({label:'15 · Principal'});
      assert.match(await modal.locator(hint).textContent(),/111015/);
      await warehouse.selectOption({label:'16 · Centro'});
      assert.match(await modal.locator(hint).textContent(),/111016/);
      await page.evaluate(name=>window[name](),reset);
    }
    await page.evaluate(()=>window.openSavedSalesInvoice(9));
    const history = page.locator('.customer-documents-dialog');
    assert.match(await history.locator('.customer-invoice-detail-grid').textContent(),/Varias bodegas/);
    assert.match(await history.textContent(),/15 · Principal/);
    assert.match(await history.textContent(),/16 · Centro/);
    await page.evaluate(()=>{
      window.resetCustomerDocuments();
      window.kardexDocuments.open({tipoDocumentoOrigen:'FACTURA_VENTA',documentoOrigenId:9});
    });
    const kardex = page.locator('.kardex-document-dialog');
    assert.match(await kardex.locator('.kardex-document-fields').textContent(),/Varias bodegas/);
    assert.match(await kardex.textContent(),/15 · Principal/);
    assert.match(await kardex.textContent(),/16 · Centro/);
    console.log('Distribución por bodega, caja/banco independientes e históricos mixtos en facturas y Kardex verificados.');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
