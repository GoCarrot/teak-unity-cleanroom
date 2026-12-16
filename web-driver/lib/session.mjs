import { chmodSync, mkdirSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';
import { chromium } from 'playwright';

// The browser profile that stays signed in to the test accounts, and nothing else. It's outside the
// checkout, since package:download runs git clean -fdx.
export const PROFILE_DIR = process.env.CLEANROOM_SHARE_PROFILE
  || join(homedir(), 'Library', 'Application Support', 'teak-share-preview', 'chromium');

export async function openProfile(dir, { headless }) {
  mkdirSync(dir, { recursive: true });
  chmodSync(dir, 0o700);  // it holds the accounts' session cookies
  // channel: the full Chromium in both modes, so a headless run looks like the browser that signed in.
  return chromium.launchPersistentContext(dir, { channel: 'chromium', headless, viewport: { width: 1280, height: 900 } });
}

export const SITES = [
  {
    name: 'Instagram', domain: 'instagram.com', cookies: ['sessionid', 'ds_user_id'],
    login: 'https://www.instagram.com/accounts/login/', home: 'https://www.instagram.com/direct/inbox/'
  },
  {
    name: 'Facebook', domain: 'facebook.com', cookies: ['c_user', 'xs'],
    login: 'https://www.facebook.com/login/', home: 'https://www.facebook.com/messages/'
  }
];

export function hasSession(site, cookies) {
  return site.cookies.every((name) =>
    cookies.some((c) => c.name === name && c.value && `.${c.domain}`.endsWith(`.${site.domain}`)));
}

// The login page, or one of the checks a site puts in its way.
export function isLoginPage(url) {
  return /^\/(accounts\/login|login|checkpoint|challenge|two_step_verification|auth_platform\/recaptcha)\b/
    .test(new URL(url).pathname);
}
