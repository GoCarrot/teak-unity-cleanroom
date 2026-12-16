import assert from 'node:assert/strict';
import { existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { openProfile } from '../lib/session.mjs';
import { runStep } from '../share-preview.mjs';

// A site that sends every visitor to its login page.
async function signedOut(dir) {
  const context = await openProfile(dir, { headless: true });
  await context.route('**/*', (route) => route.fulfill({
    contentType: 'text/html',
    body: route.request().url().includes('login') ? 'log in' : "<script>location.replace('/login.php')</script>"
  }));
  return context;
}

test('a signed-out profile fails the step by saying to sign in', async () => {
  const dir = mkdtempSync(join(tmpdir(), 'share-step-'));
  const lines = [];
  const step = {
    page: (page) => page,
    flow: async (page) => {
      await page.goto('https://www.facebook.com/');
      await page.waitForURL(/login/);
      throw new Error('no composer');
    }
  };
  try {
    const ok = await runStep('facebook', step, dir, {
      env: { CLEANROOM_SHARE_URL: 'https://links.example/abc' }, dir: join(dir, 'profile'), launch: signedOut,
      log: (line) => lines.push(line)
    });
    assert.equal(ok, false);
    assert.match(lines.at(-1), /signed out or checked, run script\/share-preview --desktop --sign-in/);
    assert.ok(existsSync(join(dir, 'facebook-failed.png')));
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
