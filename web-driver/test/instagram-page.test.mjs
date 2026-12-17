// The send flow and its page controls, against a stand-in for Instagram built like the pages seen on
// 2026-12-16: the search lists strangers, the chat's header has no username, and the sent message and
// its card both lag. Nothing leaves the machine.
import assert from 'node:assert/strict';
import { existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { preview } from '../lib/instagram.mjs';
import { openProfile } from '../lib/session.mjs';
import { instagramPage } from '../pages/instagram.mjs';

const LINK = 'https://links.example/abc';

const chrome = `
<a href="/test.account/" aria-label="test.account's profile picture">me</a>
<div role="button" id="new">New message</div>
<input aria-label="Search">
<div role="dialog" id="search" hidden>
  <input type="text" aria-label="To:">
  <div role="option"><span>Test Account</span> <span>test.account.fan</span></div>
  <div role="option" id="own"><span>Test Account</span> <span>test.account</span></div>
  <button id="chat">Chat</button>
</div>
<script>
  let picked;
  document.getElementById('new').onclick = () => { search.hidden = false; };
  for (const option of document.querySelectorAll('[role="option"]')) option.onclick = () => { picked = option.id; };
  chat.onclick = () => { location.href = picked === 'own' ? '/direct/t/100/' : '/direct/t/200/'; };
</script>`;

const thread = `${chrome}
<main>
  <h2>Test Account</h2>
  <div id="messages"></div>
  <div role="textbox" contenteditable="true" aria-placeholder="Message..." id="box" style="min-height: 20px"></div>
</main>
<div role="dialog" id="menu" hidden><button id="unsend">Unsend</button></div>
<div role="dialog" id="sure" hidden><div role="heading" aria-level="1"><h1>Unsend message?</h1> This will remove the message for everyone.</div><button id="yes">Unsend</button><button>Cancel</button></div>
<script>
  let chosen;
  const show = ({ id, url }, card) => {
    const group = document.createElement('div');
    group.setAttribute('role', 'group');
    group.innerHTML = '<article><a href="' + url + '">' + url + '</a></article>'
      + '<button aria-label="See more options for message from test.account">...</button>';
    group.querySelector('button').onclick = () => { chosen = { id, group }; menu.hidden = false; };
    messages.append(group);
    setTimeout(() => group.querySelector('article')
      .insertAdjacentHTML('beforeend', '<a href="' + url + '">A title</a>'), card);
  };
  fetch('/api/graphql', { headers: { 'x-fb-friendly-name': 'IGDThreadDetailQuery' } });
  fetch('/messages').then((r) => r.json()).then((all) => all.forEach((m) => show(m, 0)));
  box.onkeydown = async (event) => {
    if (event.key !== 'Enter') return;
    event.preventDefault();
    const sent = await (await fetch('/send?url=' + encodeURIComponent(box.innerText.trim()))).json();
    box.textContent = '';
    setTimeout(() => show(sent, 2000), 1000);
  };
  unsend.onclick = () => { menu.hidden = true; sure.hidden = false; };
  yes.onclick = async () => {
    sure.hidden = true;
    await fetch('/unsend?id=' + chosen.id);
    chosen.group.remove();
  };
</script>`;

// The chat starts with an earlier message of the same link, as after a run whose unsend failed.
async function run({ others = [], unsends = true, drawDelay = 0, old = true } = {}) {
  const dir = mkdtempSync(join(tmpdir(), 'share-instagram-'));
  const context = await openProfile(join(dir, 'profile'), { headless: true });
  await context.addCookies([{ name: 'ds_user_id', value: '7', domain: '.instagram.com', path: '/' }]);
  let messages = old ? [{ id: 'old', url: LINK }] : [];
  const hits = [];
  await context.route('**/*', async (route) => {
    const url = new URL(route.request().url());
    hits.push(url.pathname);
    const json = (body) => route.fulfill({ contentType: 'application/json', body: JSON.stringify(body) });
    if (url.pathname === '/api/graphql') {
      return json({ data: { get_slide_thread_nullable: { as_ig_direct_thread: {
        thread_key: '100', users: others.map((username) => ({ username })), is_group: false,
        slide_messages: { edges: messages.map((m) => ({ node: { id: m.id, text: m.url } })) },
        viewer: { id: '7', username: 'test.account', interop_messaging_user_fbid: '100' }
      } } } });
    }
    if (url.pathname === '/messages') {
      await new Promise((resolve) => setTimeout(resolve, drawDelay));  // the list draws later than the data
      return json(messages);
    }
    if (url.pathname === '/send') {
      messages = [...messages, { id: 'new', url: url.searchParams.get('url') }];
      return json(messages.at(-1));
    }
    if (url.pathname === '/unsend') {
      if (unsends) messages = messages.filter((m) => m.id !== url.searchParams.get('id'));
      return json({});
    }
    await route.fulfill({ contentType: 'text/html', body: url.pathname.startsWith('/direct/t/') ? thread : chrome });
  });
  const shot = join(dir, 'instagram.png');
  const lines = [];
  try {
    const page = context.pages()[0] ?? await context.newPage();
    const error = await preview(instagramPage(page, { settle: 0 }),
      { url: LINK, user: 'test.account', shot, log: (line) => lines.push(line) }).then(() => null, (e) => e);
    return { error, hits, lines: lines.join('\n'), left: messages.map((m) => m.id), shot: existsSync(shot) };
  } finally {
    await context.close();
    rmSync(dir, { recursive: true, force: true });
  }
}

test('sends to the exact username, screenshots the card and unsends only its own message', async () => {
  const { error, lines, left, shot } = await run();
  assert.equal(error, null);
  assert.match(lines, /instagram: link card shown\n.*instagram: unsent/);
  assert.deepEqual(left, ['old']);
  assert.ok(shot);
});

test('sends nothing when the chat’s data names someone else', async () => {
  const { error, hits, left } = await run({ others: ['somebody.else'] });
  assert.match(error.message, /with somebody\.else isn't test\.account's own/);
  assert.ok(!hits.includes('/send'));
  assert.deepEqual(left, ['old']);
});

test('says so when the message is still there after a reload', async () => {
  const { lines, left } = await run({ unsends: false });
  assert.match(lines, /unsend failed, the link is still in the account's own chat/);
  assert.deepEqual(left, ['old', 'new']);
});

test('waits for a late-drawn list, so it unsends its own message and says so', async () => {
  const { error, lines, left } = await run({ drawDelay: 2000 });
  assert.equal(error, null);
  assert.match(lines, /instagram: unsent/);
  assert.deepEqual(left, ['old']);
});

test('says so when the message is still there after a late-drawn reload', async () => {
  const { lines, left } = await run({ unsends: false, drawDelay: 6000 });
  assert.match(lines, /unsend failed, the link is still in the account's own chat/);
  assert.deepEqual(left, ['old', 'new']);
});
