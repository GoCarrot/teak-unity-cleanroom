// Messenger on the web: finding and working the controls. lib/messenger.mjs decides what may be done
// with them. Run live on 2026-12-23 at be39eb6 (C-3456): the message-requests and Spam folders and the
// template buttons. Not run live: the chat list row (that thread was in Spam), l.facebook.com links
// (the button's URL came back unwrapped), and the same-tab link stop in opens().
import { Stuck } from '../lib/guards.mjs';

const MESSAGES = 'https://www.facebook.com/messages/';
const REQUESTS = `${MESSAGES}requests/`;
// A link in a message goes through l.facebook.com. A template's button isn't a link at all.
const WRAPPED = 'a[href*="l.facebook.com/l.php"]';

export function messengerPage(page, { settle }) {
  const pause = () => page.waitForTimeout(settle * 1000);
  const password = page.locator('input[type="password"]');
  const main = page.getByRole('main');

  // Where a click goes to, in a new tab or in this one. The first top-level navigation is recorded and
  // aborted, so reading a reward link doesn't load it.
  async function opens(target) {
    const context = page.context();
    let found;
    const url = new Promise((resolve) => { found = resolve; });
    const block = (route) => {
      const request = route.request();
      // A new tab's first request can have no frame yet. A frame inside the page isn't the button's target.
      let top = true;
      try { top = request.frame().parentFrame() === null; } catch {}
      if (!top || !request.isNavigationRequest()) return route.fallback();
      found(request.url());
      return route.abort();
    };
    await context.route('**/*', block);
    try {
      await target.click();
      const opened = await Promise.race([url, page.waitForTimeout(15000).then(() => null)]);
      if (!opened) throw new Stuck('a button in the thread opened nothing');
      return opened;
    } finally {
      for (const tab of context.pages()) if (tab !== page) await tab.close();
      // An aborted navigation in this tab leaves an error page that keeps trying the link again, so
      // go back to the thread before the block comes off.
      if (page.url().startsWith('chrome-error:')) await page.goBack({ waitUntil: 'domcontentloaded' }).catch(() => {});
      await context.unroute('**/*', block);
    }
  }

  return {
    async open() {
      await page.setViewportSize({ width: 1280, height: 1400 });
      await page.goto(MESSAGES, { waitUntil: 'domcontentloaded' });
      await main.or(password).first().waitFor({ timeout: 30000 });
      if (await password.isVisible()) throw new Stuck('signed out, run script/share-preview --desktop --sign-in');
    },

    // Messenger can ask for an end-to-end-encrypted chats PIN, or to restore them, before any thread.
    async asksForPinOrRestore() {
      const prompt = page.getByText(/enter your pin|restore (your )?(chat|message)|end-to-end encrypted chats/i).first();
      if (!await prompt.isVisible().catch(() => false)) return null;
      return /pin/i.test(await prompt.innerText()) ? 'a PIN' : 'a restore';
    },

    // Opens the thread and says which folder it was in. A Page's first DM to an account can land in
    // message requests, where it's read without being accepted.
    async openThread(thread) {
      const row = page.getByRole('link', { name: new RegExp(thread.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'), 'i') })
        .filter({ visible: true }).first();
      const click = () => row.click({ timeout: 15000 }).then(() => true, () => false);
      let folder = 'the chat list';
      if (!await click()) {
        await page.goto(REQUESTS, { waitUntil: 'domcontentloaded' });
        folder = 'message requests';
        if (!await click()) {
          folder = 'message requests > Spam';
          const spam = page.getByText('Spam', { exact: true }).filter({ visible: true }).first();
          const found = await spam.click({ timeout: 15000 }).then(click, () => false);
          if (!found) throw new Stuck(`no thread with ${thread} in the chat list or message requests`);
        }
      }
      await pause();
      return folder;
    },

    // The thread's buttons: title and URL exactly as the page has them. Links come first. A template
    // button titled `button` is read by where it opens.
    async buttons(button) {
      const found = [];
      for (const link of await main.locator(WRAPPED).all()) {
        found.push({ title: (await link.innerText()).trim(), href: await link.getAttribute('href') });
      }
      // A link's text matches too, so links are left out here.
      const templates = main.getByText(button, { exact: true }).and(main.locator(':not(a)'));
      for (const template of await templates.all()) {
        found.push({ title: button, href: await opens(template) });
      }
      return found;
    },

    async screenshotThread(path) {
      await main.screenshot({ path });
    }
  };
}
