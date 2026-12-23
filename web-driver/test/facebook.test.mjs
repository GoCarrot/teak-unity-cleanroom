import assert from 'node:assert/strict';
import { test } from 'node:test';
import { comment, post, preview } from '../lib/facebook.mjs';
import { fakePage as recording } from './fake-page.mjs';

const URL_ = 'https://links.example/abc';

// `reads` overrides what the page shows.
const fakePage = (reads = {}) => recording(
  ['open', 'openComposer', 'type', 'discard', 'chooseOnlyMe', 'post', 'screenshotDraft', 'screenshotPost'],
  { signedInName: 'Test Account', draft: URL_, hasCard: true, audience: 'Only me', sharesElsewhere: false,
    countPosts: 0, showNewPost: { audience: 'Only me', card: true }, ...reads });

const options = { url: URL_, name: 'Test Account', shot: 'shot.png', log: () => {} };

test('a preview screenshots the draft, discards it and posts nothing', async () => {
  const page = fakePage();
  await preview(page, options);
  assert.ok(page.calls.indexOf('screenshotDraft') < page.calls.indexOf('discard'));
  assert.ok(!page.calls.includes('post'));
});

test('another signed-in account stops both steps before anything is typed', async () => {
  for (const step of [preview, post]) {
    const page = fakePage({ signedInName: 'Somebody Else' });
    await assert.rejects(step(page, options), /is "Somebody Else", not Test Account/);
    assert.deepEqual(page.calls, ['open', 'signedInName']);
  }
});

test('posts when the audience reads Only me', async () => {
  const page = fakePage();
  await post(page, options);
  assert.ok(page.calls.includes('post'));
  assert.ok(page.calls.indexOf('hasCard') < page.calls.indexOf('post'));
  assert.ok(!page.calls.includes('discard'));
});

for (const [why, reads] of [
  ['the audience is Public', { audience: 'Public' }],
  ['the audience only starts with Only me', { audience: 'Only me and friends' }],
  ['the post would be shared elsewhere too', { sharesElsewhere: true }]
]) {
  test(`doesn't post when ${why}, and discards the draft`, async () => {
    const page = fakePage(reads);
    await assert.rejects(post(page, options), /wasn't posted/);
    assert.ok(!page.calls.includes('post'));
    assert.equal(page.calls.at(-1), 'discard');
  });
}

test('says so loudly when the post itself came out with another audience', async () => {
  const page = fakePage({ showNewPost: { audience: 'Friends', card: true } });
  await assert.rejects(post(page, options), /AUDIENCE IS Friends/);
});

test('a composer holding something else is discarded unused', async () => {
  const page = fakePage({ draft: 'https://links.example/abd' });
  await assert.rejects(post(page, options), /not the URL/);
  assert.ok(!page.calls.includes('post'));
  assert.equal(page.calls.at(-1), 'discard');
});

test('a clean-up that fails too leaves the first failure as the reason', async () => {
  const page = fakePage({ draft: '' });
  page.discard = async () => { throw new Error('no Discard button'); };
  const lines = [];
  await assert.rejects(preview(page, { ...options, log: (l) => lines.push(l) }), /not the URL/);
  assert.match(lines.join('\n'), /no Discard button/);
});

// --- comment ---

const commentPage = (reads = {}) => recording(
  ['open', 'openPost', 'typeComment', 'sendComment', 'screenshotComment'],
  { signedInName: 'Test Account', postAuthor: 'Test Page', countComments: 0, commentDraft: 'hello', ...reads });

const commentOptions = { postUrl: 'https://www.facebook.com/p/1', pageName: 'Test Page', text: 'hello', name: 'Test Account',
  shot: 'shot.png', log: () => {} };

test('comments once the account and the post are the expected ones, and the comment shows up', async () => {
  const page = commentPage();
  let counts = 0;
  page.countComments = async () => { page.calls.push('countComments'); return counts++; };
  await comment(page, commentOptions);
  assert.ok(page.calls.indexOf('sendComment') > page.calls.indexOf('typeComment'));
  assert.equal(page.calls.at(-1), 'screenshotComment');
});

for (const [why, reads, problem] of [
  ['another account is signed in', { signedInName: 'Somebody Else' }, /is "Somebody Else", not Test Account/],
  ['the post is by someone else', { postAuthor: 'Somebody Else' }, /author is "Somebody Else", not Test Page/]
]) {
  test(`types nothing when ${why}`, async () => {
    const page = commentPage(reads);
    await assert.rejects(comment(page, commentOptions), problem);
    assert.ok(!page.calls.includes('typeComment'));
  });
}

test("doesn't send a comment box that holds something else", async () => {
  const page = commentPage({ commentDraft: 'helo' });
  await assert.rejects(comment(page, commentOptions), /not the comment, so it wasn't sent/);
  assert.ok(!page.calls.includes('sendComment'));
});

test('says so when the comment never shows up on the post', async () => {
  const page = commentPage();
  await assert.rejects(comment(page, commentOptions), /may still have gone up/);
});

test('needs the post, the page name and the text before it opens anything', async () => {
  const page = commentPage();
  await assert.rejects(comment(page, { ...commentOptions, pageName: undefined }), /are all needed/);
  assert.deepEqual(page.calls, []);
});
