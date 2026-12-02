const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const {chromium}=require('playwright');
(async()=>{
  const root=path.resolve(__dirname,'..'),output=path.join(root,'tmp','bank-report-qa');fs.mkdirSync(output,{recursive:true});
  const browser=await chromium.launch({headless:true,channel:'chrome'});
  try{
    const page=await browser.newPage({viewport:{width:1440,height:1000}});
    await page.setContent(fs.readFileSync(path.join(root,'public/index.html'),'utf8').replace(/<script[\s\S]*?<\/script>/g,'').replace(/<link[^>]*>/g,''));
    for(const file of ['styles.css','navigation.css','accounting-reports.css','cash-report.css','bank-report.css'])await page.addStyleTag({path:path.join(root,'public',file)});
    await page.addScriptTag({path:path.join(root,'public/app.js')});
    await page.evaluate(()=>{
      state.runtimeMode='api';state.erpSession={api:true,superAdmin:true,company:{id:3,name:'MOTOCENTRO SA',nit:'900060537-4'}};
      document.querySelector('#companyName').textContent='MOTOCENTRO SA';document.querySelector('#companyNit').textContent='900060537-4';document.querySelector('#loginView').hidden=true;document.querySelector('#erpShell').hidden=false;
      window.calls=[];window.pending=[];window.slow=false;window.downloads=0;
      const first={cuenta:'111005001',nombre:'Corriente principal',bancoCodigo:'07',banco:'BANCO A',cuentaBancaria:'00123456789',saldoInicial:1000},second={cuenta:'112005001',nombre:'Ahorros',bancoCodigo:'01',banco:'BANCO B',cuentaBancaria:'00987654321',saldoInicial:500};
      const all=Array.from({length:61},(_,i)=>({fecha:'2026-12-01',periodo:'202612',fuente:'09',nombreFuente:'Notas',documento:String(i+1).padStart(10,'0'),consecutivo:i+1,cuenta:first.cuenta,nombreCuenta:first.nombre,bancoCodigo:first.bancoCodigo,banco:first.banco,cuentaBancaria:first.cuentaBancaria,nit:'9001',tercero:'Cliente de prueba',centroCosto:'0101',nombreCentro:'Principal',descripcion:'Movimiento bancario',referencia:'REF-'+i,soporte:'0000123',conciliacion:'',unidadNegocio:'Local',usuario:'CAJERO',ingreso:i===60?0:100,egreso:i===60?50:0,saldo:i===60?6950:1000+(i+1)*100}));
      apiRequest=async url=>{
        calls.push(url);const params=new URL(url,'http://test').searchParams;
        if(url.includes('/lookups/')){const kind=new URL(url,'http://test').pathname.split('/').at(-1);return {items:kind==='banco'?[{codigo:'07',nombre:'BANCO A'},{codigo:'01',nombre:'BANCO B'}]:kind==='cuentaBanco'?[{codigo:first.cuenta,nombre:first.nombre+' · '+first.cuentaBancaria}]:[{codigo:'0101',nombre:'Principal'}]};}
        const selected=[first,second].filter(account=>(!params.get('banco')||account.bancoCodigo===params.get('banco'))&&(!params.get('cuenta')||account.cuenta===params.get('cuenta')));
        const rows=all.filter(row=>selected.some(account=>account.cuenta===row.cuenta));
        const cuentas=selected.map(account=>{const lines=rows.filter(row=>row.cuenta===account.cuenta),ingresos=lines.reduce((n,x)=>n+x.ingreso,0),egresos=lines.reduce((n,x)=>n+x.egreso,0);return {...account,ingresos,egresos,saldoFinal:account.saldoInicial+ingresos-egresos};});
        const sum=key=>cuentas.reduce((n,x)=>n+x[key],0),pagina=Number(params.get('pagina')||1);
        const data={desde:params.get('desde'),hasta:params.get('hasta'),generadoEnUtc:'2026-12-01T17:00:00Z',resumen:{saldoInicial:sum('saldoInicial'),ingresos:sum('ingresos'),egresos:sum('egresos'),saldoFinal:sum('saldoFinal'),movimientos:rows.length},cuentas,movimientos:params.has('exportar')?rows:rows.slice((pagina-1)*50,pagina*50),pagina,tamanoPagina:50,totalPaginas:Math.max(1,Math.ceil(rows.length/50))};
        if(slow)return new Promise(resolve=>pending.push(()=>resolve(data)));return data;
      };
      download=(name,blob)=>{window.saved={name,blob};downloads++;};window.kardexExcel={workbook:model=>(window.savedModel=model,new Blob(['excel']))};
    });
    for(const file of ['accounting-report-lookups.js','bank-report.js'])await page.addScriptTag({path:path.join(root,'public',file)});
    await page.evaluate(()=>document.querySelector('#bankReportNav').click());await page.waitForFunction(()=>!document.querySelector('#bankReportExcel').disabled);
    assert.equal(await page.locator('#bankReportRows tr').count(),50);assert.equal(await page.locator('#bankReportAccounts tr').count(),2);assert.equal(await page.locator('[data-bank-total="saldoFinal"]').textContent(),'7.450,00');
    await page.click('#bankReportNext');await page.waitForFunction(()=>document.querySelector('#bankReportPage').textContent.includes('Página 2'));assert.equal(await page.locator('#bankReportRows tr').count(),11);
    await page.click('#bankReportExcel');await page.waitForFunction(()=>window.savedModel);assert.equal(await page.evaluate(()=>savedModel.rows.filter(row=>row[1]==='MOVIMIENTO').length),61);assert.equal(await page.evaluate(()=>savedModel.rows.length),65);
    await page.evaluate(()=>{const create=document.createElement.bind(document);document.createElement=(name,...args)=>{const node=create(name,...args);if(name==='iframe')node.addEventListener('load',()=>{node.contentWindow.print=()=>{window.printedRows=node.contentDocument.querySelector('table:last-of-type tbody').children.length;};},{once:true});return node;};});
    await page.click('#bankReportPrint');await page.waitForFunction(()=>window.printedRows===61);await page.evaluate(()=>document.querySelector('iframe[title="Impresión de Bancos"]').remove());
    const bank=page.locator('#bankReportBankSearch');await bank.fill('banco');assert.equal(await page.locator('#bankReportExcel').isDisabled(),true);
    await page.waitForFunction(()=>document.querySelectorAll('#bankReportBankResults [role="option"]').length===2);await page.locator('#bankReportBankResults [role="option"]').first().click();
    await page.waitForFunction(()=>!document.querySelector('#bankReportExcel').disabled);assert.equal(await page.locator('#bankReportAccounts tr').count(),1);assert.equal(await page.evaluate(()=>calls.filter(url=>url.includes('/bank-report?')).at(-1).includes('banco=07')),true);
    const account=page.locator('#bankReportAccountSearch');await account.fill('001234');await page.waitForFunction(()=>document.querySelectorAll('#bankReportAccountResults [role="option"]').length===1);await account.press('ArrowDown');await account.press('Enter');await page.waitForFunction(()=>!document.querySelector('#bankReportExcel').disabled);
    assert.equal(await page.evaluate(()=>calls.some(url=>url.includes('/lookups/cuentaBanco?q=001234'))),true);assert.equal(await page.evaluate(()=>calls.filter(url=>url.includes('/bank-report?')).at(-1).includes('cuenta=111005001')),true);
    await page.click('#bankReportExcel');await page.waitForFunction(()=>window.savedModel.rows.length===63);assert.match(await page.evaluate(()=>saved.name),/reporte-bancos/);
    await account.fill('');await page.waitForFunction(()=>!document.querySelector('#bankReportExcel').disabled);await page.evaluate(()=>window.slow=true);
    await bank.evaluate(el=>{el.value='01';el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));});await page.waitForFunction(()=>pending.length===1);
    await page.evaluate(()=>window.retained=document.querySelector('#bankReportRows tr'));
    await bank.evaluate(el=>{el.value='07';el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));});assert.equal(await page.evaluate(()=>retained===document.querySelector('#bankReportRows tr')),true);await page.waitForFunction(()=>pending.length===2);
    await page.evaluate(()=>pending[1]());await page.waitForFunction(()=>!document.querySelector('#bankReportExcel').disabled);await page.evaluate(()=>pending[0]());assert.equal(await page.locator('#bankReportRows tr').count(),50);
    await page.evaluate(()=>{window.slow=false;document.querySelector('#bankReportBankSearch').blur();window.scrollTo({top:0,behavior:'instant'});});await page.screenshot({path:path.join(output,'desktop.png'),fullPage:true});
    assert.equal(await page.evaluate(()=>{const wrap=document.querySelector('#bankReportDetail .cash-report-table');return wrap.scrollWidth<=wrap.clientWidth;}),true,'El saldo debe verse completo en escritorio');
    await page.setViewportSize({width:390,height:844});await page.evaluate(()=>{document.body.classList.remove('mobile-nav-open');window.scrollTo({top:0,behavior:'instant'});});await page.waitForFunction(()=>getComputedStyle(document.querySelector('.sidebar')).visibility==='hidden');
    assert.equal(await page.evaluate(()=>document.querySelector('#bankReportModule').getBoundingClientRect().right<=innerWidth),true);await page.screenshot({path:path.join(output,'mobile.png'),fullPage:true});
    await page.evaluate(()=>{state.erpSession.company={id:9};window.resetBankReport();});assert.equal(await bank.inputValue(),'');assert.equal(await account.inputValue(),'');assert.equal(await page.locator('#bankReportExcel').isDisabled(),true);assert.doesNotMatch(await page.locator('#bankReportRows').textContent(),/Cliente de prueba/);
    console.log('Bancos navegador: filtros con buscador, saldos, páginas, impresión/Excel completos, respuestas tardías y empresa aislada correctos.');
  }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
