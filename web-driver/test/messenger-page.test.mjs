// Messenger's page controls against a stand-in. The stand-in was written on 2026-12-23 from memory of
// the pages, without a live run: it checks the code's own logic (the href comes back untouched, a PIN
// prompt is seen), not the real selectors. Nothing leaves the machine.
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { read } from '../lib/messenger.mjs';
import { openProfile } from '../lib/session.mjs';
import { messengerPage } from '../pages/messenger.mjs';

const WRAPPED = 'https://l.facebook.com/l.php?u=https%3A%2F%2Flinks.example%2Fabc%3Fteak_reward_id%3D42&h=1';

const messages = ({ pin }) => `
${pin ? '<div id="gate">Enter your PIN to restore your chats</div>' : ''}
<div role="main">
  <a href="/t/1">Test Page</a>
  <div id="thread">
    <a href="${WRAPPED}">Claim reward</a>
    <a href="https://l.facebook.com/l.php?u=https%3A%2F%2Fteak.io&h=2">About Teak</a>
  </div>
</div>`;

async function run(site) {
  const dir = mkdtempSync(join(tmpdir(), 'messenger-'));
  const context = await openProfile(join(dir, 'profile'), { headless: true });
  const body = typeof site === 'function' ? site : () => messages(site);
  await context.route('**/*', (route) => route.fulfill({ contentType: 'text/html', body: body(route.request().url()) }));
  const lines = [];
  try {
    const page = context.pages()[0] ?? await context.newPage();
    const error = await read(messengerPage(page, { settle: 0 }),
      { thread: 'Test Page', shot: join(dir, 'thread.png'), log: (l) => lines.push(l) }).then(() => null, (e) => e);
    return { error, lines };
  } finally {
    await context.close();
    rmSync(dir, { recursive: true, force: true });
  }
}

test('reads the thread\'s buttons with the l.facebook.com href untouched', async () => {
  const { error, lines } = await run({ pin: false });
  assert.equal(error, null);
  assert.deepEqual(lines, [
    '[driver] messenger: thread with Test Page is in the chat list',
    `[driver] messenger: button "Claim reward" -> ${WRAPPED}`,
    '[driver] messenger: button "About Teak" -> https://l.facebook.com/l.php?u=https%3A%2F%2Fteak.io&h=2'
  ]);
});

test('stops on a PIN prompt instead of reading', async () => {
  const { error, lines } = await run({ pin: true });
  assert.match(error.message, /asks for a PIN before it shows any thread/);
  assert.deepEqual(lines, []);
});

// As read live: the thread is under Spam in message requests, and a template's button is a div that
// opens a new tab.
const LINK = 'https://links.example/e/abc?teak_reward_id=42';
const requests = `
<div role="main">
  <span onclick="document.getElementById('spam').hidden = false">Spam</span>
  <div id="spam" hidden><a href="/messages/requests/t/1">Test Page sent an attachment.</a></div>
</div>`;
const thread = `
<div role="main">
  <div><div onclick="window.open('${LINK}')"><span>Claim reward</span></div></div>
</div>`;

test('finds a thread in Spam and reads where its template button opens, without loading it', async () => {
  const served = [];
  const { error, lines } = await run((url) => {
    served.push(url);
    const { pathname } = new URL(url);
    if (pathname === '/messages/requests/') return requests;
    if (pathname === '/messages/requests/t/1') return thread;
    return '<div role="main">No chats</div>';
  });
  assert.equal(error, null);
  assert.deepEqual(lines, [
    '[driver] messenger: thread with Test Page is in message requests > Spam',
    `[driver] messenger: button "Claim reward" -> ${LINK}`
  ]);
  assert.deepEqual(served.filter((url) => url.startsWith('https://links.example/')), []);
});

// A template button that navigates the thread's own tab instead of opening a new one.
const sameTabThread = `
<div role="main">
  <div><div onclick="location.href = '${LINK}'"><span>Claim reward</span></div></div>
</div>`;

test('reads where a template button goes without loading it, even when it navigates the same tab', async () => {
  const served = [];
  const { error, lines } = await run((url) => {
    served.push(url);
    const { pathname } = new URL(url);
    if (pathname === '/messages/requests/') return requests;
    if (pathname === '/messages/requests/t/1') return sameTabThread;
    return '<div role="main">No chats</div>';
  });
  assert.equal(error, null);
  assert.deepEqual(lines, [
    '[driver] messenger: thread with Test Page is in message requests > Spam',
    `[driver] messenger: button "Claim reward" -> ${LINK}`
  ]);
  assert.deepEqual(served.filter((url) => url.startsWith('https://links.example/')), []);
});
