const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const {chromium}=require('playwright');
(async()=>{
  const root=path.resolve(__dirname,'..'),output=path.join(root,'tmp','cash-report-qa');fs.mkdirSync(output,{recursive:true});
  const browser=await chromium.launch({headless:true,channel:'chrome'});
  try{
    const page=await browser.newPage({viewport:{width:1440,height:1000}});
    await page.setContent(fs.readFileSync(path.join(root,'public/index.html'),'utf8').replace(/<script[\s\S]*?<\/script>/g,'').replace(/<link[^>]*>/g,''));
    for(const file of ['styles.css','navigation.css','cash-report.css'])await page.addStyleTag({path:path.join(root,'public',file)});
    await page.addScriptTag({path:path.join(root,'public/app.js')});
    await page.evaluate(()=>{
      state.runtimeMode='api';state.erpSession={api:true,superAdmin:true,company:{id:3,name:'MOTOCENTRO SA',nit:'900060537-4'}};
      document.querySelector('#companyName').textContent='MOTOCENTRO SA';document.querySelector('#companyNit').textContent='900060537-4';
      document.querySelector('#loginView').hidden=true;document.querySelector('#erpShell').hidden=false;
      window.calls=[];window.responses=[];window.pending=[];window.slow=false;
      window.fixture={desde:'2026-11-01',hasta:'2026-11-26',generadoEnUtc:'2026-11-26T17:00:00Z',
        resumen:{saldoInicial:1000000,ingresos:250000,egresos:100000,saldoFinal:1150000,movimientos:61},
        cuentas:[{cuenta:'110505001',nombre:'Caja Montelíbano',saldoInicial:1000000,ingresos:250000,egresos:100000,saldoFinal:1150000}],
        movimientos:[],pagina:1,totalPaginas:2,tamanoPagina:50};
      const movement={fecha:'2026-11-20',fuente:'09',nombreFuente:'Recibos de caja',cuenta:'110505001',nombreCuenta:'Caja Montelíbano',nit:'12345',tercero:'Cliente de prueba',descripcion:'Recaudo de cartera',referencia:'RC-14',centroCosto:'0101',unidadNegocio:'Local',usuario:'CAJERO',ingreso:5000,egreso:0,saldo:1150000};
      window.allMovements=Array.from({length:61},(_,i)=>({...movement,documento:String(i+1).padStart(10,'0')}));
      apiRequest=async url=>{
        calls.push(url);
        if(url.endsWith('/options'))return {cuentas:[{codigo:'110505001',nombre:'Caja Montelíbano'},{codigo:'110505002',nombre:'Caja Caucasia'}],centros:[{codigo:'0101',nombre:'Montelíbano'}]};
        const params=new URL(url,'http://test').searchParams,page=Number(params.get('pagina')||1),data={...structuredClone(fixture),pagina:page,movimientos:params.has('exportar')?allMovements:allMovements.slice((page-1)*50,page*50),cuenta:params.get('cuenta'),centro:params.get('centro')};
        if(slow)return new Promise(resolve=>pending.push(()=>resolve(data)));
        responses.push(data);return data;
      };
      download=(name,blob)=>window.saved={name,blob};window.kardexExcel={workbook:model=>(window.savedModel=model,new Blob(['excel']))};
    });
    await page.addScriptTag({path:path.join(root,'public/cash-report.js')});
    await page.evaluate(()=>document.querySelector('#cashReportNav').click());
    await page.waitForFunction(()=>document.querySelector('#cashReportExcel').disabled===false);
    assert.equal(await page.locator('#cashReportRows tr').count(),50);
    assert.match(await page.locator('[data-cash-total="saldoInicial"]').textContent(),/1\.000\.000,00/);
    await page.evaluate(()=>window.retained=document.querySelector('#cashReportRows tr'));
    await page.selectOption('#cashReportForm [name="cuenta"]','110505001');
    assert.equal(await page.locator('#cashReportExcel').isDisabled(),true);
    assert.equal(await page.evaluate(()=>document.querySelector('#cashReportRows tr')===retained),true,'No borrar resultados mientras consulta');
    await page.waitForFunction(()=>calls.some(url=>url.includes('cuenta=110505001'))&&!document.querySelector('#cashReportExcel').disabled);
    await page.click('#cashReportNext');await page.waitForFunction(()=>document.querySelector('#cashReportPage').textContent.includes('Página 2'));
    assert.equal(await page.locator('#cashReportRows tr').count(),11);
    await page.click('#cashReportExcel');await page.waitForFunction(()=>window.savedModel);
    assert.equal(await page.evaluate(()=>savedModel.rows.filter(row=>row[1]==='MOVIMIENTO').length),61);
    assert.match(await page.evaluate(()=>saved.name),/reporte-caja/);
    assert.equal(await page.evaluate(()=>calls.at(-1).includes('exportar=true')&&calls.at(-1).includes('cuenta=110505001')),true);
    await page.evaluate(()=>{
      const create=document.createElement.bind(document);
      document.createElement=(name,...args)=>{const node=create(name,...args);if(name==='iframe')node.addEventListener('load',()=>{node.contentWindow.print=()=>{window.printedRows=node.contentDocument.querySelectorAll('table:last-child tbody tr').length;};},{once:true});return node;};
    });
    await page.click('#cashReportPrint');await page.waitForFunction(()=>window.printedRows===61);
    await page.evaluate(()=>document.querySelector('iframe[title="Impresión de Caja"]').remove());
    await page.evaluate(()=>{window.slow=true;});
    await page.selectOption('#cashReportForm [name="cuenta"]','110505002');await page.waitForFunction(()=>pending.length===1);
    await page.selectOption('#cashReportForm [name="cuenta"]','110505001');await page.waitForFunction(()=>pending.length===2);
    await page.evaluate(()=>{pending[1]();});await page.waitForFunction(()=>!document.querySelector('#cashReportExcel').disabled);
    await page.evaluate(()=>{pending[0]();});
    assert.equal(await page.evaluate(()=>document.querySelector('#cashReportForm [name="cuenta"]').value),'110505001');
    await page.evaluate(()=>{window.slow=false;window.scrollTo({top:0,behavior:'instant'});});
    await page.screenshot({path:path.join(output,'desktop.png'),fullPage:true});
    await page.setViewportSize({width:390,height:844});
    await page.evaluate(()=>{document.body.classList.remove('mobile-nav-open');window.scrollTo({top:0,behavior:'instant'});});
    await page.waitForFunction(()=>getComputedStyle(document.querySelector('.sidebar')).visibility==='hidden');
    await page.screenshot({path:path.join(output,'mobile.png'),fullPage:true});
    const overflow=await page.evaluate(()=>document.querySelector('#cashReportModule').getBoundingClientRect().right>innerWidth);
    assert.equal(overflow,false,'Sin desbordamiento horizontal del módulo en móvil');
    await page.evaluate(()=>{state.erpSession.company={id:7,name:'OTRA EMPRESA'};window.resetCashReport();});
    assert.equal(await page.locator('#cashReportExcel').isDisabled(),true);
    assert.doesNotMatch(await page.locator('#cashReportRows').textContent(),/Cliente de prueba/);
    console.log('Caja navegador: filtros automáticos sin vaciado, páginas, Excel completo, respuestas tardías y cambio de empresa correctos.');
  }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
