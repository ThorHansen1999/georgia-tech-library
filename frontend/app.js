// Georgia Tech Library - demo frontend.
// Plain JavaScript, no framework or build step. All calls go to /api/... on the same address,
// and the nginx gateway (deploy/web.conf) forwards them to the right service.
'use strict';

// ---------------------------------------------------------------------------
// Small helpers
// ---------------------------------------------------------------------------

const $ = (selector) => document.querySelector(selector);

/** Creates an element. Text is always set with textContent, so user data can never inject HTML. */
function el(tag, attrs = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) {
    if (value === undefined || value === null || value === false) continue;
    if (key === 'class') node.className = value;
    else if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
    else node.setAttribute(key, value === true ? '' : value);
  }
  for (const child of children.flat()) {
    if (child === null || child === undefined || child === false) continue;
    node.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
  return node;
}

function toast(message, type = 'info') {
  const node = el('div', { class: `toast ${type === 'error' ? 'error' : ''}` }, message);
  $('#toasts').append(node);
  setTimeout(() => node.remove(), 4500);
}

const ms = (value) => `${Math.round(value)} ms`;
const kr = (value) => new Intl.NumberFormat('da-DK', { style: 'currency', currency: 'DKK' }).format(value);
const shortId = (value) => (value || '').slice(0, 6);
const sleep = (millis) => new Promise((resolve) => setTimeout(resolve, millis));

// ---------------------------------------------------------------------------
// API client
// ---------------------------------------------------------------------------

