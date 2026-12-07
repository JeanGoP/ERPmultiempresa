(() => {
  const root = $('#inventoryArticleCatalogModule');
  const nav = $('#inventoryArticleCatalogNav');
  if (!root || !nav) return;

  const form = $('#inventoryArticleCatalogForm');
  const search = $('#inventoryArticleCatalogSearch');
  const status = $('#inventoryArticleCatalogStatus');
  const panel = $('#inventoryArticleCatalogPanel');
  const rows = $('#inventoryArticleCatalogRows');
  const pageLabel = $('#inventoryArticleCatalogPage');
  const previous = $('#inventoryArticleCatalogPrevious');
  const next = $('#inventoryArticleCatalogNext');
  const submit = form.querySelector('button[type="submit"]');

  let controller = null;
  let searchTimer = null;
  let page = 1;
  let failedPage = null;

  function cancelQuery() {
    clearTimeout(searchTimer);
    controller?.abort();
    controller = null;
  }

  function renderEmpty(message) {
    const row = document.createElement('tr');
    const cell = document.createElement('td');
    cell.className = 'cash-report-empty';
    cell.colSpan = 5;
    cell.textContent = message;
    row.append(cell);
    rows.replaceChildren(row);
  }

  function setStatus(message, error = false) {
    status.textContent = message;
    status.dataset.error = String(error);
  }

  function renderPending() {
    previous.disabled = true;
    next.disabled = true;
    pageLabel.textContent = '';
    panel.setAttribute('aria-busy', 'true');
    renderEmpty('Consultando artículos…');
    setStatus('Consultando la base de inventario.');
  }

  function renderItems(items) {
    const fragment = document.createDocumentFragment();
    for (const item of items) {
      const row = document.createElement('tr');
      const stateLabel = item.activo == null ? null : item.activo ? 'Activo' : 'Inactivo';
      for (const value of [item.codigo, item.descripcion, item.codigoBarras, item.presentacion, stateLabel]) {
        const cell = document.createElement('td');
        cell.textContent = value ?? '—';
        row.append(cell);
      }
      fragment.append(row);
    }
    rows.replaceChildren(fragment);
  }

  async function load(newPage = 1) {
    cancelQuery();
    const companyId = state.erpSession?.company?.id;
    if (root.hidden || !companyId || !canUseInventoryArticleCatalog()) return;

    const request = new AbortController();
    const activeRequest = () => request === controller && !root.hidden && companyId === state.erpSession?.company?.id;
    controller = request;
    failedPage = null;
    submit.textContent = 'Consultar';
    renderPending();

    const q = search.value.trim();
    const params = new URLSearchParams({ q, pagina: newPage });
    try {
      const data = await apiRequest(`/api/v1/companies/${companyId}/inventory/article-catalog?${params}`, { cache: 'no-store', signal: request.signal });
      if (!activeRequest()) return;

      page = data.pagina;
      previous.disabled = page <= 1;
      next.disabled = !data.hayMas;
      pageLabel.textContent = `Página ${page}`;
      if (data.items.length) {
        renderItems(data.items);
        setStatus(data.items.length === 1 ? '1 artículo en esta página.' : `${data.items.length} artículos en esta página.`);
      } else {
        renderEmpty(q ? 'No se encontraron artículos para esta búsqueda.' : 'No hay artículos en esta página.');
        setStatus(q ? 'Sin resultados.' : 'Sin artículos para mostrar.');
      }
    } catch (error) {
      if (!activeRequest()) return;
      failedPage = newPage;
      submit.textContent = 'Reintentar';
      renderEmpty('Consulta no disponible.');
      setStatus(error.message || 'No fue posible consultar la base de inventario.', true);
    } finally {
      if (activeRequest()) panel.setAttribute('aria-busy', 'false');
    }
  }

  function close() {
    if (root.hidden) return;
    cancelQuery();
    root.hidden = true;
    nav.classList.remove('active');
    form.reset();
    rows.replaceChildren();
    failedPage = null;
  }

  nav.addEventListener('click', () => {
    if (!canUseInventoryArticleCatalog()) return;
    hideWorkspaces();
    root.hidden = false;
    document.querySelectorAll('.erp-nav .nav-subitem.active').forEach(button => button.classList.remove('active'));
    nav.classList.add('active');
    document.querySelector('.breadcrumb span').textContent = 'Inventario';
    elements.breadcrumbCurrent.textContent = 'Artículos de inventario';
    window.scrollTo({ top: 0 });
    void load();
  });

  document.querySelector('.erp-nav')?.addEventListener('click', event => {
    const destination = event.target.closest('.nav-subitem');
    if (destination && destination !== nav) close();
  }, { capture: true });

  search.addEventListener('input', () => {
    cancelQuery();
    failedPage = null;
    submit.textContent = 'Consultar';
    renderPending();
    searchTimer = setTimeout(() => void load(), 250);
  });
  form.addEventListener('submit', event => {
    event.preventDefault();
    void load(failedPage ?? 1);
  });
  previous.addEventListener('click', () => void load(page - 1));
  next.addEventListener('click', () => void load(page + 1));
  window.closeInventoryArticleCatalog = close;
})();
