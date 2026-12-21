(() => {
  const PAGE_SIZE = 30;
  const BATCH_LIMIT = 500;
  const ARCHIVE_LIMIT = 8 * 1024 * 1024;
  const XML_LIMIT = 32 * 1024 * 1024;
  const MAX_SHEET_ROWS = 60000;
  const formatPrice = new Intl.NumberFormat('es-CO', { minimumFractionDigits: 0, maximumFractionDigits: 2 });
  const fold = value => String(value ?? '').trim().normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
  const codeKey = value => String(value ?? '').trim().toUpperCase();
  const headers = ['Código', 'Descripción', 'Categoría', 'Marca', 'Precio vigente con IVA', 'Nuevo precio con IVA'];
  const blank = value => value == null || String(value).trim() === '';
  const priceText = value => value == null ? 'Sin precio' : '$ ' + formatPrice.format(value);

  function positivePrice(value) {
    const text = String(value ?? '').trim();
    if (!/^\d{1,15}(?:[.,]\d{1,2})?$/.test(text)) return null;
    const [whole, decimals = ''] = text.replace(',', '.').split('.');
    const cents = Number(whole) * 100 + Number(decimals.padEnd(2, '0'));
    const price = cents / 100;
    return cents > 0 && Number.isSafeInteger(cents) && Math.round(price * 100) === cents ? price : null;
  }

  function reviewInputs(inputs, articles, { fromExcel = false, hasPreviousPrice = false } = {}) {
    const catalog = new Map(articles.map(item => [codeKey(item.code), item]));
    const seen = new Set();
    const changes = [], issues = [];
    for (const input of inputs) {
      if (blank(input.price) && !input.priceFormula) continue;
      const code = codeKey(input.code);
      const source = input.row == null ? (input.code || 'Código vacío') : 'Fila ' + input.row;
      const fail = message => { issues.push(source + (input.row && code ? ' · ' + code : '') + ': ' + message); };
      if (!code || input.codeFormula) { fail('escribe un código de artículo sin fórmulas.'); continue; }
      if (fromExcel && typeof input.code !== 'string') { fail('el código debe estar guardado como texto para preservar los ceros iniciales.'); continue; }
      if (seen.has(code)) { fail('código repetido.'); continue; }
      seen.add(code);
      const article = catalog.get(code);
      if (!article) { fail('no existe un artículo activo con ese código.'); continue; }
      const price = input.priceFormula ? null : positivePrice(input.price);
      if (price == null) { fail('ingresa un precio mayor a cero, con hasta dos decimales y sin fórmulas ni separador de miles.'); continue; }
      const currentPrice = article.price ?? null;
      if (price === currentPrice) continue;
      if (hasPreviousPrice) {
        const previous = blank(input.previousPrice) ? null : Number(String(input.previousPrice).trim().replace(',', '.'));
        if (input.previousFormula || previous !== currentPrice) {
          fail('el precio vigente en el archivo ya no coincide con el de Nexo. Descarga nuevamente la lista.');
          continue;
        }
      }
      changes.push({ code: article.code, name: article.name, price, previousPrice: currentPrice });
    }
    if (changes.length > BATCH_LIMIT) issues.push('Puedes guardar hasta ' + BATCH_LIMIT + ' precios por vez. Divide los cambios en lotes más pequeños.');
    return { changes, issues };
  }

  async function readArchive(blob) {
    if (blob.size > ARCHIVE_LIMIT) throw new Error('El archivo supera el máximo de 8 MB.');
    const bytes = new Uint8Array(await blob.arrayBuffer());
    if (bytes.length < 22) throw new Error('El archivo .xlsx no es válido.');
    const data = new DataView(bytes.buffer);
    const u16 = offset => data.getUint16(offset, true);
    const u32 = offset => data.getUint32(offset, true);
    const decoder = new TextDecoder('utf-8', { fatal: true });
    const invalid = () => new Error('El archivo .xlsx está dañado o usa un formato no admitido.');
    let end = bytes.length - 22;
    const first = Math.max(0, end - 65535);
    while (end >= first && (u32(end) !== 0x06054b50 || end + 22 + u16(end + 20) !== bytes.length)) end--;
    if (end < first || u16(end + 4) || u16(end + 6) || u16(end + 8) !== u16(end + 10)) throw invalid();
    const count = u16(end + 10), centralOffset = u32(end + 16), centralSize = u32(end + 12);
    if (count > 1024 || centralOffset + centralSize > end) throw invalid();
    const entries = new Map();
    for (let i = 0, offset = centralOffset; i < count; i++) {
      if (offset + 46 > end || u32(offset) !== 0x02014b50) throw invalid();
      const nameSize = u16(offset + 28), next = offset + 46 + nameSize + u16(offset + 30) + u16(offset + 32);
      if (next > centralOffset + centralSize) throw invalid();
      const name = decoder.decode(bytes.subarray(offset + 46, offset + 46 + nameSize));
      if (entries.has(name)) throw invalid();
      entries.set(name, { flags: u16(offset + 8), method: u16(offset + 10), packed: u32(offset + 20), size: u32(offset + 24), local: u32(offset + 42) });
      offset = next;
    }
    let decodedBytes = 0;
    return async (name, required = true) => {
      const entry = entries.get(name);
      if (!entry) {
        if (required) throw invalid();
        return null;
      }
      const { local, packed, size, flags, method } = entry;
      if (size + decodedBytes > XML_LIMIT || flags & 1 || ![0, 8].includes(method) || local + 30 > centralOffset || u32(local) !== 0x04034b50) throw invalid();
      const start = local + 30 + u16(local + 26) + u16(local + 28);
      if (start + packed > centralOffset || method === 0 && packed !== size) throw invalid();
      decodedBytes += size;
      const raw = bytes.subarray(start, start + packed);
      if (method === 0) return decoder.decode(raw);
      if (typeof DecompressionStream !== 'function') throw new Error('Para leer el Excel utiliza una versión actual de Chrome o Edge.');
      const reader = new Blob([raw]).stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
      const output = new Uint8Array(size);
      let written = 0;
      try {
        while (true) {
          const { value, done } = await reader.read();
          if (done) break;
          if (written + value.length > size) throw invalid();
          output.set(value, written);
          written += value.length;
        }
      } finally {
        await reader.cancel().catch(() => {});
      }
      if (written !== size) throw invalid();
      return decoder.decode(output);
    };
  }

  function parseXml(xml) {
    if (/<!(?:DOCTYPE|ENTITY)\b/i.test(xml)) throw new Error('No se admiten documentos Excel con declaraciones XML externas.');
    const doc = new DOMParser().parseFromString(xml, 'application/xml');
    if (doc.getElementsByTagName('parsererror').length) throw new Error('El contenido del archivo Excel no es válido.');
    return doc;
  }

  const nodes = (parent, name) => Array.from(parent.getElementsByTagNameNS('*', name));
  const child = (parent, name) => Array.from(parent.children).find(element => element.localName === name);
  const cellLetter = cell => /^[A-Z]+(?=\d+$)/.exec(cell.getAttribute('r') || '')?.[0];

  function worksheetPart(relation) {
    const target = relation?.getAttribute('Target') || '';
    if (!target || relation.getAttribute('TargetMode') === 'External' || /[\\:%]/.test(target)) {
      throw new Error('El archivo contiene una hoja no admitida.');
    }
    const path = target.startsWith('/') ? target.slice(1) : 'xl/' + target;
    if (path.split('/').some(part => !part || part === '..' || part === '.')) throw new Error('El archivo contiene una hoja no admitida.');
    return path;
  }

  async function readWorkbook(file) {
    if (!/\.xlsx$/i.test(file.name || '')) throw new Error('Selecciona un archivo de Excel con extensión .xlsx.');
    const read = await readArchive(file);
    const book = parseXml(await read('xl/workbook.xml'));
    const relations = nodes(parseXml(await read('xl/_rels/workbook.xml.rels')), 'Relationship');
    const sheets = nodes(book, 'sheet');
    const sheet = sheets.find(element => fold(element.getAttribute('name')) === 'lista de precios') || sheets[0];
    if (!sheet) throw new Error('El archivo no contiene hojas.');
    const relationshipId = Array.from(sheet.attributes).find(attribute => attribute.localName === 'id')?.value;
    const relation = relations.find(element => element.getAttribute('Id') === relationshipId && element.getAttribute('Type')?.endsWith('/worksheet'));
    const sharedRelation = relations.find(element => element.getAttribute('Type')?.endsWith('/sharedStrings'));
    const sharedXml = sharedRelation ? await read(worksheetPart(sharedRelation)) : await read('xl/sharedStrings.xml', false);
    const textContent = element => nodes(element, 't').filter(t => t.parentElement?.localName !== 'rPh').map(t => t.textContent).join('');
    const shared = sharedXml ? nodes(parseXml(sharedXml), 'si').map(textContent) : [];
    const sheetXml = parseXml(await read(worksheetPart(relation)));
    const rows = nodes(sheetXml, 'row');
    if (rows.length > MAX_SHEET_ROWS) throw new Error('La hoja supera ' + MAX_SHEET_ROWS.toLocaleString('es-CO') + ' filas.');
    function value(cell) {
      if (!cell) return null;
      const type = cell.getAttribute('t');
      const raw = child(cell, 'v')?.textContent;
      if (type === 'inlineStr') return textContent(cell);
      if (type === 's') return raw == null ? null : shared[Number(raw)];
      if (type === 'str') return raw ?? null;
      if (raw == null || raw === '') return null;
      return type && type !== 'n' ? 'valor no admitido' : Number(raw);
    }
    const aliases = {
      code: ['codigo', 'codigo interno', 'codigo del articulo'],
      price: ['nuevo precio con iva', 'precio con iva', 'precio de lista con iva', 'precio'],
      previous: ['precio vigente con iva']
    };
    let columns, dataStart, sourceCompany;
    for (let i = 0; i < Math.min(25, rows.length); i++) {
      const headings = Array.from(rows[i].children).filter(cell => cell.localName === 'c').map(cell => [fold(value(cell)), cellLetter(cell)]);
      for (const [text] of headings) {
        const marker = /^empresa nexo:\s*(\d+)$/.exec(text);
        if (marker) sourceCompany = marker[1];
      }
      const codes = headings.filter(([label]) => aliases.code.includes(label));
      const prices = headings.filter(([label]) => aliases.price.includes(label));
      const previous = headings.filter(([label]) => aliases.previous.includes(label));
      if (codes.length && prices.length) {
        if (codes.length !== 1 || prices.length !== 1 || previous.length > 1) throw new Error('Hay encabezados de código o precio repetidos.');
        columns = { code: codes[0][1], price: prices[0][1], previous: previous[0]?.[1] };
        dataStart = i + 1;
        break;
      }
    }
    if (!columns?.code || !columns?.price) throw new Error('La hoja debe tener las columnas «Código» y «Nuevo precio con IVA». Descarga el Excel de Nexo para usar ese formato.');
    const inputs = rows.slice(dataStart).map((row, offset) => {
      const cells = new Map(Array.from(row.children).filter(cell => cell.localName === 'c').map(cell => [cellLetter(cell), cell]));
      const code = cells.get(columns.code), price = cells.get(columns.price), previous = columns.previous && cells.get(columns.previous);
      return { row: Number(row.getAttribute('r')) || offset + dataStart + 1, code: value(code), price: value(price), previousPrice: value(previous),
        codeFormula: code && child(code, 'f'), priceFormula: price && child(price, 'f'), previousFormula: previous && child(previous, 'f') };
    });
    return { inputs, hasPreviousPrice: Boolean(columns.previous), sourceCompany };
  }

  function buildWorkbook(company, articles) {
    return window.kardexExcel.workbook({
      view: 'price-list', sheetName: 'Lista de precios', company,
      contextRows: [
        'Lista de precios con IVA', company.name || 'Empresa actual',
        'Edita únicamente «Nuevo precio con IVA».', 'Deja la celda vacía si el precio no debe cambiar.',
        'Mantén los códigos como texto; no borres los ceros iniciales.', 'Escribe precios positivos con hasta dos decimales.',
        'Sube el archivo a Nexo y revisa los cambios antes de guardar (máx. 500).', 'Empresa Nexo: ' + company.id
      ],
      columns: headers.map((label, index) => ({
        label, type: index < 4 ? 'text' : 'money', width: [20, 49, 23, 22, 25, 26][index]
      })),
      rows: articles.map(item => [item.code, item.name, item.category, item.brand, item.price, null])
    });
  }

  const model = { company: null, rows: [], drafts: new Map(), page: 1, preview: null, busy: false, loaded: false, message: '', error: false };
  const catalog = () => elements.masterTable.closest('.master-catalog');
  const isCurrent = () => state.masterView === 'price-list' && !elements.masterDataModule.hidden && model.company === state.erpSession?.company;
  const endpoint = company => '/api/v1/companies/' + company.id + '/master-data/price-list';

  function make(tag, text, className) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    return node;
  }
  function button(label, action, primary = false, disabled = false) {
    const el = make('button', label, 'button ' + (primary ? 'primary' : 'secondary'));
    el.type = 'button';
    el.disabled = disabled;
    el.addEventListener('click', action);
    return el;
  }
  function filterRows() {
    const terms = fold(elements.masterSearch.value).split(/\s+/).filter(Boolean);
    return model.rows.filter(row => {
      const text = fold([row.code, row.name, row.category, row.brand].join(' '));
      return terms.every(term => text.includes(term));
    });
  }
  function updateButtons(root) {
    root.querySelector('[data-review]').disabled = model.busy || !model.drafts.size;
    root.querySelector('[data-clear]').disabled = model.busy || !model.drafts.size;
    root.querySelector('[data-count]').textContent = model.drafts.size + (model.drafts.size === 1 ? ' cambio pendiente' : ' cambios pendientes');
  }
  function render(page = model.page, options = {}) {
    if (!isCurrent()) return;
    elements.addMasterRecord.hidden = true;
    elements.masterStats.hidden = true;
    elements.masterClientPager.hidden = true;
    elements.masterSearch.hidden = Boolean(model.preview);
    elements.masterSearch.placeholder = 'Buscar por código, descripción, categoría o marca…';
    catalog().classList.add('price-list-master');
    showMasterNotice(model.message, model.error);
    const toolbar = make('div', null, 'price-list-toolbar');
    if (model.preview) return renderPreview(toolbar, options.focus);
    const rows = filterRows();
    const totalPages = Math.max(1, Math.ceil(rows.length / PAGE_SIZE));
    model.page = Math.max(1, Math.min(page, totalPages));
    const first = (model.page - 1) * PAGE_SIZE;
    const visible = rows.slice(first, first + PAGE_SIZE);
    elements.masterCount.textContent = model.loaded ? rows.length + ' de ' + model.rows.length + ' artículos' : '';
    const file = make('input');
    file.type = 'file'; file.hidden = true; file.accept = '.xlsx';
    file.addEventListener('change', () => { if (file.files[0]) void previewFile(file.files[0]); });
    const download = button('Descargar Excel', () => downloadWorkbook(), false, model.busy || !rows.length);
    const refresh = button('Actualizar lista', () => void open(true), false, model.busy || Boolean(model.drafts.size));
    const upload = button('Subir Excel', () => file.click(), false, model.busy || !model.loaded || Boolean(model.drafts.size));
    upload.title = model.drafts.size ? 'Revisa o descarta la edición en pantalla antes de subir otro lote.' : '';
    const clear = button('Descartar edición', () => { model.drafts.clear(); render(); });
    clear.dataset.clear = '';
    const review = button('Revisar cambios', () => {
      model.preview = { ...reviewInputs(Array.from(model.drafts, ([code, price]) => ({ code, price })), model.rows), origin: 'screen' };
      setMessage('');
      render(model.page, { focus: true });
    }, true);
    review.dataset.review = '';
    const count = make('span'); count.dataset.count = ''; count.setAttribute('role', 'status');
    toolbar.append(download, upload, refresh, clear, review, count, file);
    updateButtons(toolbar);
    const wrapper = make('div', null, 'price-list-content');
    wrapper.append(toolbar, make('p', 'Los precios incluyen IVA. Las celdas vacías no cambian el precio vigente. Revisa antes de aplicar.', 'price-list-tip'));
    elements.masterTable.replaceChildren(wrapper);
    if (!model.loaded) {
      wrapper.append(emptyMessage(model.busy ? 'Cargando lista de precios…' : 'No se pudo cargar la lista de precios.'));
      if (!model.busy) wrapper.append(button('Volver a intentar', () => void open(true)));
      return;
    }
    if (!visible.length) { wrapper.append(emptyMessage('No hay artículos activos para mostrar.')); return; }
    const table = buildDataTable(headers, visible.map(row => [row.code, row.name, row.category || '—', row.brand || '—', priceText(row.price), '']));
    table.querySelectorAll('tbody tr').forEach((tr, index) => {
      const row = visible[index];
      const input = make('input', null, 'price-list-input');
      input.type = 'text'; input.inputMode = 'decimal'; input.maxLength = 18; input.disabled = model.busy; input.placeholder = 'Sin cambio';
      input.setAttribute('aria-label', 'Nuevo precio con IVA para ' + row.code);
      input.value = model.drafts.get(row.code) || '';
      input.addEventListener('input', () => {
        if (input.value.trim()) model.drafts.set(row.code, input.value);
        else model.drafts.delete(row.code);
        upload.disabled = Boolean(model.drafts.size);
        refresh.disabled = Boolean(model.drafts.size);
        upload.title = model.drafts.size ? 'Revisa o descarta la edición en pantalla antes de subir otro lote.' : '';
        updateButtons(toolbar);
      });
      tr.lastElementChild.replaceChildren(input);
    });
    wrapper.append(table);
    const pager = make('nav', null, 'master-client-pager');
    pager.setAttribute('aria-label', 'Páginas de precios');
    pager.append(button('Anterior', () => render(model.page - 1), false, model.page <= 1),
      make('span', 'Página ' + model.page + ' de ' + totalPages),
      button('Siguiente', () => render(model.page + 1), false, model.page >= totalPages));
    wrapper.append(pager);
  }

  function renderPreview(toolbar, focus) {
    const { changes, issues, origin } = model.preview;
    elements.masterCount.textContent = changes.length + ' cambios · ' + issues.length + ' incidencias';
    const heading = make('h3', 'Vista previa del lote');
    heading.tabIndex = -1;
    toolbar.append(button(origin === 'screen' ? 'Volver a editar' : 'Cancelar importación', () => {
      model.preview = null; setMessage(''); render();
    }, false, model.busy), button(model.busy ? 'Guardando…' : 'Aplicar ' + changes.length + ' cambios', () => void applyChanges(),
      true, model.busy || !changes.length || Boolean(issues.length)));
    const wrapper = make('div', null, 'price-list-content');
    wrapper.append(heading, make('p', issues.length ? 'Corrige las incidencias. No se guardará ningún cambio hasta corregirlas todas.'
      : 'Verifica el precio vigente y el nuevo. Empresa: ' + (model.company.name || 'empresa actual') + '.', 'price-list-tip'), toolbar);
    if (issues.length) {
      const list = make('ul', null, 'master-notice error price-list-issues');
      for (const issue of issues) list.append(make('li', issue));
      wrapper.append(list);
    }
    if (changes.length) wrapper.append(buildDataTable(['Código', 'Descripción', 'Precio vigente con IVA', 'Nuevo precio con IVA'],
      changes.map(item => [item.code, item.name, priceText(item.previousPrice), priceText(item.price)])));
    else if (!issues.length) wrapper.append(emptyMessage('No hay precios nuevos distintos a los vigentes.'));
    elements.masterTable.replaceChildren(wrapper);
    if (focus) heading.focus({ preventScroll: true });
  }

  function setMessage(message, error = false) {
    model.message = message;
    model.error = error;
    if (isCurrent()) showMasterNotice(message, error);
  }

  async function open(retry = false) {
    const company = state.erpSession?.company;
    if (!company || !isMasterViewAllowed('price-list')) return;
    if (!retry && model.company === company && (model.busy || model.drafts.size || model.preview)) { render(); return; }
    Object.assign(model, { company, rows: [], drafts: new Map(), page: 1, preview: null, busy: true, loaded: false, message: '', error: false });
    const operation = {};
    model.operation = operation;
    render();
    try {
      const result = await apiRequest(endpoint(company), { cache: 'no-store' });
      if (model.operation !== operation) return;
      if (!Array.isArray(result?.items)) throw new Error('La API no devolvió una lista de precios válida.');
      model.rows = result.items;
      model.loaded = true;
    } catch (error) {
      if (model.operation === operation) setMessage(error.message, true);
    } finally {
      if (model.operation === operation) { model.busy = false; if (isCurrent()) render(); }
    }
  }

  function downloadWorkbook() {
    try {
      const blob = buildWorkbook(model.company, filterRows());
      const url = URL.createObjectURL(blob);
      const link = make('a');
      link.href = url;
      link.download = 'lista-de-precios.xlsx';
      document.body.append(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) { setMessage(error.message, true); }
  }

  async function previewFile(file) {
    if (model.busy || model.drafts.size) return;
    const operation = model.operation;
    model.busy = true;
    setMessage('Leyendo el archivo…');
    render();
    try {
      const { inputs, hasPreviousPrice, sourceCompany } = await readWorkbook(file);
      if (model.operation !== operation) return;
      if (sourceCompany && sourceCompany !== String(model.company.id)) throw new Error('El archivo se descargó para otra empresa. Descarga la lista de la empresa actual.');
      model.preview = { ...reviewInputs(inputs, model.rows, { fromExcel: true, hasPreviousPrice }), origin: 'excel' };
      setMessage('');
    } catch (error) {
      if (model.operation === operation) setMessage(error.message, true);
    } finally {
      if (model.operation === operation) { model.busy = false; if (isCurrent()) render(model.page, { focus: true }); }
    }
  }

  async function applyChanges() {
    if (!isCurrent() || model.busy || !model.preview?.changes.length || model.preview.issues.length) return;
    const { company, operation, preview } = model;
    model.busy = true;
    setMessage('');
    render();
    try {
      const result = await apiRequest(endpoint(company), { method: 'PUT', body: JSON.stringify({
        items: preview.changes.map(({ code, price, previousPrice }) => ({ code, price, previousPrice }))
      }) });
      if (model.operation !== operation) return;
      const prices = new Map(preview.changes.map(item => [codeKey(item.code), item.price]));
      model.rows = model.rows.map(item => prices.has(codeKey(item.code)) ? ({ ...item, price: prices.get(codeKey(item.code)) }) : item);
      model.drafts.clear();
      model.preview = null;
      setMessage(result.updated + (result.updated === 1 ? ' precio actualizado.' : ' precios actualizados.'));
      void refreshArticleMaster();
    } catch (error) {
      if (model.operation !== operation) return;
      setMessage(error.message, true);
      if (error.status === 409) {
        model.preview.issues.push('El lote quedó desactualizado. Cancela la vista previa y vuelve a consultar los precios antes de aplicar.');
      }
    } finally {
      if (model.operation === operation) { model.busy = false; if (isCurrent()) render(); }
    }
  }

  window.erpPriceList = { open, render, readWorkbook, reviewInputs, buildWorkbook };
})();
