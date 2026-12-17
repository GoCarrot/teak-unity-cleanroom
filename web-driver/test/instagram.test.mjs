import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Stuck } from '../lib/guards.mjs';
import { preview } from '../lib/instagram.mjs';
import { fakePage } from './fake-page.mjs';

const options = { url: 'https://links.example/abc', user: 'test.account', shot: 'shot.png', log: () => {} };
const own = { id: '100', ownId: '100', viewer: 'test.account', others: [], group: false };
const page = (reads = {}) => fakePage(
  ['open', 'openOwnChat', 'listDrawn', 'type', 'send', 'screenshotSent', 'clearDraft'],
  { signedInName: 'test.account', chat: own, draft: options.url, hasSent: true, hasCard: true,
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
  ['the open chat is someone else’s', { chat: { ...own, id: '200', others: ['somebody.else'] } }],
  ['the open chat is a group with the account in it', { chat: { ...own, others: ['somebody.else'], group: true } }],
  ['the chat’s id isn’t the account’s own', { chat: { ...own, id: '200' } }],
  ['the chat’s members are unknown', { chat: { ...own, others: undefined } }],
  ['neither id is known', { chat: { ...own, id: undefined, ownId: undefined } }],
  ['the chat was read as another account', { chat: { ...own, viewer: 'somebody.else' } }]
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

test('says so when unsending throws', async () => {
  const stuck = page();
  stuck.unsend = async () => { throw new Error('no Unsend button'); };
  const lines = [];
  await preview(stuck, { ...options, log: (line) => lines.push(line) });
  assert.match(lines.join('\n'), /unsend stopped: no Unsend button\n.*unsend failed, the link is still in the account's own chat/);
});

test('says so when the link is left in the chat', async () => {
  const lines = [];
  await preview(page({ unsend: false }), { ...options, log: (line) => lines.push(line) });
  assert.match(lines.join('\n'), /unsend failed, the link is still in the account's own chat/);
});

test('types and sends nothing when the chat list never draws, and says nothing of an unsend', async () => {
  const late = page();
  late.listDrawn = async () => { late.calls.push('listDrawn'); throw new Stuck("the chat's messages didn't all draw, so nothing was sent"); };
  const lines = [];
  await assert.rejects(preview(late, { ...options, log: (line) => lines.push(line) }), /didn't all draw/);
  assert.ok(!late.calls.includes('type'));
  assert.ok(!late.calls.includes('send'));
  assert.ok(!late.calls.includes('unsend'));
  assert.deepEqual(lines, []);
});
