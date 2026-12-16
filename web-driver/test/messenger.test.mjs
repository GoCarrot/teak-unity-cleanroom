import assert from 'node:assert/strict';
import { test } from 'node:test';
import { preview } from '../lib/messenger.mjs';
import { fakePage } from './fake-page.mjs';

const options = { url: 'https://links.example/abc', name: 'Test Account', shot: 'shot.png', log: () => {} };
const page = (reads = {}) => fakePage(
  ['open', 'openOwnChat', 'type', 'send', 'screenshotDraft', 'clearDraft'],
  { signedInName: 'Test Account', threadId: '100', accountId: '100', chatName: 'Test Account', draft: options.url,
    hasCard: true, ...reads });

test('screenshots the unsent link in its own chat and clears it', async () => {
  const own = page();
  await preview(own, options);
  assert.ok(own.calls.indexOf('screenshotDraft') < own.calls.indexOf('clearDraft'));
  assert.ok(!own.calls.includes('send'));
});

for (const [why, reads] of [
  ['another account is signed in', { signedInName: 'Somebody Else' }],
  ['the open chat is a namesake’s', { threadId: '200' }],
  ['the account id is unknown', { threadId: undefined, accountId: undefined }],
  ['the chat is titled someone else', { chatName: 'Somebody Else' }]
]) {
  test(`types nothing when ${why}`, async () => {
    const other = page(reads);
    await assert.rejects(preview(other, options), /so nothing was/);
    assert.ok(!other.calls.includes('type'));
  });
}
