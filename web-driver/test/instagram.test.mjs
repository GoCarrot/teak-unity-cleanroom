import assert from 'node:assert/strict';
import { test } from 'node:test';
import { preview } from '../lib/instagram.mjs';
import { fakePage } from './fake-page.mjs';

const options = { url: 'https://links.example/abc', user: 'test.account', shot: 'shot.png', log: () => {} };
const page = (reads = {}) => fakePage(
  ['open', 'openOwnChat', 'type', 'send', 'screenshotSent', 'clearDraft'],
  { signedInName: 'test.account', chatNames: ['test.account'], draft: options.url, hasSent: true, hasCard: true,
    unsend: true, ...reads });

test('sends once to its own chat, screenshots it and unsends it', async () => {
  const own = page();
  await preview(own, options);
  assert.equal(own.calls.filter((c) => c === 'send').length, 1);
  assert.ok(own.calls.indexOf('send') < own.calls.indexOf('screenshotSent'));
  assert.ok(own.calls.indexOf('screenshotSent') < own.calls.indexOf('unsend'));
});

for (const [why, reads] of [
  ['another account is signed in', { signedInName: 'somebody.else' }],
  ['the open chat is someone else’s', { chatNames: ['somebody.else'] }],
  ['the open chat is a group with the account in it', { chatNames: ['test.account', 'somebody.else'] }],
  ['the open chat names nobody', { chatNames: [] }]
]) {
  test(`types and sends nothing when ${why}`, async () => {
    const other = page(reads);
    await assert.rejects(preview(other, options), /so nothing was/);
    assert.ok(!other.calls.includes('type'));
    assert.ok(!other.calls.includes('send'));
  });
}

test('unsends after a send that never showed', async () => {
  const lost = page({ hasSent: false });
  await assert.rejects(preview(lost, options), /didn't show as sent/);
  assert.ok(lost.calls.includes('unsend'));
});

test('sends nothing when the composer holds something else', async () => {
  const wrong = page({ draft: 'https://links.example/abd' });
  await assert.rejects(preview(wrong, options), /not the URL/);
  assert.ok(!wrong.calls.includes('send'));
  assert.ok(wrong.calls.includes('clearDraft'));
});

test('says so when the link is left in the chat', async () => {
  const lines = [];
  await preview(page({ unsend: false }), { ...options, log: (line) => lines.push(line) });
  assert.match(lines.join('\n'), /unsend failed, the link is still in the account's own chat/);
});
