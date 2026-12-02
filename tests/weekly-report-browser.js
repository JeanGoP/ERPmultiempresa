const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path'),fixture=require('./weekly-report-fixture');
const {chromium}=require('playwright');
(async()=>{
  const base=path.resolve(__dirname,'..'),out=path.join(base,'tmp','weekly-report-qa');fs.mkdirSync(out,{recursive:true});const browser=await chromium.launch({headless:true,channel:'chrome'});
  try{
    const page=await browser.newPage({viewport:{width:1440,height:1000}}),errors=[];page.on('pageerror',error=>errors.push(error.message));
    await page.setContent('<!doctype html><html lang="es"><meta charset="utf-8"><body style="background:#f3f6f3;padding:24px;margin:0"><div class="breadcrumb"><span>Informes</span> / <strong id="current"></strong></div><button id="weeklyReportNav">Reporte semanal</button><span id="companyName">EMPRESA DE PRUEBA</span><section id="weeklyReportModule" hidden></section></body></html>');
    for(const file of ['styles.css','weekly-report.css'])await page.addStyleTag({path:path.join(base,'public',file)});
    await page.evaluate(sample=>{
      window.state={erpSession:{company:{id:3,name:'EMPRESA DE PRUEBA',nit:'001234-5'}}};window.elements={breadcrumbCurrent:document.querySelector('#current')};window.editAllowed=true;window.hasPermission=permission=>permission!=='INFORMES.SEMANAL.EDITAR'||editAllowed;window.hideWorkspaces=()=>document.querySelector('#weeklyReportModule').hidden=true;
      window.calls=[];window.pending=[];window.slow=false;window.saved=null;window.failSave=false;window.failRead=false;window.fixture=sample;window.downloads=[];
      window.apiRequest=async(url,options={})=>{
        calls.push({url,method:options.method||'GET'});
        if(options.method==='PUT'){window.saved=JSON.parse(options.body);if(failSave)throw new Error('Los datos cambiaron. Consulta nuevamente antes de guardar.');for(const key of ['metas','capturas','centros','cuentasCartera','gruposProveedor'])fixture[key]=saved[key];fixture.version++;return {version:fixture.version};}
        const q=new URL(url,'http://test').searchParams,finance=q.get('fuente')==='zeus';
        if(failRead&&finance)throw new Error('Error controlado de conexión');
        const data={...structuredClone(fixture),mes:q.get('mes'),corte:q.get('corte'),domingos:q.get('domingos')==='true',semanasDelMes:5};
        data.fuentes=data.fuentes.filter(source=>source.origen.startsWith('ZEUS_')===finance);
        data.filas=data.filas.filter(row=>row.origen.startsWith('ZEUS_')===finance);
        if(!finance)data.proveedores=[];
        if(slow&&finance)return new Promise(resolve=>pending.push(()=>resolve(data)));
        return data;
      };
      window.download=(name,blob)=>downloads.push({name,blob});
    },fixture());
    for(const file of ['customer-money-input.js','payment-report-excel.js','kardex-excel.js','weekly-report.js'])await page.addScriptTag({path:path.join(base,'public',file)});
    await page.click('#weeklyReportNav');await page.waitForFunction(()=>!document.querySelector('#weeklyReportExcel').disabled);assert.equal(await page.locator('#weeklyReportSources .weekly-source').count(),6);assert.equal(await page.locator('.weekly-section').count(),10);
    const month=page.locator('#weeklyReportForm [name="mes"]'),cutoff=page.locator('#weeklyReportForm [name="corte"]');await month.fill('2026-09');await month.dispatchEvent('change');await cutoff.fill('2026-09-12');await cutoff.dispatchEvent('change');await page.waitForFunction(()=>!document.querySelector('#weeklyReportExcel').disabled&&calls.at(-1).url.includes('corte=2026-09-12'));
    assert.equal(await cutoff.getAttribute('max'),'2026-09-30');const currentMax=await month.getAttribute('max');assert.ok(currentMax>='2026-09');
    assert.match(await page.locator('#weeklyReportProviders').innerText(),/334,56/);assert.match(await page.locator('#weeklyReportOthers').innerText(),/Sin clasificar/);assert.match(await page.locator('#weeklyReportDeclared').innerText(),/Pendiente/);assert.equal(await page.locator('#weeklyReportModule img').count(),0);
    const stable=page.locator('#weeklyReportMotos'),weeklySelect=stable.locator('[data-sales-weekly]');await weeklySelect.selectOption('VENTAS_CON_IVA');assert.match(await stable.innerText(),/3\.570,00/);
    await page.click('#weeklyReportEdit');assert.equal(await page.locator('#weeklyReportEditor').isVisible(),true);assert.equal(await page.locator('#weeklyReportGoalRows tr').count(),4);assert.equal(await page.locator('#weeklyReportGoalRows tr').last().locator('[data-field="semana"]').inputValue(),'5','Conservar meta futura');assert.equal(await page.locator('#weeklyReportGoalRows tr').first().locator('[data-field="semana"] option').count(),6,'Mes + cinco semanas válidas');
    const target=page.locator('#weeklyReportGoalRows tr').first().locator('[data-field="valor"]');await target.fill('1250000');assert.equal(await target.inputValue(),'1.250.000');await target.press('End');await target.press('Backspace');assert.equal(await target.inputValue(),'125.000');assert.equal(await month.isDisabled(),true);assert.equal(await page.locator('#weeklyReportExcel').isDisabled(),true);
    const readsBeforeSaving=await page.evaluate(()=>calls.filter(call=>call.method==='GET').length);
    await page.click('#weeklyReportSave');await page.waitForFunction(()=>!document.querySelector('#weeklyReportExcel').disabled);assert.equal(await page.evaluate(()=>saved.metas[0].valor),125000);assert.equal(await page.evaluate(()=>saved.metas.at(-1).semana),5);assert.equal(await page.evaluate(()=>saved.version),4);assert.equal(await month.isDisabled(),false);
    assert.equal(await page.evaluate(()=>calls.filter(call=>call.method==='GET').length),readsBeforeSaving,'Guardar metas no vuelve a ejecutar las consultas');
    await page.click('[data-editor-tab="mappings"]');
    await page.locator('[data-mapping-rows="centros"] [data-field="puntoId"]').selectOption('12');
    const readsBeforeMapping=await page.evaluate(()=>calls.length);
    await page.click('#weeklyReportSave');await page.waitForFunction(()=>!document.querySelector('#weeklyReportExcel').disabled);
    assert.equal(await page.evaluate(()=>saved.centros[0].puntoId),12);
    assert.deepEqual(await page.evaluate(start=>calls.slice(start).filter(call=>call.method==='GET').map(call=>new URL(call.url,'http://test').searchParams.get('fuente')),readsBeforeMapping),['zeus'],'Actualizar una correspondencia solo consulta Zeus');
    await page.click('[data-editor-tab="captures"]');const garanties=page.locator('#weeklyReportCaptureRows tr').filter({has:page.locator('[data-field="indicador"] option:checked[value="GARANTIAS"]')});assert.equal(await garanties.locator('[data-field="valor"]').inputValue(),'0,00');await garanties.locator('[data-field="valor"]').fill('');await page.click('#weeklyReportSave');await page.waitForFunction(()=>!document.querySelector('#weeklyReportExcel').disabled);assert.equal(await page.evaluate(()=>saved.capturas.some(r=>r.indicador==='GARANTIAS')),false,'Vacío elimina la captura, no guarda un cero fabricado');
    await page.click('[data-editor-tab="goals"]');await page.click('[data-add-config="metas"]');const last=page.locator('#weeklyReportGoalRows tr').last();await last.locator('[data-field="valor"]').fill('100');await page.click('#weeklyReportSave');assert.match(await page.locator('#weeklyReportSaveStatus').innerText(),/filas repetidas/);await page.click('#weeklyReportDiscard');assert.equal(await month.isDisabled(),false);
    await target.fill('999');await page.evaluate(()=>window.failSave=true);await page.click('#weeklyReportSave');await page.waitForFunction(()=>document.querySelector('#weeklyReportSaveStatus').dataset.error==='true');assert.equal(await target.inputValue(),'999');assert.equal(await month.isDisabled(),true);await page.evaluate(()=>window.failSave=false);await page.click('#weeklyReportDiscard');await page.click('#weeklyReportCloseEditor');
    await page.evaluate(()=>{window.heldNode=document.querySelector('#weeklyReportProviders');window.slow=true;});await cutoff.fill('2026-09-10');await cutoff.dispatchEvent('change');await page.waitForFunction(()=>pending.length===1&&document.querySelector('#weeklyReportStatus').textContent.includes('Datos de Nexo disponibles'));
    assert.equal(await page.evaluate(()=>heldNode===document.querySelector('#weeklyReportProviders')),true,'Conservar el contenedor mientras carga');
    assert.match(await page.locator('#weeklyReportMotos').innerText(),/3\.570,00/);
    assert.match(await page.locator('#weeklyReportProviders').innerText(),/Consultando datos contables/);
    assert.equal(await page.locator('#weeklyReportExcel').isDisabled(),true,'No exportar antes de que Zeus termine');
    await cutoff.fill('2026-09-11');await cutoff.dispatchEvent('change');await page.waitForFunction(()=>pending.length===2&&document.querySelector('#weeklyReportStatus').textContent.includes('11/09/2026'));
    await page.evaluate(()=>{window.heldSalesTable=document.querySelector('#weeklyReportMotos [data-weekly-sales] table');pending[1]();});
    await page.waitForFunction(()=>!document.querySelector('#weeklyReportExcel').disabled);
    assert.equal(await page.evaluate(()=>heldSalesTable===document.querySelector('#weeklyReportMotos [data-weekly-sales] table')),true,'Mantener la tabla de ventas al completar Zeus');
    await page.evaluate(()=>pending[0]());assert.match(await page.locator('#weeklyReportStatus').innerText(),/11\/09\/2026/);await page.evaluate(()=>window.slow=false);
    await page.click('#weeklyReportExcel');await page.waitForFunction(()=>downloads.length===1);assert.match(await page.evaluate(()=>downloads[0].name),/corte-2026-09-11\.xlsx$/);assert.ok(await page.evaluate(()=>downloads[0].blob.size)>20000);
    await page.evaluate(()=>{const create=document.createElement.bind(document);document.createElement=(name,...args)=>{const node=create(name,...args);if(name==='iframe')node.addEventListener('load',()=>node.contentWindow.print=()=>window.printed=node.contentDocument.body.innerText,{once:true});return node;};});await page.click('#weeklyReportPrint');await page.waitForFunction(()=>window.printed);assert.match(await page.evaluate(()=>printed),/Detalle semanal de motos/);await page.locator('iframe').evaluateAll(nodes=>nodes.forEach(node=>node.remove()));
    await page.evaluate(()=>window.failRead=true);await page.getByRole('button',{name:'Consultar',exact:true}).click();
    await page.waitForFunction(()=>document.querySelector('#weeklyReportStatus').textContent.includes('observaciones sobre Zeus'));
    assert.match(await page.locator('#weeklyReportMotos').innerText(),/3\.570,00/);
    assert.equal(await page.locator('#weeklyReportSources .weekly-source').filter({hasText:'Pendiente'}).count(),4);
    await page.evaluate(()=>window.failRead=false);await page.getByRole('button',{name:'Consultar',exact:true}).click();
    await page.waitForFunction(()=>!document.querySelector('#weeklyReportExcel').disabled&&document.querySelector('#weeklyReportStatus').textContent.includes('Actualizado'));
    await page.evaluate(()=>window.scrollTo({top:0,behavior:'instant'}));await page.screenshot({path:path.join(out,'desktop-top.png')});await page.screenshot({path:path.join(out,'desktop.png'),fullPage:true});await page.setViewportSize({width:390,height:844});await page.evaluate(()=>document.body.style.padding='12px');assert.equal(await page.evaluate(()=>document.querySelector('#weeklyReportModule').getBoundingClientRect().right<=innerWidth),true);assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true);await page.screenshot({path:path.join(out,'mobile-top.png')});await page.screenshot({path:path.join(out,'mobile.png'),fullPage:true});
    await page.evaluate(()=>{window.editAllowed=false;state.erpSession.company={id:26,name:'OTRA EMPRESA'};window.resetWeeklyReport();});assert.equal(await page.locator('#weeklyReportEdit').isVisible(),false);assert.equal(await page.locator('#weeklyReportExcel').isDisabled(),true);assert.doesNotMatch(await page.locator('#weeklyReportProviders').innerText(),/334,56/);assert.equal(errors.length,0,errors.join('\n'));
    console.log('Reporte semanal navegador: filtros sin reconstrucción, semanas, datos faltantes, guardado optimista, preservación de metas futuras, formato numérico/borrado, permisos, impresión, Excel y adaptación móvil correctos.');
  }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
