'use strict';
// The page of the remote control. It asks for the show, and the app answers when something changed. Words go in as text, never as HTML.
const $ = id => document.getElementById(id);
const store = 'churchpresenter-key';
let key = localStorage.getItem(store) || '';
let now = null, list = null, listOf = '', run = 0;

class Refused extends Error { constructor(status, message) { super(message); this.status = status; } }

async function call(method, path, bearer, body) {
  const stop = new AbortController();
  const timer = setTimeout(() => stop.abort(), 40000);
  try {
    const answer = await fetch('/api/' + path, { method, body, signal: stop.signal, headers: bearer ? { Authorization: 'Bearer ' + bearer } : {} });
    const data = await answer.json();
    if (!answer.ok) throw new Refused(answer.status, data.error ? data.error.message : 'The app did not answer.');
    return data;
  } finally { clearTimeout(timer); }
}
const pause = ms => new Promise(done => setTimeout(done, ms));

function make(tag, text, name) {
  const e = document.createElement(tag);
  if (text) e.textContent = text;
  if (name) e.className = name;
  return e;
}

// ---- Connect ----
function connect(problem) {
  run++;
  $('show').hidden = true;
  $('connect').hidden = false;
  $('ask').hidden = false;
  $('waiting').hidden = true;
  $('connectText').hidden = false;
  $('connectProblem').textContent = problem || '';
  if (!$('name').value) $('name').value = /iPad/.test(navigator.userAgent) ? 'iPad' : /iPhone/.test(navigator.userAgent) ? 'iPhone' : /Android/.test(navigator.userAgent) ? 'Android phone' : 'Browser';
}

$('ask').addEventListener('submit', async e => {
  e.preventDefault();
  const button = $('ask').querySelector('button');
  button.disabled = true;
  try {
    const asked = await call('POST', 'pair', '', $('name').value);
    $('code').textContent = asked.code;
    $('ask').hidden = $('connectText').hidden = true;
    $('waiting').hidden = false;
    $('connectProblem').textContent = '';
    let answer;
    do answer = await call('GET', 'pair', asked.ticket); while (answer.waiting);
    key = answer.key;
    localStorage.setItem(store, key);
    start();
  } catch (problem) {
    connect(problem instanceof Refused ? problem.message : 'The app does not answer. Is it open, and is this device in the same network?');
  } finally { button.disabled = false; }
});

// ---- The show ----
async function start() {
  const mine = ++run;
  $('connect').hidden = true;
  $('show').hidden = false;
  say('Connecting…');
  now = null; listOf = '';
  while (mine === run) {
    try {
      const next = await call('GET', 'now' + (now ? '?after=' + now.change : ''), key);
      if (mine !== run) return;
      if (next.list !== listOf) {
        list = await call('GET', 'service', key);
        listOf = list.list;
        slides();
      }
      draw(next);
    } catch (problem) {
      if (mine !== run) return;
      if (problem.status === 401) { key = ''; localStorage.removeItem(store); return connect(problem.message); }
      now = null;
      say('No connection. Trying again…', true);
      lock(true);
      await pause(2000);
    }
  }
}

function say(text, bad) { $('state').textContent = text; $('state').className = bad ? 'problem' : ''; }
function lock(on) { for (const b of document.querySelectorAll('#show button:not([role=tab])')) b.disabled = on || b.dataset.off === '1'; }
const place = s => s ? [s.item, s.group, s.of > 1 ? s.number + ' of ' + s.of : '', s.builds ? 'build ' + s.build + ' of ' + s.builds : ''].filter(Boolean).join(' · ') : '';

