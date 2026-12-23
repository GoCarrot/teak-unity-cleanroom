// Facebook's pages in a desktop browser: finding and working the controls. lib/facebook.mjs decides
// what may be done with them.
import { Stuck } from '../lib/guards.mjs';

const HOME = 'https://www.facebook.com/';
const PROFILE = 'https://www.facebook.com/me';
const ACTIONS = '[aria-label^="Actions for this post"]';
// Tall enough for a profile's newest posts to render without scrolling.
const TALL = { width: 1280, height: 2000 };

export function facebookPage(page, { settle }) {
  const create = page.getByRole('region', { name: 'Create a post' });
  const composer = page.getByRole('dialog').filter({ has: page.getByRole('textbox') });
  const textbox = composer.getByRole('textbox');
  const privacy = composer.getByRole('button', { name: /^Edit privacy\./ });
  const close = page.getByRole('button', { name: 'Close composer dialog' }).first();
  // A post's link goes through l.facebook.com with the URL and a click id in its address. The text
  // is no use: Facebook shortens a long one.
  const postLinks = (url) => {
    const through = `u=${encodeURIComponent(url)}`;
    return page.locator([`a[href*="${through}&"]`, `a[href*="${through}%3Ffbclid"]`, `a[href*="${through}%26fbclid"]`,
      `a[href="${url}"]`].join(', '));
  };
  let newPost;
  // A post's link opens it in a dialog named for its author, over a feed that can have comment boxes
  // of its own, so everything about the comment is looked for inside the dialog.
  const postDialog = page.getByRole('dialog', { name: /['’]s Post$/ });
  // A comment box's name varies with who can see the comment. Run live on 2026-12-23 at be39eb6
  // (C-3456), the comment steps went through here.
  const commentBox = () => postDialog.getByRole('textbox', { name: /^Write a (public )?comment/i }).first();
  const commentsWith = (text) => postDialog.locator('[aria-label^="Comment by"]').filter({ hasText: text });

  const pause = () => page.waitForTimeout(settle * 1000);
  const shown = (locator, timeout) => locator.waitFor({ timeout }).then(() => true, () => false);

  async function open() {
    await page.goto(HOME, { waitUntil: 'domcontentloaded' });
    const password = page.locator('input[type="password"]');
    await create.or(password).first().waitFor();
    if (await password.isVisible()) throw new Stuck('signed out, run script/share-preview --desktop --sign-in');
  }

  async function visitProfile() {
    await page.setViewportSize(TALL);
    await page.goto(PROFILE, { waitUntil: 'domcontentloaded' });
    await shown(page.locator(ACTIONS).first(), 30000);  // a profile with no posts has none
    await page.waitForTimeout(5000);
  }

  return {
    open,

    async signedInName() {
      const label = await create.getByRole('link', { name: /['’]s Timeline$/ }).getAttribute('aria-label');
      return label?.replace(/['’]s Timeline$/, '');
    },

    async openComposer() {
      await page.setViewportSize({ width: 1280, height: 900 });
      await open();
      await create.getByRole('button', { name: /^What['’]s on your mind/ }).click();
      await textbox.waitFor();
    },

    async type(url) {
      await textbox.click();
      await page.keyboard.type(`${url} `);
    },

    draft: () => textbox.innerText(),

    hasCard: () => shown(composer.getByRole('button', { name: 'Remove link preview from your post' }), 20000),

    async screenshotDraft(path) {
      await pause();
      await composer.screenshot({ path });
    },

    async discard() {
      const back = page.getByRole('dialog').getByRole('button', { name: 'Back', exact: true }).first();
      if (await back.isVisible()) await back.click();  // from the audience list
      if (!await close.isVisible()) return;
      await close.click();
      const drop = page.getByRole('button', { name: 'Delete draft' });
      if (await shown(drop, 5000)) await drop.click();
      await close.waitFor({ state: 'hidden', timeout: 10000 });
    },

    // Only me for this post, without making it the account's default.
    async chooseOnlyMe() {
      await privacy.click();
      await page.getByText('Only me', { exact: true }).click();
      const keep = page.getByRole('checkbox', { name: 'Set as default audience.' });
      // It's checked and disabled when the chosen audience already is the default.
      if (await keep.isEnabled()) await keep.uncheck();
      await page.getByRole('button', { name: 'Done', exact: true }).click();
      // The composer takes a moment to show the choice. audience() reads whatever it ends up with.
      await shown(composer.getByRole('button', { name: /^Edit privacy\. Sharing with Only me\./ }), 10000);
    },

    async audience() {
      const label = await privacy.getAttribute('aria-label');
      return label?.match(/Sharing with (.*?)\.\s*$/)?.[1];
    },

    // A second place to share to shows as a toggle that's on, or a button other than Post.
    async sharesElsewhere() {
      const on = composer.locator('[role="switch"][aria-checked="true"], [role="checkbox"][aria-checked="true"], '
        + 'input[type="checkbox"]:checked').filter({ visible: true });
      return await on.count() > 0 || !await composer.getByRole('button', { name: 'Post', exact: true }).isVisible();
    },

    async post() {
      await composer.getByRole('button', { name: 'Post', exact: true }).click();
      await textbox.waitFor({ state: 'hidden', timeout: 60000 });
    },

    // How many of the profile's newest posts are of url.
    async countPosts(url) {
      await visitProfile();
      return postLinks(url).count();
    },

    // The post just made: one more of url than the profile had before. Post times are scrambled in
    // the page, so they can't tell it from an earlier one.
    async showNewPost(url, before) {
      for (let attempt = 1; attempt <= 4; attempt++) {
        await visitProfile();
        if (await postLinks(url).count() > before) {
          newPost = postLinks(url).first().locator(`xpath=ancestor::div[.//*[starts-with(@aria-label, "Actions for this post")]][1]`);
          const label = await newPost.locator('[aria-label*="Currently sharing with"]').getAttribute('aria-label');
          // The card's link is named by the domain, then the page's title.
          const card = newPost.getByRole('link', { name: new RegExp(`^${new URL(url).host.replaceAll('.', '\\.')} `, 'i') });
          return { audience: label?.match(/Currently sharing with (.*?)\.\s*$/)?.[1], card: await card.count() > 0 };
        }
      }
      throw new Stuck("the new post isn't on the profile; it may still have gone up");
    },

    async openPost(url) {
      await page.setViewportSize({ width: 1280, height: 1400 });
      await page.goto(url, { waitUntil: 'domcontentloaded' });
      await commentBox().waitFor({ timeout: 30000 });
    },

    // Who the post is by, read from the dialog's title, "<author>'s Post".
    postAuthor: async () => (await postDialog.getByRole('heading', { name: /['’]s Post$/ }).innerText().catch(() => null))
      ?.trim().replace(/['’]s Post$/, ''),

    countComments: (text) => commentsWith(text).count(),

    async typeComment(text) {
      await commentBox().click();
      await page.keyboard.type(text);
    },

    commentDraft: () => commentBox().innerText(),

    // Enter sends a Facebook comment.
    async sendComment() {
      await commentBox().press('Enter');
      await page.waitForTimeout(3000);
    },

    async screenshotComment(text, path) {
      await pause();
      await commentsWith(text).last().screenshot({ path });
    },

    async screenshotPost(path) {
      await pause();
      await newPost.screenshot({ path });
    }
  };
}
