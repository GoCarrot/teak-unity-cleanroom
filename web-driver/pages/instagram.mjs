// Instagram's pages in a desktop browser: finding and working the controls. lib/instagram.mjs decides
// what may be done with them.
import { Stuck } from '../lib/guards.mjs';

const INBOX = 'https://www.instagram.com/direct/inbox/';
const THREAD = /\/direct\/t\/(\d+)\//;

export function instagramPage(page, { settle }) {
  const box = page.locator('[role="textbox"][aria-placeholder="Message..."]');
  const newMessage = page.getByRole('button', { name: 'New message' }).first();
  // A sent message that links to the URL, directly or through l.instagram.com.
  const sent = (url) => page.getByRole('main').getByRole('article').filter({ has: page.locator(linksTo(url)) });
  const linksTo = (url) => [`a[href="${url}"]`, `a[href*="u=${encodeURIComponent(url)}&"]`].join(', ');
  let thread;  // what Instagram's page was told about the open chat
  let before = 0;  // messages with the URL that were there before this run's

  // How many of the chat's loaded messages hold the URL, by the data the page was given: the page
  // draws its list later than the data comes, so counting what's drawn can come up short.
  const inData = (url) => (thread?.slide_messages?.edges ?? []).filter((edge) => JSON.stringify(edge).includes(url)).length;

  const shown = (locator, timeout) => locator.waitFor({ timeout }).then(() => true, () => false);


  // Loads a chat, keeping the thread data the page asks for as it does.
  async function load(address) {
    await page.goto('about:blank');  // so the answer can't be one the page being left asked for
    const answer = page.waitForResponse((r) => r.request().headers()['x-fb-friendly-name'] === 'IGDThreadDetailQuery');
    answer.catch(() => {});  // if the page doesn't load, that's the error to report
    await page.goto(address, { waitUntil: 'domcontentloaded' });
    thread = (await (await answer).json()).data?.get_slide_thread_nullable?.as_ig_direct_thread;
    await box.waitFor();
  }

  return {
    async open() {
      await page.goto(INBOX, { waitUntil: 'domcontentloaded' });
      const password = page.locator('input[type="password"]');
      await newMessage.or(password).first().waitFor();
      if (await password.isVisible()) throw new Stuck('signed out, run script/share-preview --desktop --sign-in');
    },

    async signedInName() {
      const mine = page.getByRole('link', { name: /['’]s profile picture$/ }).first();
      return (await mine.getAttribute('href'))?.replaceAll('/', '');
    },

    // Picks the account whose username is exactly user. The search lists strangers too.
    async openOwnChat(user) {
      await newMessage.click();
      const dialog = page.getByRole('dialog');
      await dialog.getByRole('textbox').fill(user);
      const own = dialog.getByRole('option').filter({ has: page.getByText(user, { exact: true }) });
      if (!await shown(own.first(), 20000) || await own.count() !== 1) {
        throw new Stuck(`the new message search doesn't list ${user} once, so nothing was sent`);
      }
      await own.click();
      await dialog.getByRole('button', { name: 'Chat', exact: true }).click();
      await page.waitForURL(THREAD);
      await load(page.url());
    },

    // Who the open chat is with, from the data its page loaded: the header only shows a display name.
    async chat() {
      const cookies = await page.context().cookies('https://www.instagram.com');
      const me = cookies.find((c) => c.name === 'ds_user_id')?.value;
      const id = page.url().match(THREAD)?.[1];
      const viewer = thread?.viewer;
      return {
        id: id === thread?.thread_key ? id : undefined,
        ownId: viewer?.interop_messaging_user_fbid,
        viewer: me && viewer?.id === me ? viewer.username : undefined,
        others: thread?.users?.map((user) => user.username),
        group: thread?.is_group
      };
    },

    async type(url) {
      await box.click();
      await page.keyboard.type(url);
    },

    draft: () => box.innerText(),

    // Waits for the page to draw every message the data says holds the URL, so this run's is counted
    // after them. Call it before send.
    async listDrawn(url) {
      const want = inData(url);
      const until = Date.now() + 30000;
      while (await sent(url).count() < want) {
        if (Date.now() > until) throw new Stuck("the chat's messages didn't all draw, so nothing was sent");
        await page.waitForTimeout(250);
      }
    },

    async send(url) {
      before = inData(url);
      await box.press('Enter');
    },

    hasSent: (url) => shown(sent(url).nth(before), 20000),

    // A card adds a second link to the message, under its image.
    hasCard: (url) => shown(sent(url).nth(before).locator(linksTo(url)).nth(1), 20000),

    async screenshotSent(url, path) {
      await page.waitForTimeout(settle * 1000);
      await sent(url).nth(before).screenshot({ path });
    },

    // Unsends this run's message. True once a reload's data no longer holds it.
    async unsend(url) {
      const message = sent(url).nth(before);
      if (!await shown(message, 5000)) return false;
      await message.hover();
      // Up from the message to the first box that has an options button, which is this message's own.
      // A box with several would be refused by the click, not guessed at.
      const name = /^See more options for message from /;
      let own = message;
      for (let up = 0; up < 6 && !await own.getByRole('button', { name }).count(); up++) own = own.locator('xpath=..');
      await own.getByRole('button', { name }).click();
      await page.getByRole('dialog').getByRole('button', { name: /^Unsend/ }).click();
      await page.getByRole('heading', { name: 'Unsend message?', exact: true }).waitFor();
      await page.getByRole('dialog').getByRole('button', { name: 'Unsend', exact: true }).last().click();
      await message.waitFor({ state: 'detached' });
      await load(page.url());
      return inData(url) <= before;
    },

    async clearDraft() {
      if (!await box.isVisible() || !(await box.innerText()).trim()) return;
      await box.click();
      await page.keyboard.press('ControlOrMeta+A');
      await page.keyboard.press('Backspace');
    }
  };
}
