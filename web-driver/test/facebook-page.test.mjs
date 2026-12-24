// The post flow and its page controls, against a stand-in for Facebook built like the pages seen on
// 2026-12-16: the audience label and the card both lag, and a post's link goes through l.facebook.com
// with its text cut short. Nothing leaves the machine.
import assert from 'node:assert/strict';
import { existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { comment, post } from '../lib/facebook.mjs';
import { openProfile } from '../lib/session.mjs';
import { facebookPage } from '../pages/facebook.mjs';

const LINK = 'https://links.example/abc';

const home = ({ applies }) => `
<div role="region" aria-label="Create a post">
  <a href="#" aria-label="Test Account's Timeline">me</a>
  <div role="button" id="create">What's on your mind, Test?</div>
</div>
<div role="dialog" id="composer" hidden>
  <div id="draft">
    <div role="button" aria-label="Close composer dialog" id="leave">x</div>
    <div role="button" aria-label="Edit privacy. Sharing with Your friends. " id="privacy">audience</div>
    <div role="textbox" contenteditable="true" id="text" style="min-height: 20px"></div>
    <div role="button" aria-label="Remove link preview from your post" id="card" hidden>x</div>
    <div role="button" id="send">Post</div>
  </div>
  <div id="picker" hidden>
    <label><input type="radio" name="audience">Only me</label>
    <label><input type="checkbox" id="keep" checked>Set as default audience.</label>
    <button id="done">Done</button>
  </div>
</div>
<button id="drop" hidden>Delete draft</button>
<script>
  create.onclick = () => { composer.hidden = false; };
  text.oninput = () => setTimeout(() => { card.hidden = false; }, 4000);
  privacy.onclick = () => { draft.hidden = true; picker.hidden = false; };
  done.onclick = () => {
    picker.hidden = true;
    draft.hidden = false;
    ${applies ? "setTimeout(() => privacy.setAttribute('aria-label', 'Edit privacy. Sharing with Only me. '), 1500);" : ''}
  };
  send.onclick = async () => {
    await fetch('/posted?card=' + !card.hidden + '&default=' + keep.checked);
    composer.remove();
  };
  leave.onclick = () => { drop.hidden = false; };
  drop.onclick = async () => { await fetch('/dropped'); composer.remove(); drop.remove(); };
</script>`;

const entry = (audience) => `
<div style="width: 400px">
  <div role="button" aria-label="Actions for this post by Test Account">...</div>
  <div role="button" aria-label="Edit audience. Currently sharing with ${audience}.">a</div>
  <a href="https://l.facebook.com/l.php?u=${encodeURIComponent(`${LINK}?fbclid=1`)}&h=2">https://links.example/a...</a>
  <a href="?card">links.example A title</a>
</div>`;

async function run(site) {
  const dir = mkdtempSync(join(tmpdir(), 'share-facebook-'));
  const context = await openProfile(join(dir, 'profile'), { headless: true });
  const hits = [];
  await context.route('**/*', async (route) => {
    const url = new URL(route.request().url());
    hits.push(url.pathname + url.search);
    const posted = hits.some((hit) => hit.startsWith('/posted'));
    // The profile already has an older, public post of the same link.
    const body = url.pathname === '/me' ? `${posted ? entry('Only me') : ''}${entry('Public')}` : home(site);
    await route.fulfill({ contentType: 'text/html', body });
  });
  const shot = join(dir, 'post.png');
  const lines = [];
  try {
    const page = context.pages()[0] ?? await context.newPage();
    const error = await post(facebookPage(page, { settle: 0 }),
      { url: LINK, name: 'Test Account', shot, log: (line) => lines.push(line) }).then(() => null, (e) => e);
    return { error, hits, lines, shot: existsSync(shot) };
  } finally {
    await context.close();
    rmSync(dir, { recursive: true, force: true });
  }
}

test('posts once the card and Only me show, keeps the default, and finds the new post', async () => {
  const { error, hits, lines, shot } = await run({ applies: true });
  assert.equal(error, null);
  assert.deepEqual(hits.filter((hit) => hit.startsWith('/posted')), ['/posted?card=true&default=false']);
  assert.match(lines.join('\n'), /facebook-post: link card shown/);
  assert.ok(shot);
});

test('deletes the draft and posts nothing when Only me never takes', async () => {
  const { error, hits } = await run({ applies: false });
  assert.match(error.message, /audience: Your friends\), so it wasn't posted/);
  assert.ok(!hits.some((hit) => hit.startsWith('/posted')));
  assert.ok(hits.includes('/dropped'));
});

// A post's link as it opened on 2026-12-23: a dialog titled for its author, over a feed whose own
// comment box comes first in the page.
const postPage = `
<div role="region" aria-label="Create a post"><a href="#" aria-label="Test Account's Timeline">me</a></div>
<div role="article"></div>
<div role="textbox" contenteditable="true" aria-label="Write a comment…" id="feed" style="min-height: 20px"></div>
<div role="dialog" aria-labelledby="title">
  <h2 id="title">Test Page's Post</h2>
  <h3>Test Page</h3>
  <div id="comments"></div>
  <div role="textbox" contenteditable="true" aria-label="Write a comment…" id="box" style="min-height: 20px"></div>
</div>
<script>
  for (const field of [feed, box]) field.onkeydown = async (event) => {
    if (event.key !== 'Enter') return;
    event.preventDefault();
    await fetch('/commented?in=' + field.id);
    const added = document.createElement('div');
    added.setAttribute('aria-label', 'Comment by Test Account');
    added.textContent = field.innerText;
    comments.append(added);
    field.textContent = '';
  };
</script>`;

test("comments in the post's own box, not one in the feed behind it", async () => {
  const dir = mkdtempSync(join(tmpdir(), 'share-facebook-'));
  const context = await openProfile(join(dir, 'profile'), { headless: true });
  const hits = [];
  await context.route('**/*', async (route) => {
    const url = new URL(route.request().url());
    hits.push(url.pathname + url.search);
    await route.fulfill({ contentType: 'text/html; charset=utf-8', body: postPage });
  });
  const shot = join(dir, 'comment.png');
  try {
    const page = context.pages()[0] ?? await context.newPage();
    await comment(facebookPage(page, { settle: 0 }), { postUrl: 'https://www.facebook.com/p/1', pageName: 'Test Page',
      text: 'hello', name: 'Test Account', shot, log: () => {} });
    assert.deepEqual(hits.filter((hit) => hit.startsWith('/commented')), ['/commented?in=box']);
    assert.ok(existsSync(shot));
  } finally {
    await context.close();
    rmSync(dir, { recursive: true, force: true });
  }
});
