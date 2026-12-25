function createBookLibrary({ request, node, button, notify, enhanceDate, host }) {
  const fields = {
    key: ['Название', 'Наименование', 'Услуга', 'Товар', 'Наименование товара', 'Наименование услуги', 'Name', 'Ключ'],
    value: ['Значение', 'Цена', 'Стоимость', 'Розничная цена', 'Тариф', 'Price', 'Value'],
    unit: ['Единица', 'Единица измерения', 'Ед. изм.', 'Валюта', 'Unit'],
    category: ['Категория', 'Группа', 'Группа товаров', 'Раздел', 'Category'],
    code: ['Артикул', 'Код', 'Идентификатор', 'SKU', 'ID'],
    note: ['Комментарий', 'Условия', 'Примечание', 'Описание', 'Note']
  };
  const names = Object.keys(fields);
  const today = () => new Date().toLocaleDateString('sv-SE');
  const dateLabel = value => value.split('-').reverse().join('.');
  const normalize = text => text.trim().toLowerCase().replace(/[\s.]+/g, ' ');
  const identity = row => JSON.stringify(row.code ? [row.code] : [row.category, row.key]).toLowerCase();
  const version = book => request('books.version', { bookId: book.id, version: book.version });
  let selected = '';
  let versions = [];
  let books = [];

  function dialog(title) {
    const modal = node('dialog', undefined, 'book-dialog');
    const header = node('header', undefined, 'center-switch-header');
    const error = node('p', '', 'book-error');
    error.role = 'alert';
    const close = button('×', () => modal.close(), 'book-close');
    close.setAttribute('aria-label', 'Закрыть');
    modal.setAttribute('aria-label', title);
    header.append(node('h2', title), close);
    modal.append(header, error);
    modal.onclose = () => modal.remove();
    document.body.append(modal);
    modal.showModal();
    return modal;
  }

  function action(label, run, cls) {
    return button(label, async event => {
      const control = event.currentTarget;
      const error = control.closest('dialog')?.querySelector('.book-error');
      if (error) error.textContent = '';
      control.disabled = true;
      try { await run(); }
      catch (e) {
        if (error?.isConnected) {
          error.textContent = e.message;
          error.scrollIntoView({ block: 'nearest' });
        }
        else notify(e.message, true);
      } finally { control.disabled = false; }
    }, cls);
  }

  function field(parent, caption, input) {
    const label = node('label', caption);
    label.append(input);
    parent.append(label);
    return input;
  }

  function table(parent, columns, rows) {
    const search = node('input');
    search.type = 'search';
    search.placeholder = 'Поиск по всем столбцам';
    search.setAttribute('aria-label', search.placeholder);
    const frame = node('div', undefined, 'book-scroll');
    const grid = node('table');
    const header = grid.createTHead().insertRow();
    columns.forEach(title => header.append(node('th', title)));
    const body = grid.createTBody();
    frame.append(grid);
    const pager = node('div', undefined, 'book-actions');
    let offset = 0;
    function draw() {
      const query = search.value.trim().toLowerCase();
      const matches = query ? rows.filter(row => row.join(' ').toLowerCase().includes(query)) : rows;
      body.replaceChildren();
      for (const values of matches.slice(offset, offset + 100)) {
        const tr = body.insertRow();
        values.forEach((value, i) => {
          const cell = tr.insertCell();
          if (columns[i] === 'Изменение') {
            const badge = node('span', value, 'book-change');
            badge.dataset.change = value;
            cell.append(badge);
          } else cell.textContent = value || '—';
        });
      }
      frame.scrollTop = 0;
      const back = button('Назад', () => { offset -= 100; draw(); });
      const next = button('Далее', () => { offset += 100; draw(); });
      back.disabled = offset === 0;
      next.disabled = offset + 100 >= matches.length;
      pager.replaceChildren(node('span', matches.length
        ? (offset + 1) + '–' + Math.min(offset + 100, matches.length) + ' из ' + matches.length
        : 'Совпадений нет'));
      if (matches.length > 100) pager.append(back, next);
    }
    search.oninput = () => { offset = 0; draw(); };
    const searchBox = node('div', undefined, 'book-search');
    searchBox.append(search);
    parent.append(searchBox, frame, pager);
    draw();
  }

  async function open(book) {
    const data = await version(book);
    const modal = dialog(data.name + ' · v' + data.version);
    modal.classList.add('book-viewer');
    modal.append(node('p', data.file + ' · с ' + dateLabel(data.date), 'note'));
    table(modal, ['Строка', ...names.map(k => fields[k][0])],
      data.rows.map(row => [row.line, ...names.map(k => row[k])]));
  }

  function preview(modal, previous, draft, done) {
    const old = new Map((previous?.rows || []).map(row => [identity(row), row]));
    const seen = new Map();
    const changes = [];
    const describe = row => names.map(k => row[k]).filter(Boolean).join(' · ');
    let added = 0, changed = 0;
    for (const row of draft.rows) {
      if (!row.key || !row.value) throw Error('Строка ' + row.line + ' — нужны название и значение.');
      const id = identity(row);
      if (seen.has(id)) throw Error('Дубликат в строках ' + seen.get(id) + ' и ' + row.line + '. Укажите уникальные артикулы.');
      seen.set(id, row.line);
      const before = old.get(id);
      if (!before) {
        added++;
        changes.push([row.line, 'Добавлено', '—', describe(row)]);
      } else if (names.some(k => row[k] !== before[k])) {
        changed++;
        changes.push([row.line, 'Изменено', describe(before), describe(row)]);
      }
      old.delete(id);
    }
    for (const row of old.values()) changes.push([row.line, 'Исключено', describe(row), '—']);
    const panel = node('section', undefined, 'book-preview');
    const counts = node('div', undefined, 'book-counts');
    for (const [label, count] of [['Всего', draft.rows.length], ['Добавлено', added], ['Изменено', changed], ['Исключено', old.size]]) {
      const entry = node('span', label);
      entry.append(node('strong', String(count)));
      counts.append(entry);
    }
    panel.append(node('h3', draft.name + ' · v' + (draft.version + 1) + ' · с ' + dateLabel(draft.date)), counts);
    if (changes.length) table(panel, ['Строка', 'Изменение', 'Было', 'Стало'], changes);
    else panel.append(node('p', 'Содержимое совпадает с последней версией.'));
    const controls = node('div', undefined, 'book-actions');
    const editor = modal.querySelector('.book-editor');
    editor.hidden = true;
    controls.append(button('Назад', () => { panel.remove(); editor.hidden = false; modal.querySelector('.book-error').textContent = ''; }),
      action('Опубликовать', async () => {
        const preventClose = event => event.preventDefault();
        modal.addEventListener('cancel', preventClose);
        const back = controls.firstElementChild;
        const close = modal.querySelector('header button');
        back.disabled = close.disabled = true;
        let result;
        try { result = await request('books.publish', { book: draft }); }
        finally {
          modal.removeEventListener('cancel', preventClose);
          back.disabled = close.disabled = false;
        }
        selected = result.id;
        modal.close();
        done?.();
        notify('Опубликована версия ' + result.version);
        await refresh();
      }, 'solid'));
    panel.append(controls);
    modal.append(panel);
    modal.scrollTop = 0;
  }

  async function edit(book, restore, done) {
    const previous = book ? await version(book) : null;
    const modal = dialog(restore ? 'Восстановить v' + restore.version : book ? 'Обновить справочник' : 'Добавить справочник');
    const editor = node('section', undefined, 'book-editor');
    modal.append(editor);
    const top = node('div', undefined, 'book-fields');
    editor.append(top);
    const title = field(top, 'Название справочника', node('input'));
    title.maxLength = 240;
    title.placeholder = 'По умолчанию — имя файла';
    title.value = book?.name || '';
    const date = field(top, 'Действует с', node('input'));
    date.type = 'date';
    date.min = book?.date || '';
    date.value = date.min > today() ? date.min : today();
    enhanceDate(date);
    const mapping = node('div', undefined, 'book-fields book-mapping');
    const file = node('input');
    file.type = 'file';
    file.accept = '.xlsx,.csv';
    const selectors = {};
    let data;
    if (restore) editor.append(node('p', 'Будет создана новая версия из файла ' + restore.file));
    else {
      file.hidden = true;
      const drop = button('', () => file.click(), 'book-drop');
      const caption = node('strong', 'Перетащите файл или выберите на компьютере');
      const hint = node('span', 'XLSX, первый лист · CSV в UTF-8 · До 16 МБ');
      const icon = document.querySelector('.regulation-dropzone svg').cloneNode(true);
      drop.append(icon, caption, hint);
      editor.append(file, drop, mapping);
      drop.ondragover = event => {
        event.preventDefault();
        drop.classList.add('drag-over');
      };
      drop.ondragleave = event => {
        if (!drop.contains(event.relatedTarget)) drop.classList.remove('drag-over');
      };
      drop.ondrop = event => {
        event.preventDefault();
        drop.classList.remove('drag-over');
        load(event.dataTransfer.files);
      };
      file.onchange = () => load([...file.files]);
      async function load(files) {
        if (drop.disabled || !files.length) return;
        const error = modal.querySelector('.book-error');
        error.textContent = '';
        data = null;
        mapping.replaceChildren();
        const upload = files[0];
        file.value = '';
        drop.disabled = true;
        caption.textContent = 'Чтение файла…';
        hint.textContent = upload.name;
        try {
          if (files.length !== 1) throw Error('Выберите один файл.');
          data = await request('books.read', {}, [upload]);
          caption.textContent = data.file;
          hint.textContent = 'Строк данных — ' + data.rows.length + ' · Выбрать другой файл';
          mapping.append(node('h3', 'Сопоставление столбцов'));
          if (!title.value || title.value === title.dataset.suggested) {
            title.dataset.suggested = data.file.replace(/\.[^.]+$/, '');
            title.value = title.dataset.suggested;
          }
          names.forEach((key, index) => {
            const select = field(mapping, fields[key][0] + (index < 2 ? ' *' : ''), node('select'));
            select.add(new Option('Пропустить', ''));
            data.headers.forEach((header, i) => select.add(new Option((i + 1) + ' · ' + header, String(i))));
            const saved = previous?.mapping[index];
            let match = saved ? data.headers.indexOf(saved) : -1;
            if (match < 0) match = data.headers.findIndex(h => fields[key].some(alias => normalize(alias) === normalize(h)));
            if (match >= 0) select.value = String(match);
            selectors[key] = select;
          });
        } catch (e) {
          error.textContent = e.message;
          caption.textContent = 'Выбрать другой файл';
        } finally { drop.disabled = false; }
      }
    }
    editor.append(action('Предпросмотр', () => {
      if (!title.value.trim() || !date.value || !date.validity.valid || !top.querySelector('.date-manual-input').reportValidity()) throw Error('Укажите название и допустимую дату.');
      const draft = { id: book?.id || '', version: book?.version || 0, name: title.value.trim(), date: date.value };
      if (restore) Object.assign(draft, { file: restore.file, rows: restore.rows, mapping: restore.mapping });
      else {
        if (!data || !selectors.key.value || !selectors.value.value) throw Error('Выберите файл и столбцы названия и значения.');
        const indices = names.map(k => selectors[k].value);
        const used = indices.filter(Boolean);
        if (new Set(used).size !== used.length) throw Error('Каждому полю нужен отдельный столбец.');
        draft.file = data.file;
        draft.mapping = indices.map(i => data.headers[i] || '');
        draft.rows = data.rows.map(({ line, cells }) => {
          const row = { line };
          names.forEach((key, i) => row[key] = cells[indices[i]] || '');
          return row;
        });
      }
      preview(modal, previous, draft, done);
    }, 'solid'));
  }

  function history(book) {
    const modal = dialog('История версий · ' + book.name);
    modal.classList.add('book-history');
    for (const v of versions.filter(v => v.id === book.id)) {
      const row = node('div', undefined, 'book-actions');
      row.append(action('Открыть v' + v.version, () => open(v)),
        node('span', 'с ' + dateLabel(v.date) + ' · ' + v.file + ' · Записей — ' + v.count));
      if (v.version !== book.version) row.append(action('Восстановить', async () =>
        edit(book, await version(v), () => modal.close())));
      modal.append(row);
    }
  }

  function render() {
    const bar = node('div', undefined, 'center-tabs-bar regulation-tabs-bar');
    const header = node('div', undefined, 'center-switch-header');
    header.append(node('h3', 'Выберите справочник'), action('Добавить', () => edit()));
    bar.append(header);
    host.replaceChildren(bar);
    if (!books.length) return;
    const book = books.find(b => b.id === selected) || books[0];
    const tabs = node('div', undefined, 'center-tabs');
    for (const b of books) {
      const duplicate = books.some(other => other.id !== b.id && other.name === b.name);
      const label = duplicate ? b.name + ' · ' + b.file : b.name;
      const tab = button(label + ' · v' + b.version, () => { selected = b.id; render(); }, 'page-action center-tab');
      tab.setAttribute('aria-pressed', String(b.id === book.id));
      tabs.append(tab);
    }
    bar.append(tabs);
    const actions = node('div', undefined, 'book-actions');
    actions.append(action('Открыть', () => open(book)), action('Обновить', () => edit(book)),
      button('История версий', () => history(book)));
    host.append(node('h3', book.name), node('p', book.file + ' · Записей — ' + book.count + ' · v' + book.version + ' · с ' + dateLabel(book.date), 'note'), actions);
  }

  async function refresh() {
    const data = await request('books.list');
    versions = data.versions || [];
    books = versions.filter((v, i) => versions.findIndex(other => other.id === v.id) === i);
    render();
    return data.links || [];
  }

  async function link(rule) {
    const links = await refresh();
    const modal = dialog('Справочники · ' + rule.name);
    modal.classList.add('book-links');
    if (!books.length) {
      modal.append(node('p', 'Сначала добавьте справочник в разделе «Данные».'));
      return;
    }
    const checks = books.map(b => {
      const input = node('input');
      input.type = 'checkbox';
      input.value = b.id;
      input.checked = links.some(l => l.regulation === rule.id && l.book === b.id);
      const label = node('label', undefined, 'book-link');
      label.append(input, node('span', b.name + ' · v' + b.version + ' · ' + b.file));
      modal.append(label);
      return input;
    });
    modal.append(action('Сохранить', async () => {
      await request('books.link', { regulationId: rule.id, ids: checks.filter(c => c.checked).map(c => c.value) });
      modal.close();
      notify('Связи регламента сохранены');
    }, 'solid'));
  }

  function source(parent, result, check) {
    const fact = result.references?.find(f => f.id === check.referenceId);
    if (!fact) {
      if (check.referenceQuote) parent.append(node('p', 'Источник: ' + check.referenceQuote, 'regulation-quote'));
      return;
    }
    const details = node('details', undefined, 'book-source');
    details.append(node('summary', 'Открыть источник · ' + (fact.source || fact.key)),
      node('p', fact.key + ' — ' + fact.value + ' ' + fact.unit),
      node('small', 'Версия ' + fact.version + ' · с ' + dateLabel(fact.effectiveFrom)));
    parent.append(details);
  }
  return { refresh, link, source };
}
