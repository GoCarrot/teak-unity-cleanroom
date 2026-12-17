import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { openProfile } from '../lib/session.mjs';
import { signIn } from '../sign-in.mjs';

// Stands in for the sites and the person: each login page sets that site's cookies when signsIn says
// so, and then the window closes. Nothing leaves the machine.
function fakeSites(signsIn, leave) {
  return async (dir, { headless }) => {
    const context = await openProfile(dir, { headless: true });
    await context.route('**/*', async (route) => {
      const url = new URL(route.request().url());
      const site = url.hostname.endsWith('instagram.com') ? 'Instagram' : 'Facebook';
      const signedOut = !(await route.request().headerValue('cookie'))?.includes('session=1');
      if (url.pathname.includes('login')) {
        const names = site === 'Instagram' ? ['sessionid', 'ds_user_id', 'session'] : ['c_user', 'xs', 'session'];
        const script = signsIn.includes(site)
          ? names.map((n) => `document.cookie = '${n}=1; max-age=600; path=/';`).join('')
          : '';
        await route.fulfill({ contentType: 'text/html', body: `<script>${script}</script>` });
      } else if (signedOut) {
        const login = site === 'Instagram' ? '/accounts/login/' : '/login.php';
        await route.fulfill({ contentType: 'text/html', body: `<script>location.replace('${login}')</script>` });
      } else {
        await route.fulfill({ contentType: 'text/html', body: 'home' });
      }
    });
    if (!headless) {
      // The person leaves once both login pages have loaded.
      let loaded = 0;
      const watch = (page) => page.on('load', async () => {
        if (++loaded === 2) await leave(context, dir);
      });
      context.on('page', watch);
      context.pages().forEach(watch);
    }
    return context;
  };
}

async function closeTabs(context) {
  for (const page of context.pages()) await page.close();
}

// Cmd+Q, or anything else that ends the browser under the script. Only the browser's own process is
// signalled: killing its helpers too would lose cookies that a quit writes out.
function quit(context, dir) {
  const browser = execFileSync('ps', ['-axo', 'pid=,command=']).toString().split('\n')
    .find((line) => line.includes(`--user-data-dir=${dir}`) && !line.includes('--type='));
  process.kill(Number.parseInt(browser, 10), 'SIGTERM');
}

async function run(signsIn, leave = closeTabs) {
  const dir = mkdtempSync(join(tmpdir(), 'share-profile-'));
  const lines = [];
  try {
    const ok = await signIn(dir, { launch: fakeSites(signsIn, leave), log: (l) => lines.push(l), redirectMs: 500 });
    return { ok, lines };
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

test('reports both sites signed in once the reopened profile still has them', async () => {
  const { ok, lines } = await run(['Instagram', 'Facebook']);
  assert.equal(ok, true, lines.join('\n'));
  assert.deepEqual(lines.slice(1), ['[driver] Instagram: signed in', '[driver] Facebook: signed in']);
});

test('checks the profile after the browser is quit, not only after its window closes', async () => {
  const { ok, lines } = await run(['Instagram', 'Facebook'], quit);
  assert.equal(ok, true, lines.join('\n'));
});

test('names a site that was left signed out', async () => {
  const { ok, lines } = await run(['Instagram']);
  assert.equal(ok, false);
  assert.match(lines.at(-1), /Facebook: NOT signed in \(at www\.facebook\.com\/login\.php\)/);
});
