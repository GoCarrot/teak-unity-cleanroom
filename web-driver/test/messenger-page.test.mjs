// Messenger's page controls against a stand-in. The stand-in is written from memory of how the pages
// looked in 2026-12, not from a run: it checks the code's own logic (the href comes back untouched, a
// PIN prompt is seen), and the first live run is what checks the selectors. Nothing leaves the machine.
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
  await context.route('**/*', (route) => route.fulfill({ contentType: 'text/html', body: messages(site) }));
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
    `[driver] messenger: button "Claim reward" -> ${WRAPPED}`,
    '[driver] messenger: button "About Teak" -> https://l.facebook.com/l.php?u=https%3A%2F%2Fteak.io&h=2'
  ]);
});

test('stops on a PIN prompt instead of reading', async () => {
  const { error, lines } = await run({ pin: true });
  assert.match(error.message, /asks for a PIN before it shows any thread/);
  assert.deepEqual(lines, []);
});
