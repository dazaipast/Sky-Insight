async function openExcelExport({ request, node, button, enhanceDate, enhanceSelect, fixedIds, versions }) {
  const modal = node('dialog', undefined, 'report-export-dialog export-workspace');
  modal.setAttribute('aria-labelledby', 'excel-heading');
  modal.innerHTML = `
    <header class="export-header">
      <svg class="excel-icon" width="40" height="40" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round" aria-hidden="true">
        <path d="M5 2h10l4 4v16H5zM14 2v5h5M8 10l7 9m0-9-7 9"/>
      </svg>
      <div><h2 id="excel-heading">Экспорт в Excel</h2><p></p></div>
      <button class="export-close" aria-label="Закрыть">×</button>
    </header>
    <div class="export-layout">
      <aside class="export-options">
        <form class="export-filters">
          <div class="export-filter-title"><h3>Фильтры <span></span></h3><button type="reset">Сбросить</button></div>
          <div class="export-quick"><button type="button">Сегодня</button><button type="button">7 дней</button><button type="button">30 дней</button></div>
          <div class="export-period"><label>С<input name="from" type="date"></label><label>По<input name="to" type="date"></label></div>
          <div class="export-person"></div>
          <label>Статус клиента<select name="outcome"><option value="">Все статусы</option></select></label>
          <div class="export-tags"></div>
        </form>
        <details class="export-sections"><summary>Состав отчёта</summary></details>
      </aside>
      <section class="export-records">
        <div class="export-toolbar">
          <label class="export-search">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><circle cx="10" cy="10" r="7"/><path d="m15 15 6 6"/></svg>
            <input type="search" aria-label="Поиск по оператору или записи" placeholder="Поиск по оператору или записи">
          </label>
          <button class="export-selected page-action" aria-pressed="false">Только выбранные</button>
        </div>
        <div class="export-table-scroll">
          <table class="export-table">
            <thead><tr><th><input type="checkbox" aria-label="Выбрать все найденные записи" title="Выбрать все найденные записи"></th>
            <th>Оператор</th><th>Запись</th><th>Статус клиента</th><th>Теги оператора</th><th>Дата</th></tr></thead>
            <tbody></tbody>
          </table>
          <p class="export-empty" role="status"></p>
        </div>
        <div class="export-pages"><span></span><button aria-label="Предыдущая страница">‹</button><output></output><button aria-label="Следующая страница">›</button></div>
      </section>
    </div>
    <footer class="export-footer">
      <div><strong class="export-count"></strong><p role="status" class="export-status"></p></div>
      <button class="export-cancel page-action">Отмена</button>
      <button class="export-save solid"><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5"/></svg>Экспортировать</button>
    </footer>`;
  const get = selector => modal.querySelector(selector);
  const form = get('form');
  const { from, to, outcome } = form.elements;
  const search = get('.export-search input');
  const selectedOnly = get('.export-selected');
  const all = get('thead input');
  const save = get('.export-save');
  const cancel = get('.export-cancel');
  const status = get('.export-status');
  const [prev, next] = modal.querySelectorAll('.export-pages button');
  const session = crypto.randomUUID();
  const selected = new Set(fixedIds || []);
  const people = new Set();
  const tags = new Set();
  const multiControls = [];
  let page = 1, total = 0, matched = 0, pages = 1;
  let generation = 0, timer, anchor = null;
  let loading = true, busy = false, onlySelected = false, started = false;
  get('.export-header p').textContent = fixedIds ? 'Выбранная версия из истории' : 'Последние завершённые проверки без пробных звонков';
  form.hidden = !!fixedIds;
  get('.export-toolbar').hidden = !!fixedIds;
  for (const [key, title] of Object.entries({
    calls: 'Обзор и звонки', checks: 'Проверки регламента', status: 'Статусы клиентов',
    tags: 'Теги операторов', evidence: 'Доказательства', references: 'Справочные значения', transcript: 'Расшифровки'
  })) {
    const label = node('label');
    const check = node('input');
    check.type = 'checkbox';
    check.value = key;
    check.checked = key !== 'transcript';
    check.disabled = key === 'calls';
    label.append(check, title);
    get('.export-sections').append(label);
  }

  function multi(container, title, placeholder, values, choices) {
    const trigger = button('', () => {}, 'filter-select-trigger');
    const caption = node('span');
    trigger.innerHTML = '<svg class="select-icon chevron" viewBox="0 0 24 24" aria-hidden="true"><path d="m6 9 6 6 6-6"/></svg>';
    trigger.prepend(caption);
    const box = node('div', undefined, 'filter-select');
    const menu = node('div', undefined, 'export-menu');
    const find = node('input');
    find.type = 'search';
    find.placeholder = 'Найти…';
    find.setAttribute('aria-label', title);
    menu.popover = 'auto';
    trigger.popoverTargetElement = menu;
    menu.append(find);
    box.append(trigger, menu);
    container.append(node('span', title), box);
    trigger.setAttribute('aria-expanded', 'false');
    const refresh = () => {
      caption.textContent = values.size ? 'Выбрано — ' + values.size : placeholder;
      trigger.setAttribute('aria-label', title + ', ' + caption.textContent);
      for (const input of menu.querySelectorAll('[type=checkbox]')) input.checked = values.has(input.value);
    };
    for (const [value, text] of choices) {
      const label = node('label');
      const input = node('input');
      input.type = 'checkbox';
      input.value = value;
      input.onchange = () => {
        if (input.checked) values.add(value);
        else values.delete(value);
        refresh();
      };
      label.append(input, text);
      menu.append(label);
    }
    const empty = node('p', 'Совпадений нет', 'note');
    menu.append(empty);
    find.oninput = event => {
      event?.stopPropagation();
      for (const label of menu.querySelectorAll('label'))
        label.hidden = !label.textContent.toLowerCase().includes(find.value.trim().toLowerCase());
      empty.hidden = !!menu.querySelector('label:not([hidden])');
    };
    find.onchange = e => e.stopPropagation();
    menu.ontoggle = () => {
      const open = menu.matches(':popover-open');
      trigger.setAttribute('aria-expanded', String(open));
      if (!open) return;
      find.value = '';
      find.oninput();
      const rect = trigger.getBoundingClientRect();
      menu.style.width = rect.width + 'px';
      menu.style.left = rect.left + 'px';
      const up = innerHeight - rect.bottom < 270 && rect.top > innerHeight - rect.bottom;
      menu.style.maxHeight = Math.min(290, (up ? rect.top : innerHeight - rect.bottom) - 16) + 'px';
      menu.style.top = (up ? rect.top - menu.offsetHeight - 6 : rect.bottom + 6) + 'px';
      menu.style.transformOrigin = up ? 'bottom' : 'top';
      find.focus();
    };
    multiControls.push(refresh);
    refresh();
  }

  function update() {
    all.checked = total > 0 && matched === total;
    all.indeterminate = matched > 0 && matched < total;
    all.disabled = busy || loading || !total;
    save.disabled = busy || loading || !selected.size || !started || !!status.textContent && !total;
    selectedOnly.disabled = loading || !selected.size && !onlySelected;
    selectedOnly.setAttribute('aria-pressed', String(onlySelected));
    selectedOnly.textContent = onlySelected ? 'Все записи' : 'Только выбранные';
    get('.export-count').textContent = 'Выбрано ' + selected.size + (selected.size > matched && !loading ? ' · Скрыто фильтрами ' + (selected.size - matched) : '');
    get('.export-pages span').textContent = 'Найдено ' + total;
    get('.export-pages output').textContent = page + ' из ' + pages;
    prev.disabled = loading || page <= 1;
    next.disabled = loading || page >= pages;
    get('.export-layout').inert = busy || !started && loading;
    get('.export-table-scroll').inert = loading;
    get('.export-close').disabled = busy;
    cancel.textContent = busy ? 'Отменить экспорт' : 'Отмена';
    modal.dataset.busy = String(busy);
    const count = [from.value || to.value, people.size, tags.size, outcome.value].filter(Boolean).length;
    get('.export-filter-title span').textContent = count || '';
  }

  function render(rows) {
    const body = get('tbody');
    body.replaceChildren();
    anchor = null;
    get('.export-empty').textContent = rows.length ? '' : onlySelected ? 'Нет выбранных записей' : 'Нет завершённых проверок по этим условиям';
    rows.forEach((row, index) => {
      const tr = body.insertRow();
      const check = node('input');
      check.type = 'checkbox';
      check.value = row.id;
      check.checked = selected.has(row.id);
      check.setAttribute('aria-label', 'Выбрать ' + row.person + ' · ' + row.title);
      tr.dataset.selected = String(check.checked);
      tr.insertCell().append(check);
      function cell(text) {
        const td = tr.insertCell();
        td.title = text;
        td.append(node('span', text || '—'));
        return td;
      }
      cell(row.person);
      const record = cell(row.title);
      const duration = Math.floor(row.duration || 0);
      record.append(node('small', (duration ? Math.floor(duration / 60) + ':' + String(duration % 60).padStart(2, '0') + ' · ' : '') +
        (row.previous ? 'Прошлая проверка' : 'Готово'), 'export-state'));
      const outcomeCell = cell(row.outcome);
      outcomeCell.className = 'export-outcome';
      const tagCell = tr.insertCell();
      if (!row.tags.length) tagCell.textContent = '—';
      else {
        tagCell.append(node('span', row.tags[0].label, 'operator-tag'));
        tagCell.title = row.tags.map(t => t.label).join('\n');
        if (row.tags.length > 1) {
          const more = button('+' + (row.tags.length - 1), () => {
            extra.hidden = !extra.hidden;
            more.textContent = extra.hidden ? '+' + (row.tags.length - 1) : 'Свернуть';
            more.setAttribute('aria-expanded', String(!extra.hidden));
          }, 'export-more');
          const extra = node('div');
          extra.hidden = true;
          for (const tag of row.tags.slice(1)) extra.append(node('span', tag.label, 'operator-tag'));
          tagCell.append(more, extra);
        }
      }
      cell(row.date.split('-').reverse().join('.'));
      tr.onclick = event => {
        if (event.target.closest('button')) return;
        const value = event.target === check ? check.checked : !selected.has(row.id);
        const start = event.shiftKey && anchor !== null ? anchor : index;
        for (let i = Math.min(start,index); i <= Math.max(start,index); i++) {
          const input = body.rows[i].querySelector('input');
          if (selected.has(input.value) !== value) matched += value ? 1 : -1;
          if (value) selected.add(input.value);
          else selected.delete(input.value);
          input.checked = value;
          body.rows[i].dataset.selected = String(value);
        }
        anchor = index;
        if (onlySelected) load();
        else update();
      };
    });
    get('.export-table-scroll').scrollTop = 0;
  }

  async function load(selectAll = false) {
    clearTimeout(timer);
    const current = ++generation;
    loading = true;
    update();
    status.textContent = 'Загрузка…';
    try {
      if (!onlySelected && (!form.checkValidity() || from.value && to.value && from.value > to.value))
        throw Error('Проверьте даты начала и окончания периода.');
      const result = await request('jobs.exportPage', {
        start: !started, session, versions, page, from: from.value, to: to.value, outcome: outcome.value,
        search: search.value, people: [...people], tags: [...tags], onlySelected, selected: [...selected], all: selectAll
      });
      if (current !== generation) return;
      if (!started) {
        started = true;
        multi(get('.export-person'), 'Операторы', 'Все операторы', people, result.choices.people.map(p => [p,p]));
        multi(get('.export-tags'), 'Теги оператора', 'Все теги', tags, result.choices.tags.map(t => [t.code,t.label]));
        result.choices.outcomes.forEach(text => outcome.add(new Option(text,text)));
        enhanceSelect(outcome);
        if (fixedIds && !result.total) selected.clear();
      }
      ({ page, pages, total, matched } = result);
      if (selectAll) {
        const add = matched !== total;
        for (const id of result.ids) {
          if (add) selected.add(id);
          else selected.delete(id);
        }
        matched = add ? total : 0;
        if (onlySelected && !add) return load();
      }
      render(result.items);
      if (!selectAll && !matchMedia('(prefers-reduced-motion: reduce)').matches)
        get('tbody').animate([{opacity: .6}, {opacity: 1}], {duration: 140});
      status.textContent = '';
    } catch (e) {
      if (current !== generation) return;
      total = matched = 0;
      render([]);
      save.disabled = true;
      status.textContent = e.message;
    } finally {
      if (current === generation) {
        loading = false;
        update();
      }
    }
  }

  function filter() {
    onlySelected = false;
    page = 1;
    generation++;
    loading = true;
    update();
    clearTimeout(timer);
    timer = setTimeout(load, 160);
  }
  get('.export-options').onscroll = () => {
    for (const menu of modal.querySelectorAll('.export-menu:popover-open')) menu.hidePopover();
  };
  form.onsubmit = e => e.preventDefault();
  form.onchange = event => {
    if (event.target === from || event.target === to)
      get('.export-quick').querySelectorAll('button').forEach(b => b.setAttribute('aria-pressed','false'));
    filter();
  };
  form.onreset = () => {
    for (const input of form.querySelectorAll('.date-manual-input')) input.setCustomValidity('');
    people.clear();
    tags.clear();
    search.value = '';
    get('.export-quick').querySelectorAll('button').forEach(b => b.setAttribute('aria-pressed','false'));
    setTimeout(() => { multiControls.forEach(refresh => refresh()); filter(); }, 0);
  };
  get('.export-quick').querySelectorAll('button').forEach((btn, index) => {
    btn.onclick = () => {
      for (const input of form.querySelectorAll('.date-manual-input')) input.setCustomValidity('');
      const start = new Date();
      to.value = start.toLocaleDateString('sv-SE');
      start.setDate(start.getDate() - [0,6,29][index]);
      from.value = start.toLocaleDateString('sv-SE');
      for (const item of btn.parentElement.children) item.setAttribute('aria-pressed', String(item === btn));
      filter();
    };
  });
  search.oninput = filter;
  selectedOnly.onclick = () => { onlySelected = !onlySelected; page = 1; load(); };
  all.onchange = () => load(true);
  prev.onclick = () => { page--; load(); };
  next.onclick = () => { page++; load(); };
  function close() {
    if (busy || modal.dataset.closing) return;
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) return modal.close();
    modal.dataset.closing = 'true';
    modal.inert = true;
    modal.animate([{opacity: 1}, {opacity: 0, scale: .99}], {duration: 140, easing: 'ease-in', fill: 'forwards'})
      .finished.then(() => modal.close());
  }
  get('.export-close').onclick = close;
  cancel.onclick = async () => {
    if (!busy) return close();
    status.textContent = 'Останавливаем экспорт…';
    try { await request('jobs.exportCancel'); } catch (e) { status.textContent = e.message; }
  };
  save.onclick = async () => {
    if (busy || loading || !selected.size) return;
    busy = true;
    update();
    status.textContent = 'Формируем файл…';
    try {
      const sections = [...modal.querySelectorAll('.export-sections input:checked')].map(i => i.value);
      const result = await request('jobs.xlsx', { session, versions, jobIds: [...selected], sections });
      if (result.cancelled) { status.textContent = 'Сохранение отменено. Выбор сохранён.'; return; }
      modal.classList.add('export-success');
      get('.export-layout').hidden = true;
      get('h2').textContent = 'Отчёт сохранён';
      get('.export-header p').textContent = result.name + ' · Записей ' + result.count;
      const footer = get('.export-footer');
      footer.replaceChildren(status);
      status.textContent = result.message;
      for (const [label, action] of [['Показать в папке','jobs.showWorkbook'],['Открыть файл','jobs.openWorkbook']])
        footer.append(button(label, async () => {
          try { await request(action); } catch (e) { status.textContent = e.message; }
        }, action === 'jobs.openWorkbook' ? 'solid' : 'page-action'));
      get('.export-close').disabled = false;
      get('.export-close').focus();
    } catch (e) { status.textContent = e.message; }
    finally { busy = false; modal.dataset.busy = 'false'; if (save.isConnected) update(); }
  };
  modal.oncancel = event => { event.preventDefault(); close(); };
  modal.onclose = () => {
    generation++;
    clearTimeout(timer);
    request('jobs.exportClose', { session }).catch(() => {});
    modal.remove();
  };
  document.body.append(modal);
  modal.showModal();
  enhanceDate(from, to);
  enhanceDate(to);
  const calendar = from.closest('label').querySelector('.date-calendar');
  const rangeButton = from.closest('label').querySelector('.custom-date-trigger');
  rangeButton.setAttribute('aria-label', 'Выбрать период');
  calendar.setAttribute('aria-label', 'Период звонков');
  calendar.querySelector('.calendar-footer button').addEventListener('click', () => { to.value = ''; });
  calendar.querySelector('.calendar-footer button:last-child').addEventListener('click', () => { to.value = from.value; });
  await load();
}
