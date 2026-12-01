const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const {chromium}=require('playwright');
(async()=>{
  const root=path.resolve(__dirname,'..'),output=path.join(root,'tmp','collections-report-qa');fs.mkdirSync(output,{recursive:true});
  const browser=await chromium.launch({headless:true,channel:'chrome'});
  try{
    const page=await browser.newPage({viewport:{width:1440,height:1000}});
    await page.setContent(fs.readFileSync(path.join(root,'public/index.html'),'utf8').replace(/<script[\s\S]*?<\/script>/g,'').replace(/<link[^>]*>/g,''));
    for(const file of ['styles.css','navigation.css','accounting-reports.css','cash-report.css','portfolio-collection-report.css'])await page.addStyleTag({path:path.join(root,'public',file)});
    await page.addScriptTag({path:path.join(root,'public/app.js')});
    await page.evaluate(()=>{
      state.runtimeMode='api';state.erpSession={api:true,superAdmin:true,company:{id:3,name:'MOTOCENTRO SA',nit:'900060537-4'}};
      document.querySelector('#companyName').textContent='MOTOCENTRO SA';document.querySelector('#companyNit').textContent='900060537-4';
      document.querySelector('#loginView').hidden=true;document.querySelector('#erpShell').hidden=false;
      window.calls=[];window.pending=[];window.slow=false;
      window.allApplications=Array.from({length:61},(_,i)=>({fecha:'2026-12-01',periodo:'202612',fuente:i===60?'RB':'36',nombreFuente:i===60?'Recibos de banco':'Recibos de caja',comprobante:String(Math.max(1,i)).padStart(10,'0'),consecutivo:i+1,nit:i===60?'9002':'9001',cliente:i===60?'CLIENTE DOS':'FÁBRICA MOTO S.A.',codigoCliente:'C1',tipoFactura:'FA',factura:'F-'+i,vencimiento:'2027-01-05',referencia:'REF-'+i,cuenta:'130520005',nombreCuenta:'Cartera motos',centroCosto:'0101',nombreCentro:'Montelíbano',unidadNegocio:'Local',usuario:'CAJERO',descripcion:'Abono cuota',abono:i===60?0:1000,debito:i===60?10:0,neto:i===60?-10:1000}));
      apiRequest=async url=>{
        calls.push(url);const params=new URL(url,'http://test').searchParams;
        if(url.includes('/lookups/')){
          const kind=new URL(url,'http://test').pathname.split('/').at(-1),items=kind==='tercero'?[{codigo:'9001',nombre:'FÁBRICA MOTO S.A.'}]:kind==='cartera'?[{codigo:'130520005',nombre:'Cartera motos'}]:kind==='centro'?[{codigo:'0101',nombre:'Montelíbano'}]:[{codigo:'36',nombre:'Recibos de caja'}];return {items};
        }
        let rows=allApplications.filter(row=>(!params.get('tercero')||row.nit===params.get('tercero'))&&(!params.get('fuente')||row.fuente===params.get('fuente'))&&(!params.get('q')||row.factura.includes(params.get('q'))||row.comprobante.includes(params.get('q')))&&(!params.get('movimiento')||(params.get('movimiento')==='ABONO'?row.abono>0:row.debito>0)));
        const abonos=rows.reduce((sum,row)=>sum+row.abono,0),debitos=rows.reduce((sum,row)=>sum+row.debito,0),docs=new Set(rows.map(row=>row.fuente+'-'+row.comprobante));
        const fuentes=[...new Set(rows.map(row=>row.fuente))].map(fuente=>{const selected=rows.filter(row=>row.fuente===fuente);return {fuente,nombre:selected[0].nombreFuente,comprobantes:new Set(selected.map(row=>row.comprobante)).size,aplicaciones:selected.length,abonos:selected.reduce((n,x)=>n+x.abono,0),debitos:selected.reduce((n,x)=>n+x.debito,0),neto:selected.reduce((n,x)=>n+x.neto,0)};});
        const pagina=Number(params.get('pagina')||1),data={desde:params.get('desde'),hasta:params.get('hasta'),generadoEnUtc:'2026-12-01T17:00:00Z',resumen:{abonos,debitos,neto:abonos-debitos,aplicaciones:rows.length,comprobantes:docs.size,clientes:new Set(rows.map(row=>row.nit)).size},fuentes,aplicaciones:params.has('exportar')?rows:rows.slice((pagina-1)*50,pagina*50),pagina,tamanoPagina:50,totalPaginas:Math.max(1,Math.ceil(rows.length/50))};
        if(slow)return new Promise(resolve=>pending.push(()=>resolve(data)));return data;
      };
      download=(name,blob)=>window.saved={name,blob};window.kardexExcel={workbook:model=>(window.savedModel=model,new Blob(['excel']))};
    });
    for(const file of ['accounting-report-lookups.js','portfolio-collection-report.js'])await page.addScriptTag({path:path.join(root,'public',file)});
    await page.evaluate(()=>document.querySelector('#collectionsReportNav').click());await page.waitForFunction(()=>!document.querySelector('#collectionsReportExcel').disabled);
    assert.equal(await page.locator('#collectionsReportRows tr').count(),50);assert.equal(await page.locator('[data-collection-total="comprobantes"]').textContent(),'60');
    await page.click('#collectionsReportNext');await page.waitForFunction(()=>document.querySelector('#collectionsReportPage').textContent.includes('Página 2'));
    assert.equal(await page.locator('#collectionsReportRows tr').count(),11);
    await page.click('#collectionsReportExcel');await page.waitForFunction(()=>window.savedModel);
    assert.equal(await page.evaluate(()=>savedModel.rows.length),61);assert.equal(await page.evaluate(()=>savedModel.totals[22]),59990);
    await page.evaluate(()=>{const create=document.createElement.bind(document);document.createElement=(name,...args)=>{const node=create(name,...args);if(name==='iframe')node.addEventListener('load',()=>{node.contentWindow.print=()=>{window.printed=node.contentDocument.querySelector('table:last-of-type tbody').children.length;};},{once:true});return node;};});
    await page.click('#collectionsReportPrint');await page.waitForFunction(()=>window.printed===61);await page.evaluate(()=>document.querySelector('iframe[title="Impresión de recaudo de cartera"]').remove());
    const client=page.locator('#collectionsClientSearch');await client.fill('fabrica');
    assert.equal(await page.locator('#collectionsReportExcel').isDisabled(),true);
    await page.waitForFunction(()=>document.querySelector('#collectionsClientSearch').getAttribute('aria-expanded')==='true'&&document.querySelectorAll('#collectionsClientResults [role="option"]').length===1);
    await page.locator('#collectionsClientResults [role="option"]').click();
    await page.waitForFunction(()=>!document.querySelector('#collectionsReportExcel').disabled&&document.querySelector('#collectionsReportCount').textContent.includes('60 aplicaciones'));
    assert.equal(await page.evaluate(()=>calls.filter(url=>url.includes('/collections-report?')).at(-1).includes('terceroExacto=true')),true);
    await page.evaluate(()=>window.retained=document.querySelector('#collectionsReportRows tr'));
    await page.selectOption('#collectionsReportForm [name="movimiento"]','ABONO');
    assert.equal(await page.evaluate(()=>retained===document.querySelector('#collectionsReportRows tr')),true,'No vaciar la pantalla mientras cambia un filtro');
    await page.waitForFunction(()=>!document.querySelector('#collectionsReportExcel').disabled);
    await page.locator('#collectionsReportForm [name="q"]').fill('F-1');await page.waitForFunction(()=>!document.querySelector('#collectionsReportExcel').disabled);
    await page.click('#collectionsReportExcel');await page.waitForFunction(()=>window.savedModel.rows.length===11);
    assert.match(await page.evaluate(()=>savedModel.contextRows[3]),/F-1/);assert.equal(await page.evaluate(()=>calls.at(-1).includes('exportar=true')&&calls.at(-1).includes('q=F-1')),true);
    await page.evaluate(()=>window.slow=true);
    await page.locator('#collectionsReportForm [name="q"]').fill('viejo');await page.waitForFunction(()=>pending.length===1);
    await page.locator('#collectionsReportForm [name="q"]').fill('F-1');await page.waitForFunction(()=>pending.length===2);
    await page.evaluate(()=>pending[1]());await page.waitForFunction(()=>!document.querySelector('#collectionsReportExcel').disabled);await page.evaluate(()=>pending[0]());
    assert.equal(await page.locator('#collectionsReportRows tr').count(),11);
    await page.evaluate(()=>{window.slow=false;window.scrollTo({top:0,behavior:'instant'});});
    await page.screenshot({path:path.join(output,'desktop.png'),fullPage:true});await page.setViewportSize({width:390,height:844});
    await page.evaluate(()=>{document.body.classList.remove('mobile-nav-open');window.scrollTo({top:0,behavior:'instant'});});await page.waitForFunction(()=>getComputedStyle(document.querySelector('.sidebar')).visibility==='hidden');
    assert.equal(await page.evaluate(()=>document.querySelector('#collectionsReportModule').getBoundingClientRect().right<=innerWidth),true);
    await page.screenshot({path:path.join(output,'mobile.png'),fullPage:true});
    await page.evaluate(()=>{state.erpSession.company={id:9};window.resetCollectionsReport();});
    assert.equal(await client.inputValue(),'');assert.equal(await page.locator('#collectionsReportExcel').isDisabled(),true);assert.doesNotMatch(await page.locator('#collectionsReportRows').textContent(),/FÁBRICA/);
    console.log('Recaudo navegador: buscadores, filtros automáticos, paginación estable, impresión/Excel completos y cambio de empresa correctos.');
  }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