const session = {
  token: sessionStorage.getItem('token'),

  get user() {
    if (!this.token) return null;
    try {
      const payload = JSON.parse(atob(this.token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')));
      if (payload.exp * 1000 < Date.now()) return null;
      const roles = Array.isArray(payload.role) ? payload.role : [payload.role].filter(Boolean);
      return { name: payload.sub, roles, isLibrarian: roles.includes('Librarian') };
    } catch {
      return null;
    }
  },

  set(token) {
    this.token = token;
    if (token) sessionStorage.setItem('token', token);
    else sessionStorage.removeItem('token');
    renderUser();
  },
};

/** Calls the API and returns { ok, status, data, ms, instance } - never throws for HTTP errors. */
async function api(method, url, body) {
  const headers = {};
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (session.token) headers.Authorization = `Bearer ${session.token}`;

  const started = performance.now();
  let response;
  try {
    response = await fetch(url, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  } catch (error) {
    return { ok: false, status: 0, data: null, ms: performance.now() - started, error };
  }
  const elapsed = performance.now() - started;

  const text = await response.text();
  let data = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = text; }
  }

  if (response.status === 401 && session.token && !url.startsWith('/api/auth')) {
    session.set(null);
    toast('Din session er udløbet. Log ind igen.', 'error');
  }

  return { ok: response.ok, status: response.status, data, ms: elapsed, instance: response.headers.get('X-Instance') };
}

// ---------------------------------------------------------------------------
// Navigation (#search, #sell, #mine)
// ---------------------------------------------------------------------------

const views = ['search', 'sell', 'mine'];

function showView() {
  const current = views.includes(location.hash.slice(1)) ? location.hash.slice(1) : 'search';
  for (const view of views) $(`#view-${view}`).hidden = view !== current;
  document.querySelectorAll('.tabs a').forEach((a) => a.classList.toggle('active', a.dataset.view === current));
  if (current === 'mine') loadMine();
  if (current === 'search') $('#search-input').focus();
}

// ---------------------------------------------------------------------------
// Login
// ---------------------------------------------------------------------------

function renderUser() {
  const user = session.user;
  const area = $('#user-area');
  area.replaceChildren();

  if (user) {
    area.append(
      el('div', { class: 'who' }, el('strong', {}, user.name), el('small', {}, user.roles.join(', '))),
      el('button', { class: 'btn small on-dark', onclick: () => { session.set(null); toast('Du er logget ud.'); } }, 'Log ud'),
    );
  } else {
    area.append(el('button', { class: 'btn small on-dark', onclick: openLogin }, 'Log ind'));
  }

  document.querySelectorAll('[data-when="logged-in"]').forEach((n) => { n.hidden = !user; });
  document.querySelectorAll('[data-when="logged-out"]').forEach((n) => { n.hidden = !!user; });
  $('#mine-intro').textContent = user?.isLibrarian
    ? 'Bibliotekets bøger til salg. Som bibliotekar kan du justere lageret, fx når der kommer en ny leverance.'
    : 'Dine bøger til salg. Trækker du et opslag tilbage, forsvinder bøgerne fra søgningen et øjeblik efter.';

  if (!$('#view-mine').hidden) loadMine();
  if (!$('#sell-rows').children.length) addRow();
}

function openLogin() {
  $('#login-error').hidden = true;
  $('#login-form').reset();
  $('#login-dialog').showModal();
}

async function login(username, password) {
  const result = await api('POST', '/api/auth/token', { username, password });
  if (!result.ok) {
    $('#login-error').textContent = result.status === 401 ? 'Forkert brugernavn eller kodeord.' : 'Login fejlede. Kører systemet?';
    $('#login-error').hidden = false;
    return;
  }
  session.set(result.data.accessToken);
  $('#login-dialog').close();
  toast(`Logget ind som ${username}.`);
}

// ---------------------------------------------------------------------------
// Search
// ---------------------------------------------------------------------------

const search = { page: 1, pageSize: 12, timer: null, autoTimer: null, lastQuery: '' };

async function runSearch() {
  const q = $('#search-input').value.trim();
  const results = $('#search-results');
  const meta = $('#search-meta');
  const pager = $('#search-pager');

  if (!q) {
    results.replaceChildren(el('p', { class: 'hint' }, 'Skriv et eller flere ord fra titlen. Alle ord skal passe med starten af et ord i titlen.'));
    meta.replaceChildren();
    pager.replaceChildren();
    return;
  }

  const result = await api('GET', `/api/books/search?q=${encodeURIComponent(q)}&page=${search.page}&pageSize=${search.pageSize}`);
  if (q !== $('#search-input').value.trim()) return; // user typed on - a newer search is on its way

  if (!result.ok) {
    const message = result.status === 400 ? 'Søgningen skal indeholde mindst ét bogstav eller tal.' : 'Søgningen fejlede. Kører SearchService?';
    results.replaceChildren(el('p', { class: 'hint' }, message));
    meta.replaceChildren();
    pager.replaceChildren();
    return;
  }

  const { total, results: books } = result.data;
  meta.replaceChildren(
    `${total} ${total === 1 ? 'bog' : 'bøger'} på lager`,
    el('span', { class: 'pill', title: 'Svartid målt i browseren' }, ms(result.ms)),
    el('span', { class: 'pill', title: 'Hvilken Search-instans der svarede (load balancing)' }, `instans ${shortId(result.instance)}`),
  );

  results.replaceChildren(
    ...(books.length ? books.map(bookCard) : [el('p', { class: 'hint' }, `Ingen bøger på lager matcher “${q}”.`)]),
  );

  const pages = Math.max(1, Math.ceil(total / search.pageSize));
  pager.replaceChildren();
  if (pages > 1) {
    pager.append(
      el('button', { class: 'btn small', disabled: search.page <= 1, onclick: () => { search.page--; runSearch(); } }, '← Forrige'),
      `Side ${search.page} af ${pages}`,
      el('button', { class: 'btn small', disabled: search.page >= pages, onclick: () => { search.page++; runSearch(); } }, 'Næste →'),
    );
  }
}

function stockBadge(kind, count) {
  const label = kind === 'new' ? 'Ny' : 'Brugt';
  return el('span', { class: `badge ${count > 0 ? kind : 'none'}` }, `${label}: ${count}`);
}

function bookCard(book) {
  return el('article', { class: 'book' },
    el('h3', {}, book.title),
    el('div', { class: 'author' }, book.author),
    el('div', { class: 'isbn mono' }, `ISBN ${book.isbn}`),
    el('div', { class: 'stock' }, stockBadge('new', book.newCount), stockBadge('used', book.usedCount)),
  );
}

function setAutoRefresh(on) {
  clearInterval(search.autoTimer);
  if (on) search.autoTimer = setInterval(runSearch, 2000);
}

// ---------------------------------------------------------------------------
// Sell books
// ---------------------------------------------------------------------------

const EXAMPLE_BOOKS = [
  { isbn: '978-0-262-03384-8', title: 'Introduction to Algorithms', author: 'Cormen, Leiserson, Rivest & Stein' },
  { isbn: '978-0-13-235088-4', title: 'Clean Code', author: 'Robert C. Martin' },
  { isbn: '978-1-4493-7332-0', title: 'Designing Data-Intensive Applications', author: 'Martin Kleppmann' },
  { isbn: '978-0-321-12521-7', title: 'Domain-Driven Design', author: 'Eric Evans' },
  { isbn: '978-0-13-468599-1', title: 'Effective Java', author: 'Joshua Bloch' },
  { isbn: '978-0-596-00712-6', title: 'Head First Design Patterns', author: 'Freeman & Robson' },
  { isbn: '978-1-285-74062-1', title: 'Calculus: Early Transcendentals', author: 'James Stewart' },
  { isbn: '978-0-13-359414-0', title: 'Computer Networking: A Top-Down Approach', author: 'Kurose & Ross' },
  { isbn: '978-0-13-409341-3', title: 'Campbell Biology', author: 'Urry, Cain, Wasserman et al.' },
  { isbn: '978-0-13-110362-7', title: 'The C Programming Language', author: 'Kernighan & Ritchie' },
];

const FIELDS = ['isbn', 'title', 'author', 'condition', 'price', 'quantity'];

function addRow(values = {}) {
  const librarian = session.user?.isLibrarian;
  const defaults = { isbn: '', title: '', author: '', condition: librarian ? 'New' : 'Used', price: '', quantity: 1 };
  const v = { ...defaults, ...values };
  const cell = (cls, input) => el('td', { class: cls }, input);

  const row = el('tr', {},
    cell('col-isbn', el('input', { name: 'isbn', value: v.isbn, placeholder: 'Fx 978-… eller 123', class: 'mono' })),
    cell('', el('input', { name: 'title', value: v.title, placeholder: 'Titel' })),
    cell('', el('input', { name: 'author', value: v.author, placeholder: 'Forfatter' })),
    cell('col-cond', el('select', { name: 'condition' },
      el('option', { value: 'New', selected: v.condition === 'New' }, 'Ny'),
      el('option', { value: 'Used', selected: v.condition === 'Used' }, 'Brugt'))),
    cell('col-price', el('input', { name: 'price', type: 'number', min: '0.01', step: '0.01', value: v.price, placeholder: '0,00' })),
    cell('col-qty', el('input', { name: 'quantity', type: 'number', min: '1', max: '100', value: v.quantity })),
    el('td', {}, el('button', { type: 'button', class: 'icon-btn', title: 'Fjern', onclick: () => { row.remove(); if (!$('#sell-rows').children.length) addRow(); } }, '×')),
  );
  $('#sell-rows').append(row);
}

function fillExamples() {
  const librarian = session.user?.isLibrarian;
  const picks = [...EXAMPLE_BOOKS].sort(() => Math.random() - 0.5).slice(0, 3);
  $('#sell-rows').replaceChildren();
  for (const book of picks) {
    addRow({
      ...book,
      condition: librarian ? 'New' : 'Used',
      price: librarian ? 599 : 100 + Math.round(Math.random() * 30) * 10,
      quantity: librarian ? 10 : 1 + Math.floor(Math.random() * 2),
    });
  }
}

function readRows() {
  return [...$('#sell-rows').children].map((row) => {
    const value = (name) => row.querySelector(`[name="${name}"]`).value.trim();
    return {
      isbn: value('isbn'),
      title: value('title'),
      author: value('author'),
      condition: value('condition'),
      price: value('price') === '' ? 0 : Number(value('price')),
      quantity: value('quantity') === '' ? 0 : Number(value('quantity')),
    };
  });
}

function clearErrors() {
  document.querySelectorAll('#sell-rows .invalid').forEach((n) => n.classList.remove('invalid'));
  document.querySelectorAll('#sell-rows .field-error').forEach((n) => n.remove());
  $('#sell-errors').hidden = true;
}

/** Shows the API's validation errors (ProblemDetails) next to the right field, e.g. "Books[1].Isbn". */
function showErrors(problem) {
  const general = [];
  const rows = [...$('#sell-rows').children];
  for (const [key, messages] of Object.entries(problem?.errors ?? {})) {
    const match = /books\[(\d+)\]\.(\w+)/i.exec(key);
    const field = match && FIELDS.find((f) => f.toLowerCase() === match[2].toLowerCase());
    const input = field && rows[Number(match[1])]?.querySelector(`[name="${field}"]`);
    if (input) {
      input.classList.add('invalid');
      input.after(el('div', { class: 'field-error' }, translate(field, messages[0])));
    } else {
      general.push(...messages);
    }
  }
  if (general.length || !problem?.errors) {
    $('#sell-errors').replaceChildren(...(general.length ? general : [problem?.title ?? 'Noget gik galt.']).map((m) => el('div', {}, m)));
    $('#sell-errors').hidden = false;
  }
}

function translate(field, message) {
  const texts = {
    isbn: 'ISBN er påkrævet (max 50 tegn).',
    title: 'Titel er påkrævet (max 300 tegn).',
    author: 'Forfatter er påkrævet (max 200 tegn).',
    condition: 'Vælg Ny eller Brugt.',
    price: 'Pris skal være mellem 0,01 og 100.000.',
    quantity: 'Antal skal være mellem 1 og 100.',
  };
  return texts[field] ?? message;
}

/** How many copies search currently shows per ISBN for a title - used to see when the new books arrive. */
async function searchCounts(title) {
  const result = await api('GET', `/api/books/search?q=${encodeURIComponent(title)}&pageSize=50`);
  const counts = new Map();
  if (result.ok) for (const b of result.data.results) counts.set(b.isbn, b.newCount + b.usedCount);
  return counts;
}

async function submitSell(event) {
  event.preventDefault();
  clearErrors();
  const books = readRows();
  const button = $('#sell-submit');
  button.disabled = true;

  try {
    // Remember what search shows BEFORE, so we can tell when our books have arrived.
    const before = new Map();
    for (const title of new Set(books.map((b) => b.title).filter(Boolean))) before.set(title, await searchCounts(title));

    const result = await api('POST', '/api/listings', { books });
    if (result.status === 400) return showErrors(result.data);
    if (!result.ok) return showErrors({ title: `Fejl ${result.status}: kunne ikke gemme bøgerne.` });

    const listings = result.data;
    $('#sell-rows').replaceChildren();
    addRow();
    await followEventualConsistency(listings, result.ms, before);
  } finally {
    button.disabled = false;
  }
}

/** Shows the journey: saved (synchronously) → visible in search (asynchronously, eventually consistent). */
async function followEventualConsistency(listings, restMs, before) {
  const box = $('#sell-result');
  const step = (state, title, text, time) => el('li', { class: state },
    el('span', { class: 'step-icon' }, state === 'done' ? '✓' : state === 'failed' ? '!' : ''),
    el('div', { class: 'step-text' }, el('strong', {}, title), el('span', {}, text)),
    time ? el('span', { class: 'step-time' }, time) : null);

  const count = listings.reduce((sum, l) => sum + l.quantity, 0);
  const saved = step('done', `${listings.length} ${listings.length === 1 ? 'opslag' : 'opslag'} gemt (${count} eksemplarer)`,
    'Synkront REST-kald til ListingService. Opslag og beskeder gemt i én transaktion (outbox).', ms(restMs));
  const render = (searchStep) => box.replaceChildren(
    el('h2', {}, 'Bøgerne er sat til salg'),
    el('ol', { class: 'timeline' }, saved, searchStep),
  );

  render(step('running', 'Venter på at bøgerne kan søges frem …',
    'Outbox → RabbitMQ → WarehouseService → outbox → RabbitMQ → SearchService → Redis'));
  box.hidden = false;

  // Expected count per ISBN once search has caught up.
  const expected = new Map();
  for (const l of listings) {
    const key = `${l.title}|${l.isbn}`;
    const baseline = before.get(l.title)?.get(l.isbn) ?? 0;
    expected.set(key, (expected.get(key) ?? baseline) + l.quantity);
  }

  const started = performance.now();
  while (performance.now() - started < 20000) {
    let allVisible = true;
    for (const [key, want] of expected) {
      const [title, isbn] = key.split('|');
      if (((await searchCounts(title)).get(isbn) ?? 0) < want) { allVisible = false; break; }
    }
    if (allVisible) {
      const elapsed = performance.now() - started;
      render(step('done', 'Kan nu findes ved søgning', 'Eventual consistency: søgningen har fået besked asynkront.', ms(restMs + elapsed)));
      box.append(el('div', { class: 'actions' },
        el('button', { class: 'btn', onclick: () => showInSearch(listings[0].title) }, 'Se i søgning'),
        el('a', { class: 'btn ghost', href: '#mine' }, 'Mine opslag')));
      return;
    }
    await sleep(150);
  }

  render(step('failed', 'Ikke synlig i søgningen endnu',
    'Tjek RabbitMQ (køer og dead-letter-køer) og at Warehouse og Search kører. Findes ISBN\'et allerede under en anden titel, vises bogen under den titel (første titel vinder).'));
}

function showInSearch(text) {
  $('#search-input').value = text;
  search.page = 1;
  location.hash = '#search';
  runSearch();
}

// ---------------------------------------------------------------------------
// My listings
// ---------------------------------------------------------------------------

async function loadMine() {
  if (!session.user) return;
  const result = await api('GET', '/api/listings/mine');
  const body = $('#mine-rows');
  if (!result.ok) {
    body.replaceChildren(el('tr', {}, el('td', { colspan: 8 }, 'Kunne ikke hente opslag.')));
    return;
  }

  $('#mine-empty').hidden = result.data.length > 0;
  body.replaceChildren(...result.data.map(listingRow));
}

function listingRow(listing) {
  const withdrawn = !!listing.withdrawnAt;
  const actions = el('td', {});

  if (!withdrawn) {
    if (session.user?.isLibrarian) {
      const input = el('input', { type: 'number', min: '0', max: '10000', value: listing.quantity, title: 'Nyt antal på lager' });
      actions.append(el('div', { class: 'adjust' },
        input,
        el('button', { class: 'btn small', onclick: () => adjustStock(listing, Number(input.value)) }, 'Justér lager'),
        el('button', { class: 'btn small danger', onclick: () => withdraw(listing) }, 'Træk tilbage')));
    } else {
      actions.append(el('button', { class: 'btn small danger', onclick: () => withdraw(listing) }, 'Træk tilbage'));
    }
  }

  return el('tr', { class: withdrawn ? 'withdrawn' : '' },
    el('td', {}, el('strong', {}, listing.title), el('div', { class: 'isbn' }, listing.author)),
    el('td', { class: 'mono' }, listing.isbn),
    el('td', {}, el('span', { class: `badge ${listing.condition === 'New' ? 'new' : 'used'}` }, listing.condition === 'New' ? 'Ny' : 'Brugt')),
    el('td', {}, kr(listing.price)),
    el('td', {}, listing.quantity),
    el('td', {}, new Date(listing.createdAt).toLocaleString('da-DK', { dateStyle: 'short', timeStyle: 'short' })),
    el('td', {}, el('span', { class: `badge ${withdrawn ? 'off' : 'ok'}` }, withdrawn ? 'Trukket tilbage' : 'Til salg')),
    actions,
  );
}

async function withdraw(listing) {
  if (!confirm(`Træk “${listing.title}” tilbage fra salg?`)) return;
  const result = await api('DELETE', `/api/listings/${listing.id}`);
  if (result.ok) {
    toast('Trukket tilbage. Bogen forsvinder fra søgningen om et øjeblik.');
    loadMine();
  } else {
    toast(`Kunne ikke trække tilbage (fejl ${result.status}).`, 'error');
  }
}

async function adjustStock(listing, quantity) {
  const result = await api('PUT', `/api/stock/${listing.id}`, { quantity });
  const messages = {
    204: `Lager for “${listing.title}” sat til ${quantity}. Søgningen opdateres om et øjeblik.`,
    400: 'Antal skal være mellem 0 og 10.000.',
    403: 'Kun bibliotekarer må justere lager.',
    404: 'Warehouse kender ikke opslaget endnu (eventual consistency). Prøv igen om et øjeblik.',
    409: 'Opslaget er trukket tilbage.',
  };
  toast(messages[result.status] ?? `Fejl ${result.status}.`, result.ok ? 'info' : 'error');
}

// ---------------------------------------------------------------------------
// System status (health of each service)
// ---------------------------------------------------------------------------

const SERVICES = [
  { id: 'listing', name: 'Listing' },
  { id: 'warehouse', name: 'Warehouse' },
  { id: 'search', name: 'Search' },
];

async function refreshStatus() {
  const items = await Promise.all(SERVICES.map(async (service) => {
    const result = await api('GET', `/status/${service.id}`);
    const healthy = result.ok && result.data?.status === 'Healthy';
    const checks = (result.data?.checks ?? []).map((c) => `${c.name}: ${c.status}`).join('\n');
    const title = healthy
      ? `${service.name}Service er sund\n${checks}\nInstans: ${result.data.instance}`
      : `${service.name}Service svarer ikke eller er usund (HTTP ${result.status})\n${checks}`;
    return el('span', { class: 'status-item', title },
      el('span', { class: `dot ${healthy ? 'ok' : 'bad'}` }),
      el('strong', {}, service.name),
      healthy ? ms(result.ms) : 'nede');
  }));
  $('#status-items').replaceChildren(...items);
}

// ---------------------------------------------------------------------------
// Start
// ---------------------------------------------------------------------------

function init() {
  window.addEventListener('hashchange', showView);

  $('#login-form').addEventListener('submit', (e) => {
    e.preventDefault();
    const form = new FormData(e.target);
    login(form.get('username'), form.get('password'));
  });
  $('#login-cancel').addEventListener('click', () => $('#login-dialog').close());
  document.querySelectorAll('.chip[data-user]').forEach((chip) => chip.addEventListener('click', () => {
    $('#login-form [name=username]').value = chip.dataset.user;
    $('#login-form [name=password]').value = 'Passw0rd!';
    $('#login-form').requestSubmit();
  }));
  document.querySelectorAll('[data-action="login"]').forEach((b) => b.addEventListener('click', openLogin));

  $('#search-input').addEventListener('input', () => {
    clearTimeout(search.timer);
    search.page = 1;
    search.timer = setTimeout(runSearch, 200);
  });
  $('#auto-refresh').addEventListener('change', (e) => setAutoRefresh(e.target.checked));

  $('#add-row').addEventListener('click', () => addRow());
  $('#fill-examples').addEventListener('click', fillExamples);
  $('#sell-form').addEventListener('submit', submitSell);

  renderUser();
  showView();
  runSearch();
  refreshStatus();
  setInterval(refreshStatus, 5000);
}

init();
