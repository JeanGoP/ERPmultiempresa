const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const { DOMParser } = require('@xmldom/xmldom');

const context = { window: {}, Blob, TextEncoder, TextDecoder, DecompressionStream, DOMParser };
for (const file of ['payment-report-excel.js', 'kardex-excel.js', 'price-list.js']) {
  vm.runInNewContext(fs.readFileSync('public/' + file, 'utf8'), context);
}
const { buildWorkbook, readWorkbook, reviewInputs } = context.window.erpPriceList;
const plain = value => JSON.parse(JSON.stringify(value));
const company = { id: 11, name: 'Empresa de pruebas & CIA' };
const articles = [
  { id: 1, code: '00018', name: 'Plancha', category: 'Electrodomésticos', price: 120000.5 },
  { id: 2, code: 'A-08', name: 'Repuesto', brand: 'Ejemplo', price: null },
  { id: 3, code: '=A1', name: 'Referencia como texto', price: 1010 },
];
const file = blob => ({ name: 'Lista de precios.xlsx', size: blob.size, arrayBuffer: () => blob.arrayBuffer() });

(async () => {
  const xlsx = buildWorkbook(company, articles);
  const exported = await readWorkbook(file(xlsx));
  assert.equal(exported.sourceCompany, '11');
  assert.equal(exported.hasPreviousPrice, true);
  assert.equal(exported.inputs[0].code, '00018');
  assert.equal(exported.inputs[0].previousPrice, 120000.5);
  assert.equal(exported.inputs[0].price, null);
  assert.equal(exported.inputs[1].previousPrice, null);
  assert.equal(exported.inputs[2].code, '=A1');
  assert.deepEqual(plain(reviewInputs(exported.inputs, articles, { fromExcel: true, hasPreviousPrice: true })), { changes: [], issues: [] });

  const inputs = [{ ...exported.inputs[0], price: 123456.78 }, { ...exported.inputs[1], price: 200 }];
  assert.deepEqual(plain(reviewInputs(inputs, articles, { fromExcel: true, hasPreviousPrice: true })), {
    changes: [
      { code: '00018', name: 'Plancha', price: 123456.78, previousPrice: 120000.5 },
      { code: 'A-08', name: 'Repuesto', price: 200, previousPrice: null },
    ], issues: [],
  });
  assert.match(reviewInputs([{ ...inputs[0], previousPrice: 10 }], articles, { hasPreviousPrice: true }).issues[0], /ya no coincide/);
  assert.match(reviewInputs([{ ...inputs[0], code: 18 }], articles, { fromExcel: true }).issues[0], /preservar los ceros/);
  assert.match(reviewInputs([{ ...inputs[0], priceFormula: true }], articles).issues[0], /sin fórmulas/);
  assert.match(reviewInputs([{ ...inputs[0], price: 0 }], articles).issues[0], /mayor a cero/);
  assert.match(reviewInputs([{ ...inputs[0], price: '200,001' }], articles).issues[0], /hasta dos decimales/);
  assert.match(reviewInputs([{ ...inputs[0], code: 'OTRA' }], articles).issues[0], /no existe un artículo/);
  assert.match(reviewInputs([inputs[1], { ...inputs[1], code: 'a-08' }], articles).issues[0], /repetido/);
  assert.equal(reviewInputs([{ code: 'a-08', price: '200,25' }], articles).changes[0].price, 200.25);
  await assert.rejects(readWorkbook(file(new Blob(['no es Excel']))), /no es válido/);
  await assert.rejects(readWorkbook({ name: 'archivo.xlsm', size: 0 }), /extensión/);
  console.log('Lista de precios: Excel con códigos textuales y precios numéricos, vista previa y validaciones verificadas.');
})().catch(error => { console.error(error); process.exitCode = 1; });
