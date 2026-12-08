/* Filtros y autocompletado de los informes de la empresa activa. */
(() => {
  function reportQueryParams(keys, valueFor){
    const params=new URLSearchParams();
    for(const key of keys){
      const value=String(valueFor(key)??'').trim();
      if(value!=='')params.set(key,value);
    }
    return params;
  }

  function create(form, catalogSources={}){
  if(!form)return null;
  const pickers=[];
  const company=()=>String(state.erpSession?.company?.id||'');
  function close(picker){
    clearTimeout(picker.timer);picker.controller?.abort();picker.sequence++;
    picker.results.hidden=true;picker.input.setAttribute('aria-expanded','false');picker.input.removeAttribute('aria-activedescendant');
    picker.results.replaceChildren();
    picker.items=[];picker.active=-1;
  }
  const closeAll=()=>pickers.forEach(close);
  function showMessage(picker,message){
    picker.results.replaceChildren();const node=document.createElement('span');node.className='accounting-lookup-message';node.setAttribute('role','status');node.textContent=message;picker.results.append(node);
    picker.results.hidden=false;picker.input.setAttribute('aria-expanded','true');
  }
  function choose(picker,item){
    picker.code=String(item.valor??item.codigo);picker.label=[item.codigo,item.nombre].filter(Boolean).join(' · ');picker.company=company();picker.input.value=picker.label;
    picker.input.title=picker.label;close(picker);picker.input.focus();picker.input.dispatchEvent(new Event('change',{bubbles:true}));
  }
  async function search(picker){
    const query=picker.input.value.trim(),id=company();
    if(!id||!query||document.activeElement!==picker.input||picker.field.hidden)return;
    picker.controller=new AbortController();const sequence=++picker.sequence;
    showMessage(picker,form.dataset.lookupBase?'Buscando en Nexo…':'Buscando en el catálogo contable…');
    const current=()=>sequence===picker.sequence&&company()===id&&document.activeElement===picker.input&&!picker.field.hidden;
    try{
      const signal=picker.controller.signal;
      const source=catalogSources[picker.kind];
      const data=source?await source(id,query,signal):await apiRequest(`/api/v1/companies/${id}${form.dataset.lookupBase||'/accounting-reports/lookups'}/${picker.catalog}?q=${encodeURIComponent(query)}`,{cache:'no-store',signal});
      if(!current())return;
      picker.items=(data.items||[]).slice(0,12);picker.active=-1;picker.results.replaceChildren();
      if(!picker.items.length){showMessage(picker,'No se encontraron coincidencias.');return;}
      picker.items.forEach((item,index)=>{
        const option=document.createElement('button');option.type='button';option.className='accounting-lookup-option';option.id=`${picker.results.id}-${index}`;
        option.setAttribute('role','option');option.setAttribute('aria-selected','false');option.tabIndex=-1;
        const code=document.createElement('strong'),name=document.createElement('span');code.textContent=item.codigo;name.textContent=item.nombre;if(item.codigo)option.append(code);option.append(name);
        option.addEventListener('pointerdown',event=>event.preventDefault());option.addEventListener('click',()=>choose(picker,item));picker.results.append(option);
      });
      picker.results.hidden=false;picker.input.setAttribute('aria-expanded','true');
    }catch(error){if(current()&&error.name!=='AbortError')showMessage(picker,error.message);}
  }
  function schedule(picker){
    close(picker);picker.code=null;picker.label=null;picker.company=null;picker.input.removeAttribute('title');
    if(picker.input.value.trim())picker.timer=setTimeout(()=>search(picker),220);
  }
  form.querySelectorAll('[data-accounting-lookup]').forEach(field=>{
    const input=field.querySelector('input'),results=field.querySelector('[role="listbox"]');
    const picker={field,input,results,kind:field.dataset.accountingLookup,catalog:field.dataset.lookupCatalog||field.dataset.accountingLookup,items:[],sequence:0,active:-1,controller:null,timer:null,code:null,label:null,company:null};pickers.push(picker);
    input.addEventListener('input',()=>schedule(picker));
    input.addEventListener('focus',()=>{pickers.filter(other=>other!==picker).forEach(close);if(input.value.trim()&&input.value!==picker.label)schedule(picker);});
    input.addEventListener('blur',()=>close(picker));
    input.addEventListener('keydown',event=>{
      if(event.key==='Escape'){event.preventDefault();close(picker);return;}
      if(event.key==='Enter'&&!results.hidden){event.preventDefault();if(picker.items.length)choose(picker,picker.items[Math.max(0,picker.active)]);return;}
      if(!['ArrowDown','ArrowUp'].includes(event.key)||results.hidden||!picker.items.length)return;
      event.preventDefault();picker.active=(picker.active+(event.key==='ArrowDown'?1:picker.active<0?0:-1)+picker.items.length)%picker.items.length;
      [...results.children].forEach((option,index)=>option.setAttribute('aria-selected',String(index===picker.active)));
      const active=results.children[picker.active];input.setAttribute('aria-activedescendant',active.id);active.scrollIntoView({block:'nearest'});
    });
  });
  return {
    closeAll,
    selected(key){const picker=pickers.find(item=>item.kind===key);return Boolean(picker?.code&&picker.company===company()&&picker.input.value===picker.label);},
    value(key){const picker=pickers.find(item=>item.kind===key);return picker&&picker.company===company()&&picker.input.value===picker.label?picker.code:form.elements[key]?.value||'';},
    reset(){closeAll();for(const picker of pickers){picker.code=null;picker.label=null;picker.company=null;picker.input.value='';picker.input.removeAttribute('title');}}
  };
  }
  window.reportQueryParams=reportQueryParams;
  window.createAccountingReportLookups=create;
  window.accountingReportLookups=create(document.querySelector('#accountingReportsForm'));
})();
