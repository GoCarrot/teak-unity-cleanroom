// Messenger on the web: finding and working the controls. lib/messenger.mjs decides what may be done
// with them. The markup is read from memory of 2026-12 pages, not from a run, so the first live run
// is what confirms these.
import { Stuck } from '../lib/guards.mjs';

const MESSAGES = 'https://www.facebook.com/messages/';
// A button in a message is a link through l.facebook.com.
const WRAPPED = 'a[href*="l.facebook.com/l.php"]';

export function messengerPage(page, { settle }) {
  const pause = () => page.waitForTimeout(settle * 1000);
  const password = page.locator('input[type="password"]');
  const main = page.getByRole('main');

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

    async openThread(thread) {
      const row = page.getByRole('link', { name: new RegExp(thread.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'), 'i') }).first();
      try {
        await row.click({ timeout: 15000 });
      } catch {
        throw new Stuck(`no thread with ${thread} in the chat list`);
      }
      await pause();
    },

    // The thread's buttons, in order: title and href exactly as the page has them.
    async buttons() {
      const links = main.locator(WRAPPED);
      const found = [];
      for (const link of await links.all()) {
        found.push({ title: (await link.innerText()).trim(), href: await link.getAttribute('href') });
      }
      return found;
    },

    async screenshotThread(path) {
      await main.screenshot({ path });
    }
  };
}
