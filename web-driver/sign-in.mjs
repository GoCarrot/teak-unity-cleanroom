// Opens the profile in a window for a person to sign in to each site. Once they close it, reopens the
// profile headless and says which sites are still signed in. script/share-preview runs this.
import { realpathSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { PROFILE_DIR, SITES, hasSession, isLoginPage, openProfile } from './lib/session.mjs';

// How long a home page gets to bounce a signed-out browser to its login page.
const REDIRECT_MS = 5000;

export async function signIn(dir, { launch = openProfile, log = console.log, redirectMs = REDIRECT_MS } = {}) {
  const window = await launch(dir, { headless: false });
  const closed = new Promise((resolve) => window.once('close', resolve));
  // On macOS the browser outlives its last window, so close it then. A quit closes the pages too, and
  // then there's nothing left to close.
  const closeWhenEmpty = (page) => page.once('close', () => {
    if (window.pages().length === 0) window.close().catch(() => {});
  });
  window.on('page', closeWhenEmpty);
  window.pages().forEach(closeWhenEmpty);

  const first = window.pages()[0] ?? await window.newPage();
  for (const [i, site] of SITES.entries()) {
    const page = i === 0 ? first : await window.newPage();
    // Only as far as the response: the person can watch the rest load.
    await page.goto(site.login, { waitUntil: 'commit' })
      .catch((error) => log(`[driver] ${site.name}: ${error.message.split('\n')[0]}`));
  }
  log('[driver] sign in to Instagram and Facebook, one per tab, then close the window');
  await closed;
  return check(dir, { launch, log, redirectMs });
}

// Says which sites the profile is signed in to, by opening each one's home page. Nothing is clicked.
export async function check(dir, { launch = openProfile, log = console.log, redirectMs = REDIRECT_MS } = {}) {
  const context = await launch(dir, { headless: true });
  let ok = true;
  try {
    const page = context.pages()[0] ?? await context.newPage();
    for (const site of SITES) {
      const error = await page.goto(site.home, { waitUntil: 'domcontentloaded' })
        .then(() => null, (e) => e.message.split('\n')[0]);
      await page.waitForTimeout(redirectMs);
      const signedIn = !error && hasSession(site, await context.cookies()) && !isLoginPage(page.url());
      const where = new URL(page.url());
      const why = error ?? `at ${where.host}${where.pathname}`;
      log(`[driver] ${site.name}: ${signedIn ? 'signed in' : `NOT signed in (${why})`}`);
      ok &&= signedIn;
    }
  } finally {
    await context.close();
  }
  return ok;
}

if (import.meta.url === pathToFileURL(realpathSync(process.argv[1])).href) {
  process.exit(await signIn(PROFILE_DIR) ? 0 : 1);
}
