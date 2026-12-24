import assert from 'node:assert/strict';
import { test } from 'node:test';
import { read } from '../lib/messenger.mjs';
import { fakePage as recording } from './fake-page.mjs';

const WRAPPED = 'https://l.facebook.com/l.php?u=https%3A%2F%2Flinks.example%2Fabc%3Fteak_reward_id%3D42&h=1';

const fakePage = (reads = {}) => recording(
  ['open', 'openThread', 'screenshotThread'],
  { asksForPinOrRestore: null, openThread: 'the chat list', buttons: [{ title: 'Claim reward', href: WRAPPED }], ...reads });

const options = (lines = []) => ({ thread: 'Test Page', shot: 'shot.png', log: (l) => lines.push(l) });

test('prints each button with its href exactly as Messenger has it, then screenshots', async () => {
  const lines = [];
  const page = fakePage();
  await read(page, options(lines));
  assert.deepEqual(lines, [
    '[driver] messenger: thread with Test Page is in the chat list',
    `[driver] messenger: button "Claim reward" -> ${WRAPPED}`
  ]);
  assert.equal(page.calls.at(-1), 'screenshotThread');
});

for (const asks of ['a PIN', 'a restore']) {
  test(`stops before any thread when Messenger asks for ${asks}`, async () => {
    const page = fakePage({ asksForPinOrRestore: asks });
    await assert.rejects(read(page, options()), new RegExp(`asks for ${asks} before it shows any thread`));
    assert.ok(!page.calls.includes('openThread'));
  });
}

test('a thread with no buttons is a failure, not an empty success', async () => {
  const page = fakePage({ buttons: [] });
  await assert.rejects(read(page, options()), /no buttons in the thread with Test Page/);
  assert.ok(!page.calls.includes('screenshotThread'));
});

test('needs a thread name before it opens anything', async () => {
  const page = fakePage();
  await assert.rejects(read(page, { ...options(), thread: undefined }), /CLEANROOM_MESSENGER_THREAD is needed/);
  assert.deepEqual(page.calls, []);
});
