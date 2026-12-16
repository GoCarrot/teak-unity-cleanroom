// One app's step in a desktop browser, as script/share-preview runs it:
//   node share-preview.mjs <step> <out dir>
// The CLEANROOM_SHARE_* variables say what to share and as whom. Exit status: 0 done, 1 not, with why
// on the "[driver] error:" line.
import { realpathSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import * as facebook from './lib/facebook.mjs';
import { PROFILE_DIR, isLoginPage, openProfile } from './lib/session.mjs';
import { facebookPage } from './pages/facebook.mjs';

// flow says what may be done; page works the site's controls.
export const STEPS = {
  facebook: { flow: facebook.preview, page: facebookPage },
  'facebook-post': { flow: facebook.post, page: facebookPage }
};

export async function runStep(name, step, outDir, {
  env = process.env, dir = PROFILE_DIR, launch = openProfile, log = console.log
} = {}) {
  const url = env.CLEANROOM_SHARE_URL;
  const account = env.CLEANROOM_SHARE_MESSENGER_NAME;
  const settle = Number(env.CLEANROOM_SHARE_SETTLE ?? 10);
  log(`[driver] config url=${url} messenger_name=${account} settle=${settle}`);

  const context = await launch(dir, { headless: true });
  try {
    const page = context.pages()[0] ?? await context.newPage();
    try {
      await step.flow(step.page(page, { settle }), { url, name: account, shot: join(outDir, `${name}.png`), log });
      return true;
    } catch (error) {
      const why = isLoginPage(page.url())
        ? 'signed out or checked, run script/share-preview --desktop --sign-in'
        : error.message.split('\n')[0];
      // The whole page, which can show people's names, so it stays on this machine.
      await page.screenshot({ path: join(outDir, `${name}-failed.png`) }).catch(() => {});
      log(`[driver] error: ${why}`);
      return false;
    }
  } finally {
    await context.close();
  }
}

if (import.meta.url === pathToFileURL(realpathSync(process.argv[1])).href) {
  const [name, outDir] = process.argv.slice(2);
  const step = STEPS[name];
  if (!step) {
    console.log(`[driver] error: no step ${name}`);
    process.exit(1);
  }
  process.exit(await runStep(name, step, outDir) ? 0 : 1);
}