function draw(next) {
  const moved = !now || !now.slide || !next.slide || now.slide.at !== next.slide.at;
  now = next;
  const may = now.may !== 'See';
  $('show').className = may ? '' : 'look';
  $('service').textContent = now.service;
  say(now.audience ? 'Connected' : 'Connected. The audience screens are off.');
  $('liveTitle').textContent = !now.slide ? 'Nothing is live' : now.slide.onScreens ? 'Live' : 'Cleared. The last slide was:';
  $('liveWhere').textContent = place(now.slide);
  $('liveWords').textContent = now.slide ? now.slide.words : '';
  $('nextWhere').textContent = place(now.next) || 'The end of the service';
  $('nextWords').textContent = now.next ? now.next.words : '';
  $('buttons').hidden = !may;
  $('next').dataset.off = now.hasNext ? '' : '1';
  $('back').dataset.off = now.hasBack ? '' : '1';
  for (const b of $('slides').querySelectorAll('.row')) {
    const on = !!now.slide && +b.dataset.at === now.slide.at;
    b.setAttribute('aria-current', on);
    b.dataset.off = may ? '' : '1';
    if (on && moved && !$('slides').hidden) b.scrollIntoView({ block: 'nearest' });
  }
  const rows = (now.macros || []).map(m => {
    const b = make('button', '', 'row');
    b.append(make('span', m.name));
    if (m.runs) b.append(make('small', 'Runs now'));
    b.dataset.off = may ? '' : '1';
    b.addEventListener('click', () => send('macro/' + encodeURIComponent(m.id)));
    return b;
  });
  $('macros').replaceChildren(...(rows.length ? rows : [make('p', 'The library has no macros.')]));
  const layers = now.layers.map(l => {
    const b = make('button', '', 'row');
    b.append(make('span', 'Clear ' + l.name));
    if (l.shows || l.locked) b.append(make('small', [l.shows, l.locked ? 'Locked' : ''].filter(Boolean).join(' · ')));
    b.dataset.off = may ? '' : '1';
    b.addEventListener('click', () => send('clear/' + encodeURIComponent(l.key)));
    return b;
  });
  if (layers.length > 1) {
    const all = make('button', 'Clear all');
    all.dataset.off = may ? '' : '1';
    all.addEventListener('click', () => send('clear'));
    layers.push(all);
  }
  $('layers').replaceChildren(...(layers.length ? layers : [make('p', 'No layer shows anything now.')]));
  lock(false);
}

function slides() {
  const all = [];
  let section = null;
  for (const item of list.items) {
    if (item.section !== section && (section = item.section)) all.push(make('h2', section));
    all.push(make('h3', item.title));
    for (const s of item.slides) {
      const b = make('button', '', s.skipped ? 'row skipped' : 'row');
      b.style.setProperty('--group', s.color);
      b.append(make('small', [s.number, s.group, s.skipped ? 'Disabled' : ''].filter(Boolean).join(' · ')), make('span', s.words.replace(/\s+/g, ' ')));
      b.dataset.at = s.at;
      b.addEventListener('click', () => send('take/' + s.at + '?id=' + s.id));
      all.push(b);
    }
  }
  $('slides').replaceChildren(...(all.length ? all : [make('p', 'The service has no slides.')]));
}

// Two quick taps are two steps, one after the other.
let last = Promise.resolve();
function send(command) {
  last = last.then(async () => {
    try { draw(await call('POST', command, key)); }
    catch (problem) { say(problem instanceof Refused ? problem.message : 'No connection. The app did not get that.', true); }
  });
}
$('next').addEventListener('click', () => send('next'));
$('back').addEventListener('click', () => send('back'));

const tabs = [...document.querySelectorAll('[role=tab]')];
function open(tab) { for (const t of tabs) { t.setAttribute('aria-selected', t === tab); t.tabIndex = t === tab ? 0 : -1; $(t.getAttribute('aria-controls')).hidden = t !== tab; } }
for (const t of tabs) {
  t.addEventListener('click', () => open(t));
  t.addEventListener('keydown', e => {
    const by = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
    if (!by) return;
    const to = tabs[(tabs.indexOf(t) + by + tabs.length) % tabs.length];
    open(to); to.focus();
  });
}
open(tabs[0]);

if (key) start(); else connect();
